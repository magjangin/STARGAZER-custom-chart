using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
        // BMS 헤더의 #TITLE / #ARTIST만 가볍게 읽는다. info.txt가 없는 앨범이 곡 제목·아티스트를 BMS 파일에서
        // 폴백으로 얻는 데 쓴다. 노트 데이터는 파싱하지 않으므로 앨범 스캔 시점에 불러도 부담이 없다.
        // "#TITLE"만 인정하고 "#SUBTITLE" 같은 접두 변형은 무시한다(대소문자 무시, 키 뒤에 공백/탭 필요).
        // 지연 열거(EnumerateLines)를 사용하고 마디 데이터(#mmmcc:)가 시작되면 즉시 탈출해 대용량 차트 스캔 비용을 최소화한다.
        public static (string? Title, string? Artist) ReadHeaderMetadata(string filePath)
        {
            string? title = null;
            string? artist = null;

            foreach (string rawLine in SafeTextReader.EnumerateLines(filePath))
            {
                ReadOnlySpan<char> line = rawLine.AsSpan().Trim();
                if (line.Length < 7 || line[0] != '#')
                {
                    continue;
                }

                // 마디 데이터(#mmmcc:)가 시작되면 헤더 영역이 끝난 것이므로 조기 탈출.
                // char.IsDigit은 전각·아랍 숫자 등 유니코드 Nd도 참이라, 본 파서(NumberStyles.None)가 마디로 보지 않는 줄에서
                // 헤더 스캔이 먼저 끊길 수 있다. 마디 번호와 같은 ASCII 0~9만 인정한다(char.IsAsciiDigit은 .NET 7+ — Dead End 17).
                if (line.Length >= 7 && line[6] == ':' && IsAsciiDigit(line[1]) && IsAsciiDigit(line[2]) && IsAsciiDigit(line[3]))
                {
                    break;
                }

                if (title is null && TryReadHeaderValue(line, "#TITLE", out string? titleValue))
                {
                    title = titleValue;
                }
                else if (artist is null && TryReadHeaderValue(line, "#ARTIST", out string? artistValue))
                {
                    artist = artistValue;
                }

                if (title is not null && artist is not null)
                {
                    break;
                }
            }

            return (title, artist);
        }

        private static bool IsAsciiDigit(char c) => (uint)(c - '0') <= 9u;

        // 극대 BPM(1e308 등)은 double 나눗셈 60000.0 / bpm이 0에 수렴해 노트가 t=0에 뭉치고 float 변환 시 Infinity가 된다.
        // 순간 변속 기믹을 허용할 만큼 넉넉한 상한(1e12)을 둔다.
        private const double MaxValidBpm = 1e12;

        private static bool IsValidBpm(double bpm)
        {
            if (!double.IsFinite(bpm) || bpm <= 0 || bpm > MaxValidBpm)
            {
                return false;
            }

            double beatMs = 60000.0 / bpm;
            return double.IsFinite(beatMs) && beatMs > 0;
        }

        private static bool TryReadHeaderValue(ReadOnlySpan<char> line, string key, out string? value)
        {
            value = null;
            if (line.Length <= key.Length
                || !line.Slice(0, key.Length).Equals(key.AsSpan(), StringComparison.OrdinalIgnoreCase)
                || !char.IsWhiteSpace(line[key.Length]))
            {
                return false;
            }

            string text = line.Slice(key.Length).Trim().ToString();
            if (text.Length == 0)
            {
                return false;
            }

            value = text;
            return true;
        }

        private static BmsChart? TryParseInternal(string filePath, bool sizeAlreadyChecked)
        {
            // 상한을 넘는 파일은 읽지 않는다(엉뚱한 대용량 파일을 .bms로 두었을 때의 메모리/시간 낭비 방지).
            if (!sizeAlreadyChecked && (!File.Exists(filePath) || SafeTextReader.IsTooLarge(filePath)))
            {
                return null;
            }

            string[] rawLines = SafeTextReader.ReadAllLines(filePath);
            if (rawLines.Length == 0)
            {
                return new BmsChart();
            }

            var dataLineIndices = new List<int>(rawLines.Length);
            var wavDefinitions = new List<(string RawId, string FileName)>();
            var rawBpmDefinitions = new List<(string RawId, double Bpm)>();
            var rawStopDefinitions = new List<(string RawId, double Units)>();
            var lnObjRawIds = new List<string>();
            var warnings = new List<string>();
            double bpm = 120;
            bool warnedNoSpaceBpm = false;
            bool hasRandomFlowControl = false;

            for (int lineIdx = 0; lineIdx < rawLines.Length; lineIdx++)
            {
                ReadOnlySpan<char> line = rawLines[lineIdx].AsSpan().Trim();
                if (line.Length == 0 || line[0] != '#')
                {
                    continue;
                }

                if (line.Length > 4
                    && line.Slice(0, 4).Equals("#WAV".AsSpan(), StringComparison.OrdinalIgnoreCase)
                    && !IsIgnoredWavExtensionDirective(line))
                {
                    ReadOnlySpan<char> rest = line.Slice(4);
                    if (char.IsWhiteSpace(rest[0]))
                    {
                        continue;
                    }

                    int spaceIndex = rest.IndexOfAny(' ', '\t');
                    if (spaceIndex <= 0)
                    {
                        continue;
                    }

                    ReadOnlySpan<char> idSpan = rest.Slice(0, spaceIndex).Trim();
                    if (idSpan.Length is >= 2 and <= 3 && IsAsciiAlphaNumeric(idSpan))
                    {
                        string fileName = rest.Slice(spaceIndex + 1).Trim().ToString();
                        if (fileName.Length > 0)
                        {
                            wavDefinitions.Add((idSpan.ToString(), fileName));
                        }
                    }
                    continue;
                }

                if (line.Length > 6
                    && line.Slice(0, 6).Equals("#LNOBJ".AsSpan(), StringComparison.OrdinalIgnoreCase)
                    && char.IsWhiteSpace(line[6]))
                {
                    ReadOnlySpan<char> rest = line.Slice(6).Trim();
                    if (!rest.IsEmpty)
                    {
                        lnObjRawIds.Add(rest.ToString());
                    }
                    continue;
                }

                if (!hasRandomFlowControl && IsFlowControlDirective(line))
                {
                    hasRandomFlowControl = true;
                    continue;
                }

                // 곡 BPM 헤더(#BPM 140) 및 채널 08용 인덱스 BPM 정의(#BPM01 180 / #BPM001 180) 파싱
                if (line.Length > 4
                    && line.Slice(0, 4).Equals("#BPM".AsSpan(), StringComparison.OrdinalIgnoreCase)
                    && !IsIgnoredBpmExtensionDirective(line))
                {
                    if (char.IsWhiteSpace(line[4]))
                    {
                        ReadOnlySpan<char> valueSpan = line.Slice(4).Trim();
                        if (double.TryParse(valueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedBpm)
                            && IsValidBpm(parsedBpm))
                        {
                            bpm = parsedBpm;
                        }
                        continue;
                    }

                    ReadOnlySpan<char> afterBpm = line.Slice(4);
                    int spaceIndex = afterBpm.IndexOfAny(' ', '\t');
                    if (spaceIndex > 0)
                    {
                        ReadOnlySpan<char> bpmIdSpan = afterBpm.Slice(0, spaceIndex).Trim();
                        if (bpmIdSpan.Length is >= 2 and <= 3 && IsAsciiAlphaNumeric(bpmIdSpan))
                        {
                            ReadOnlySpan<char> bpmValSpan = afterBpm.Slice(spaceIndex + 1).Trim();
                            if (double.TryParse(bpmValSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double indexedBpm)
                                && IsValidBpm(indexedBpm))
                            {
                                rawBpmDefinitions.Add((bpmIdSpan.ToString(), indexedBpm));
                            }
                        }
                        continue;
                    }

                    if (double.TryParse(afterBpm, NumberStyles.Float, CultureInfo.InvariantCulture, out double spacelessBpm)
                        && double.IsFinite(spacelessBpm)
                        && !warnedNoSpaceBpm)
                    {
                        warnedNoSpaceBpm = true;
                        warnings.Add("#BPM 헤더에 공백이 없어 무시되었습니다('#BPM 140' 형식만 지원).");
                    }
                    continue;
                }

                // 정지 정의(#STOP01 48 / #STOP001 48). 채널 09가 참조하며 1 = 4/4 마디의 1/192이다.
                // 채널 02의 MaxMeasureLengthRatio(1000)와 동일하게 상한을 두어 극대 값(#STOP01 1e308 등)으로 인한 비정상 정지 구간을 막는다.
                if (line.Length > 7
                    && line.Slice(0, 5).Equals("#STOP".AsSpan(), StringComparison.OrdinalIgnoreCase)
                    && !char.IsWhiteSpace(line[5]))
                {
                    ReadOnlySpan<char> afterStop = line.Slice(5);
                    int spaceIndex = afterStop.IndexOfAny(' ', '\t');
                    if (spaceIndex is 2 or 3
                        && IsAsciiAlphaNumeric(afterStop.Slice(0, spaceIndex))
                        && double.TryParse(afterStop.Slice(spaceIndex + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double stopUnits)
                        && double.IsFinite(stopUnits)
                        && stopUnits > 0)
                    {
                        const double MaxStopUnits = 192.0 * MaxMeasureLengthRatio;
                        if (stopUnits <= MaxStopUnits)
                        {
                            rawStopDefinitions.Add((afterStop.Slice(0, spaceIndex).ToString(), stopUnits));
                        }
                        else
                        {
                            warnings.Add($"#STOP{afterStop.Slice(0, spaceIndex).ToString()} 값({stopUnits})이 상한({MaxStopUnits})을 넘어 무시했습니다.");
                        }
                    }
                    continue;
                }

                // "#mmmcc:data" 최소 길이: # + 3자리 마디 + 2자리 채널 + ':' = 7글자
                if (line.Length >= 7 && line[6] == ':')
                {
                    dataLineIndices.Add(lineIdx);
                }
            }

            if (hasRandomFlowControl)
            {
                warnings.Add("#RANDOM/#IF 흐름 제어는 지원하지 않아 모든 분기가 병합됩니다.");
            }

            // 사용자 규칙: #WAV 헤더의 ID 부분이 3글자면 확장(3자리) 사운드ID 포맷으로 판단한다.
            bool extended = false;
            for (int i = 0; i < wavDefinitions.Count; i++)
            {
                if (wavDefinitions[i].RawId.Length == 3)
                {
                    extended = true;
                    break;
                }
            }
            int chunkWidth = extended ? 3 : 2;
            HashSet<string>? lnObjNormalizedIds = null;
            if (lnObjRawIds.Count > 0)
            {
                lnObjNormalizedIds = new HashSet<string>(lnObjRawIds.Count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lnObjRawIds.Count; i++)
                {
                    lnObjNormalizedIds.Add(NormalizeSoundId(lnObjRawIds[i].AsSpan(), extended));
                }
            }

            bool prefer2DigitCh08 = extended && HasOnlyTwoCharIds(rawBpmDefinitions);
            bool prefer2DigitCh09 = extended && HasOnlyTwoCharIds(rawStopDefinitions);

            var bpmDefinitions = new Dictionary<string, double>(rawBpmDefinitions.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawBpmDefinitions.Count; i++)
            {
                (string rawBpmId, double indexedBpm) = rawBpmDefinitions[i];
                bpmDefinitions[NormalizeSoundId(rawBpmId.AsSpan(), extended)] = indexedBpm;
            }

            var stopDefinitions = new Dictionary<string, double>(rawStopDefinitions.Count, StringComparer.OrdinalIgnoreCase);
            foreach ((string rawStopId, double stopUnits) in rawStopDefinitions)
            {
                stopDefinitions[NormalizeSoundId(rawStopId.AsSpan(), extended)] = stopUnits;
            }

            // 사운드 ID -> 노트 종류. 롱노트 여부는 ID 번호가 아니라 #WAV 파일명으로 판단한다
            // (예: "hold 시작.wav" / "hold 끝.wav"). 번호를 바꿔도 의미가 유지되도록.
            var soundIdPool = new Dictionary<long, string>();
            var kindBySoundId = new Dictionary<string, BmsNoteKind>(wavDefinitions.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < wavDefinitions.Count; i++)
            {
                (string rawId, string fileName) = wavDefinitions[i];
                string norm = GetOrInternSoundId(rawId.AsSpan(), extended, soundIdPool);
                kindBySoundId[norm] = ClassifyNoteKind(fileName);
            }

            var chart = new BmsChart { Bpm = bpm, SoundKinds = kindBySoundId };
            chart.Warnings.AddRange(warnings);
            var measuresByIndex = new Dictionary<int, BmsMeasure>();
            var measureLengthRatios = new Dictionary<int, double>();
            var measureBpmChanges = new Dictionary<int, List<(double BeatPosition, int Order, double Bpm)>>();
            int bpmChangeOrder = 0;
            var measureStops = new Dictionary<int, List<(double BeatPosition, int Order, double Units)>>();
            int stopOrder = 0;
            int undefinedStops = 0;
            var noteDataLines = new List<(int LineIdx, int MeasureIndex, int Channel)>(dataLineIndices.Count);

            // 1차 스캔: 마디/채널 번호를 한 번만 파싱해 채널 02(마디 길이 배율), 채널 03/08(BPM 변경)과 미지원 채널을 먼저 분류하고,
            // 노트 데이터 줄만 추려 둔다(중복 Trim/int.TryParse 제거).
            foreach (int lineIdx in dataLineIndices)
            {
                ReadOnlySpan<char> line = rawLines[lineIdx].AsSpan().Trim();
                ReadOnlySpan<char> measureSpan = line.Slice(1, 3);
                ReadOnlySpan<char> channelSpan = line.Slice(4, 2);

                if (!int.TryParse(measureSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int measureIndex)
                    || measureIndex < 0
                    || !int.TryParse(channelSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int channel))
                {
                    continue;
                }

                if (channel == 2)
                {
                    ReadOnlySpan<char> dataSpan = line.Slice(7);
                    // 극대 배율(#00102:1e308)은 totalMeasureBeats가 Infinity가 되어 마디 중간 변속 시 노트가 첫 구간으로 뭉친다.
                    // GRC2·sxtg2-update와 동일하게 1000(4/4 마디 1000개) 이하만 허용한다.
                    if (double.TryParse(dataSpan.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ratio)
                        && double.IsFinite(ratio)
                        && ratio > 0)
                    {
                        if (ratio <= MaxMeasureLengthRatio)
                        {
                            measureLengthRatios[measureIndex] = ratio;
                        }
                        else
                        {
                            chart.Warnings.Add($"마디 {measureIndex:D3}의 길이 배율({ratio})이 상한({MaxMeasureLengthRatio})을 넘어 무시했습니다(기본값 1.0 사용).");
                        }
                    }
                    continue;
                }

                if (channel == 1)
                {
                    continue;
                }

                if (channel == 3)
                {
                    ReadOnlySpan<char> dataSpan = line.Slice(7).Trim();
                    if (!dataSpan.IsEmpty && dataSpan.Length % 2 == 0)
                    {
                        int slots = dataSpan.Length / 2;
                        for (int s = 0; s < slots; s++)
                        {
                            ReadOnlySpan<char> hexSpan = dataSpan.Slice(s * 2, 2);
                            if (IsZeroSoundChunk(hexSpan))
                            {
                                continue;
                            }
                            if (int.TryParse(hexSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hexBpm) && hexBpm > 0)
                            {
                                if (!measureBpmChanges.TryGetValue(measureIndex, out var bpmList))
                                {
                                    bpmList = new List<(double, int, double)>();
                                    measureBpmChanges[measureIndex] = bpmList;
                                }
                                bpmList.Add(((double)s / slots, bpmChangeOrder++, hexBpm));
                            }
                        }
                    }
                    continue;
                }

                if (channel == 8)
                {
                    ReadOnlySpan<char> dataSpan = line.Slice(7).Trim();
                    int ch08Width = ReferenceTokenWidth(dataSpan.Length, chunkWidth, prefer2DigitCh08);
                    if (ch08Width > 0)
                    {
                        int slots = dataSpan.Length / ch08Width;
                        for (int s = 0; s < slots; s++)
                        {
                            ReadOnlySpan<char> refSpan = dataSpan.Slice(s * ch08Width, ch08Width);
                            if (IsZeroSoundChunk(refSpan))
                            {
                                continue;
                            }
                            string refKey = GetOrInternSoundId(refSpan, extended, soundIdPool);
                            if (bpmDefinitions.TryGetValue(refKey, out double refBpm) && IsValidBpm(refBpm))
                            {
                                if (!measureBpmChanges.TryGetValue(measureIndex, out var bpmList))
                                {
                                    bpmList = new List<(double, int, double)>();
                                    measureBpmChanges[measureIndex] = bpmList;
                                }
                                bpmList.Add(((double)s / slots, bpmChangeOrder++, refBpm));
                            }
                        }
                    }
                    continue;
                }

                if (channel == 9)
                {
                    ReadOnlySpan<char> dataSpan = line.Slice(7).Trim();
                    int ch09Width = ReferenceTokenWidth(dataSpan.Length, chunkWidth, prefer2DigitCh09);
                    int slots = ch09Width > 0 ? dataSpan.Length / ch09Width : 0;
                    for (int s = 0; s < slots; s++)
                    {
                        ReadOnlySpan<char> refSpan = dataSpan.Slice(s * ch09Width, ch09Width);
                        if (IsZeroSoundChunk(refSpan))
                        {
                            continue;
                        }

                        string stopKey = GetOrInternSoundId(refSpan, extended, soundIdPool);
                        if (!stopDefinitions.TryGetValue(stopKey, out double units))
                        {
                            undefinedStops++;
                            continue;
                        }

                        if (!measureStops.TryGetValue(measureIndex, out var stopList))
                        {
                            stopList = new List<(double, int, double)>();
                            measureStops[measureIndex] = stopList;
                        }
                        stopList.Add(((double)s / slots, stopOrder++, units));
                    }
                    continue;
                }

                if (!IsPlayableBmsChannel(channel))
                {
                    continue;
                }

                noteDataLines.Add((lineIdx, measureIndex, channel));
            }

            // 마디 길이 분수는 같은 마디의 여러 채널 줄에서 공유하므로 마디당 1회만 계산한다.
            var measureRatioFractions = new Dictionary<int, (int Num, int Denom)>(measureLengthRatios.Count);
            foreach (KeyValuePair<int, double> pair in measureLengthRatios)
            {
                measureRatioFractions[pair.Key] = ToPreciseFraction(pair.Value);
            }

            // 채널 51~69 (LNTYPE 1 / 롱노트 채널) 노트는 원본 LN 채널별로 모아 마디·박자 순 정렬 후
            // HoldStart/HoldEnd를 교대 부여한다. 이렇게 하면:
            //  1) BMS 파일에 마디가 비순차 기록되거나 동일 마디에 여러 줄이 겹쳐도 시작/끝이 뒤집히지 않는다.
            //  2) 7키/2P 확장 LN 채널(예: 51과 58이 둘 다 레인 11로 정규화)이 서로의 토글 상태를 침범하지 않는다.
            var lnNotesByRawChannel = new Dictionary<int, List<(int MeasureIndex, int Order, BmsNoteEvent Note)>>();
            int lnNoteOrder = 0;
            int widthMismatchLines = 0;

            foreach ((int lineIdx, int measureIndex, int channel) in noteDataLines)
            {
                ReadOnlySpan<char> line = rawLines[lineIdx].AsSpan().Trim();
                // "#00111: 0101"처럼 콜론 뒤에 빈칸이 있으면 길이가 홀수가 되어 줄 전체(노트 전부)가 빠졌다.
                ReadOnlySpan<char> dataSpan = line.Slice(7).Trim();
                if (dataSpan.IsEmpty)
                {
                    continue;
                }

                if (dataSpan.Length % chunkWidth != 0)
                {
                    // 확장(3자리) 차트에 2자리 줄이 섞이는 등 폭이 맞지 않는 줄은 노트를 통째로 잃는다. 조용히 버리지 않고 경고로 남긴다.
                    widthMismatchLines++;
                    continue;
                }

                double lengthRatio = measureLengthRatios.TryGetValue(measureIndex, out double r) ? r : 1.0;
                if (!measuresByIndex.TryGetValue(measureIndex, out BmsMeasure? targetMeasure))
                {
                    targetMeasure = new BmsMeasure(measureIndex, lengthRatio, bpm);
                    measuresByIndex[measureIndex] = targetMeasure;
                }

                (int ratioNum, int ratioDenom) = measureRatioFractions.TryGetValue(measureIndex, out var frac) ? frac : (1, 1);
                int slotCount = dataSpan.Length / chunkWidth;

                // 채널 51~59 (1P LN) 및 61~69 (2P LN) -> 일반 노트 채널(11~19 / 21~29)로 매핑하고 시작/끝 교대 적용
                bool isLnChannel = (channel is >= 51 and <= 59) || (channel is >= 61 and <= 69);
                int rawEffectiveChannel = isLnChannel ? channel - 40 : channel;
                int effectiveChannel = NormalizeToCoreChannel(rawEffectiveChannel);

                for (int slot = 0; slot < slotCount; slot++)
                {
                    ReadOnlySpan<char> chunk = dataSpan.Slice(slot * chunkWidth, chunkWidth);
                    if (IsZeroSoundChunk(chunk))
                    {
                        continue;
                    }

                    string normalized = GetOrInternSoundId(chunk, extended, soundIdPool);

                    long numerator = (long)slot * MeasureBeats * ratioNum;
                    long denominator = (long)slotCount * ratioDenom;
                    long gcd = Gcd(numerator, denominator);
                    numerator /= gcd;
                    denominator /= gcd;

                    if (numerator > int.MaxValue || denominator > int.MaxValue)
                    {
                        (int clampedNum, int clampedDenom) = ToFraction((double)numerator / Math.Max(1L, denominator), 10000);
                        numerator = clampedNum;
                        denominator = clampedDenom;
                    }

                    BmsNoteKind kind = isLnChannel
                        ? BmsNoteKind.Normal
                        : (kindBySoundId.TryGetValue(normalized, out BmsNoteKind found)
                            ? found
                            : BmsNoteKind.Normal);

                    var noteEvent = new BmsNoteEvent(effectiveChannel, (int)numerator, (int)denominator, normalized, kind, channel);
                    targetMeasure.Notes.Add(noteEvent);

                    if (isLnChannel)
                    {
                        if (!lnNotesByRawChannel.TryGetValue(channel, out var lnList))
                        {
                            lnList = new List<(int, int, BmsNoteEvent)>();
                            lnNotesByRawChannel[channel] = lnList;
                        }
                        lnList.Add((measureIndex, lnNoteOrder++, noteEvent));
                    }
                }
            }

            if (widthMismatchLines > 0)
            {
                chart.Warnings.Add($"노트 데이터 길이가 사운드 ID 폭({chunkWidth}자리)의 배수가 아닌 줄 {widthMismatchLines}개를 무시했습니다(#WAV ID 자릿수와 마디 데이터 자릿수를 맞추세요).");
            }

            ResolveLnChannelNotes(lnNotesByRawChannel, chart.Warnings);

            // #LNOBJ 후처리: 지정된 사운드 ID 노트를 HoldEnd로, 해당 레인에서 바로 앞 선행 노트를 HoldStart로 변환
            if (lnObjNormalizedIds is { Count: > 0 })
            {
                ApplyLnObjConversion(measuresByIndex.Values, lnObjNormalizedIds);
            }

            if (undefinedStops > 0)
            {
                chart.Warnings.Add($"#STOPxx 정의가 없는 정지(채널 09) {undefinedStops}개를 무시했습니다.");
            }

            // 노트가 하나도 없는 빈/주석 전용 파일은 Measures를 비워 둬서 주입부가 0노트 차트로 덮어쓰지 않게 한다.
            if (measuresByIndex.Count == 0)
            {
                return chart;
            }

            PopulateTimelineMeasures(chart, measuresByIndex, measureLengthRatios, measureBpmChanges, measureStops, bpm);
            return chart;
        }
    }
}
