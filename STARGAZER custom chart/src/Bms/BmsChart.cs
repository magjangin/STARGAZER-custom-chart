using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace STARGAZER_custom_chart
{
    // BMS 텍스트 파서. 게임/Harmony/Unity 객체는 건드리지 않는다.
    // 범위: 기본/변속 BPM(#BPM 헤더, 채널 03/08, #BPM<id>), 마디 길이 변경(채널 02, 기본 4/4),
    // 롱노트(#WAV 키워드, #LNOBJ, 채널 51~59 / 61~69), 7K/9K/2P 채널 정규화.
    internal enum BmsNoteKind
    {
        Normal,
        HoldStart,
        HoldEnd,
    }

    internal sealed class BmsNoteEvent
    {
        public BmsNoteEvent(int channel, int beatNumerator, int beatDenominator, string soundId, BmsNoteKind kind, int originalChannel = 0)
        {
            Channel = channel;
            OriginalChannel = originalChannel != 0 ? originalChannel : channel;
            BeatNumerator = beatNumerator;
            BeatDenominator = beatDenominator;
            SoundId = soundId;
            Kind = kind;
        }

        public int Channel { get; internal set; }
        public int OriginalChannel { get; }
        public int BeatNumerator { get; }
        public int BeatDenominator { get; }
        public string SoundId { get; }
        public BmsNoteKind Kind { get; internal set; }
    }

    internal sealed class BmsMeasure
    {
        public BmsMeasure(int index, double lengthRatio = 1.0, double bpm = 120.0)
        {
            Index = index;
            LengthRatio = lengthRatio;
            Bpm = bpm;
        }

        public int Index { get; }
        public double LengthRatio { get; internal set; }
        public double Bpm { get; internal set; }
        public List<BmsNoteEvent> Notes { get; } = new List<BmsNoteEvent>();
    }

    internal sealed class BmsChart
    {
        // 기본 마디 길이(4/4 = 4비트). 채널 02(#mmm02)가 있는 마디는 LengthRatio 배율로 스케일한다.
        private const int MeasureBeats = 4;

        // BMS 채널을 게임의 4개 레인(16=위, 12=아래, 13=왼쪽, 11=오른쪽; HookNoteProbes.BmsInject 참고)에 매핑하기 위한 정규화.
        // 1P 7키/9키 및 2P 채널(21~29)을 1P 기본 4레인 채널(11, 12, 13, 16)로 순환 정규화한다.
        internal static int NormalizeToCoreChannel(int channel)
        {
            return channel switch
            {
                // 1P 기본 레인 채널 (16=위, 12=아래, 13=왼쪽, 11=오른쪽)
                11 or 12 or 13 or 16 => channel,
                // 1P 7K/9K 확장 건반 및 턴테이블
                14 => 16,
                15 => 12,
                18 => 11,
                19 => 13,
                // 2P 1P 대응 (21~29)
                26 => 16,
                22 => 12,
                23 => 13,
                21 => 11,
                24 => 16,
                25 => 12,
                28 => 11,
                29 => 13,
                _ => channel
            };
        }

        private const int MaxCachedCharts = 64;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, (DateTime LastWriteUtc, long FileLength, BmsChart Chart, long AccessSeq)> ChartCache =
            new Dictionary<string, (DateTime, long, BmsChart, long)>(StringComparer.OrdinalIgnoreCase);
        private static long _chartCacheAccessSeq;

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                ChartCache.Clear();
            }
        }

        public double Bpm { get; private set; } = 120;
        public List<BmsMeasure> Measures { get; } = new List<BmsMeasure>();
        public List<string> Warnings { get; } = new List<string>();

        // 사운드 ID -> 노트 종류. 로그로 매핑 결과를 확인할 수 있게 공개해 둔다.
        public IReadOnlyDictionary<string, BmsNoteKind> SoundKinds { get; private set; }
            = new Dictionary<string, BmsNoteKind>();

        public static BmsChart? TryGetOrParse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return null;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(filePath);
            }
            catch
            {
                return null;
            }

            bool exists;
            DateTime lastWriteUtc;
            long fileLength;
            try
            {
                var info = new FileInfo(fullPath);
                exists = info.Exists;
                lastWriteUtc = exists ? info.LastWriteTimeUtc : default;
                fileLength = exists ? info.Length : 0L;
            }
            catch
            {
                return null;
            }

            if (!exists)
            {
                lock (CacheLock)
                {
                    ChartCache.Remove(fullPath);
                }
                return null;
            }

            if (fileLength > SafeTextReader.MaxTextFileBytes)
            {
                lock (CacheLock)
                {
                    ChartCache.Remove(fullPath);
                }
                return null;
            }

            lock (CacheLock)
            {
                if (ChartCache.TryGetValue(fullPath, out var cached)
                    && cached.LastWriteUtc == lastWriteUtc
                    && cached.FileLength == fileLength)
                {
                    ChartCache[fullPath] = (cached.LastWriteUtc, cached.FileLength, cached.Chart, ++_chartCacheAccessSeq);
                    return cached.Chart;
                }
            }

            BmsChart? parsed = TryParseInternal(fullPath, sizeAlreadyChecked: true);
            lock (CacheLock)
            {
                if (parsed is null)
                {
                    ChartCache.Remove(fullPath);
                    return null;
                }

                if (!ChartCache.ContainsKey(fullPath) && ChartCache.Count >= MaxCachedCharts)
                {
                    string? oldestKey = null;
                    long oldestSeq = long.MaxValue;
                    foreach (var kvp in ChartCache)
                    {
                        if (kvp.Value.AccessSeq < oldestSeq)
                        {
                            oldestSeq = kvp.Value.AccessSeq;
                            oldestKey = kvp.Key;
                        }
                    }

                    if (oldestKey is not null)
                    {
                        ChartCache.Remove(oldestKey);
                    }
                }

                ChartCache[fullPath] = (lastWriteUtc, fileLength, parsed, ++_chartCacheAccessSeq);
            }

            return parsed;
        }

        // 확장(3자리) 포맷이면 앞자리 0을 떼어 기존 2자리 체계로 맞춘다.
        private static string NormalizeSoundId(ReadOnlySpan<char> id, bool extended)
        {
            if (extended && id.Length == 3 && id[0] == '0')
            {
                id = id.Slice(1);
            }

            return id.ToString();
        }

        // 노트 수천 개를 파싱할 때 동일 사운드 ID("01" 등)를 매번 string으로 할당하지 않기 위한 Span 키 패킹.
        private static string GetOrInternSoundId(ReadOnlySpan<char> id, bool extended, Dictionary<long, string> pool)
        {
            if (extended && id.Length == 3 && id[0] == '0')
            {
                id = id.Slice(1);
            }

            if (id.Length is >= 1 and <= 3 && id[0] <= 0x7F && (id.Length < 2 || id[1] <= 0x7F) && (id.Length < 3 || id[2] <= 0x7F))
            {
                long key = id.Length;
                for (int i = 0; i < id.Length; i++)
                {
                    char c = id[i];
                    if (c is >= 'a' and <= 'z')
                    {
                        c = (char)(c - 'a' + 'A');
                    }

                    key = (key << 8) | c;
                }

                if (pool.TryGetValue(key, out string? existing))
                {
                    return existing;
                }

                string created = id.ToString();
                pool[key] = created;
                return created;
            }

            return id.ToString();
        }

        private static bool IsPlayableBmsChannel(int channel)
        {
            return (channel is (>= 11 and <= 16) or 18 or 19)
                || (channel is (>= 21 and <= 26) or 28 or 29)
                || (channel is (>= 51 and <= 56) or 58 or 59)
                || (channel is (>= 61 and <= 66) or 68 or 69);
        }

        private static bool IsAsciiAlphaNumeric(ReadOnlySpan<char> span)
        {
            if (span.IsEmpty)
            {
                return false;
            }

            for (int i = 0; i < span.Length; i++)
            {
                char c = span[i];
                bool ok = (c is >= '0' and <= '9') || (c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z');
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsZeroSoundChunk(ReadOnlySpan<char> chunk)
        {
            for (int i = 0; i < chunk.Length; i++)
            {
                if (chunk[i] != '0')
                {
                    return false;
                }
            }

            return true;
        }

        // 롱노트 마커는 #WAV 파일명으로 판단한다. 한국어/영어/중국어 키워드를 모두 지원:
        //   #WAV002 hold 시작.wav / #WAV003 hold 끝.wav / #WAV004 hold 开始.wav / #WAV005 hold 结束.wav
        private static BmsNoteKind ClassifyNoteKind(string fileName)
        {
            if (fileName.IndexOf("hold", StringComparison.OrdinalIgnoreCase) < 0
                && fileName.IndexOf("long", StringComparison.OrdinalIgnoreCase) < 0
                && fileName.IndexOf("롱", StringComparison.Ordinal) < 0
                && fileName.IndexOf("长", StringComparison.Ordinal) < 0
                && fileName.IndexOf("長", StringComparison.Ordinal) < 0)
            {
                return BmsNoteKind.Normal;
            }

            if (fileName.IndexOf("시작", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.IndexOf("开始", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("開始", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("起始", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("起点", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("头", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("頭", StringComparison.Ordinal) >= 0)
            {
                return BmsNoteKind.HoldStart;
            }

            if (fileName.IndexOf("끝", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("end", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.IndexOf("tail", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.IndexOf("结束", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("終了", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("终止", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("终点", StringComparison.Ordinal) >= 0
                || fileName.IndexOf("尾", StringComparison.Ordinal) >= 0)
            {
                return BmsNoteKind.HoldEnd;
            }

            return BmsNoteKind.Normal;
        }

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

                // 마디 데이터(#mmmcc:)가 시작되면 헤더 영역이 끝난 것이므로 조기 탈출
                if (line.Length >= 7 && line[6] == ':' && char.IsDigit(line[1]) && char.IsDigit(line[2]) && char.IsDigit(line[3]))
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

        public static BmsChart? TryParse(string filePath) => TryParseInternal(filePath, sizeAlreadyChecked: false);

        private static BmsChart? TryParseInternal(string filePath, bool sizeAlreadyChecked)
        {
            // 상한을 넘는 파일은 읽지 않는다(엉뚱한 대용량 파일을 .bms로 두었을 때의 메모리/시간 낭비 방지).
            if (!sizeAlreadyChecked && (!File.Exists(filePath) || SafeTextReader.IsTooLarge(filePath)))
            {
                return null;
            }

            string[] rawLines = SafeTextReader.ReadAllLines(filePath);
            var dataLineIndices = new List<int>(rawLines.Length);
            var wavDefinitions = new List<(string RawId, string FileName)>();
            var rawBpmDefinitions = new List<(string RawId, double Bpm)>();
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
                            && double.IsFinite(parsedBpm)
                            && parsedBpm > 0)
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
                                && double.IsFinite(indexedBpm)
                                && indexedBpm > 0)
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

            bool has3CharBpmDef = false;
            bool has2CharBpmDef = false;
            for (int i = 0; i < rawBpmDefinitions.Count; i++)
            {
                int rawLen = rawBpmDefinitions[i].RawId.Length;
                if (rawLen == 3)
                {
                    has3CharBpmDef = true;
                }
                else if (rawLen == 2)
                {
                    has2CharBpmDef = true;
                }

                if (has3CharBpmDef && has2CharBpmDef)
                {
                    break;
                }
            }
            bool prefer2DigitCh08 = extended && !has3CharBpmDef && has2CharBpmDef;

            var bpmDefinitions = new Dictionary<string, double>(rawBpmDefinitions.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawBpmDefinitions.Count; i++)
            {
                (string rawBpmId, double indexedBpm) = rawBpmDefinitions[i];
                bpmDefinitions[NormalizeSoundId(rawBpmId.AsSpan(), extended)] = indexedBpm;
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
            var noteDataLines = new List<(int LineIdx, int MeasureIndex, int Channel)>(dataLineIndices.Count);
            bool hasStop = false;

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
                    if (double.TryParse(dataSpan.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ratio)
                        && double.IsFinite(ratio)
                        && ratio > 0)
                    {
                        measureLengthRatios[measureIndex] = ratio;
                    }
                    continue;
                }

                if (channel == 1)
                {
                    continue;
                }

                if (channel == 3)
                {
                    ReadOnlySpan<char> dataSpan = line.Slice(7);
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
                    ReadOnlySpan<char> dataSpan = line.Slice(7);
                    int ch08Width = 0;
                    if (!dataSpan.IsEmpty)
                    {
                        if (prefer2DigitCh08 && dataSpan.Length % 2 == 0)
                        {
                            ch08Width = 2;
                        }
                        else if (dataSpan.Length % chunkWidth == 0)
                        {
                            ch08Width = chunkWidth;
                        }
                        else if (extended && dataSpan.Length % 2 == 0)
                        {
                            ch08Width = 2;
                        }
                    }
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
                            if (bpmDefinitions.TryGetValue(refKey, out double refBpm) && double.IsFinite(refBpm) && refBpm > 0)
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
                    hasStop = true;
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
                measureRatioFractions[pair.Key] = ToFraction(pair.Value);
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
                ReadOnlySpan<char> dataSpan = line.Slice(7);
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

            bool warnedUnpairedLn = false;
            foreach (List<(int MeasureIndex, int Order, BmsNoteEvent Note)> lnList in lnNotesByRawChannel.Values)
            {
                lnList.Sort(static (a, b) =>
                {
                    int cmp = a.MeasureIndex.CompareTo(b.MeasureIndex);
                    if (cmp != 0)
                    {
                        return cmp;
                    }

                    long lhs = (long)a.Note.BeatNumerator * Math.Max(1, b.Note.BeatDenominator);
                    long rhs = (long)b.Note.BeatNumerator * Math.Max(1, a.Note.BeatDenominator);
                    cmp = lhs.CompareTo(rhs);
                    return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                });

                bool holding = false;
                for (int i = 0; i < lnList.Count; i++)
                {
                    lnList[i].Note.Kind = holding ? BmsNoteKind.HoldEnd : BmsNoteKind.HoldStart;
                    holding = !holding;
                }

                if (holding && lnList.Count > 0)
                {
                    lnList[lnList.Count - 1].Note.Kind = BmsNoteKind.Normal;
                    if (!warnedUnpairedLn)
                    {
                        warnedUnpairedLn = true;
                        chart.Warnings.Add("짝이 맞지 않는 홀수 개수의 LN 채널 노트가 있어 마지막 홀드 시작 노트를 일반 노트로 처리합니다.");
                    }
                }
            }

            // #LNOBJ 후처리: 지정된 사운드 ID 노트를 HoldEnd로, 해당 레인에서 바로 앞 선행 노트를 HoldStart로 변환
            if (lnObjNormalizedIds is { Count: > 0 })
            {
                ApplyLnObjConversion(measuresByIndex.Values, lnObjNormalizedIds);
            }

            if (hasStop)
            {
                chart.Warnings.Add("STOP 기믹(채널 09)은 지원하지 않아 무시됩니다.");
            }

            // 노트가 하나도 없는 빈/주석 전용 파일은 Measures를 비워 둬서 주입부가 0노트 차트로 덮어쓰지 않게 한다.
            if (measuresByIndex.Count == 0)
            {
                return chart;
            }

            // 중간에 비어있는 마디(노트가 없는 마디)가 누락되면 타임라인 영역(Area) 순서가 당겨져
            // 노트가 곡보다 일찍 끝나고 박자가 어긋나게 된다. 0부터 maxIndex까지 모든 마디를 순서대로 채운다.
            // 노트 뒤의 고아 ch 02/03/08 줄 때문에 불필요한 빈 마디가 꼬리에 붙지 않도록 마지막 노트 마디까지만 생성한다.
            // 채널 03/08에서 추출한 마디별 BPM 변경은 박자 슬롯 순으로 정렬한 뒤 순차 누적 적용한다.
            int maxMeasureIndex = 0;
            foreach (int key in measuresByIndex.Keys)
            {
                if (key > maxMeasureIndex)
                {
                    maxMeasureIndex = key;
                }
            }

            double currentBpm = bpm;
            bool warnedMultiBpmInMeasure = false;
            bool warnedMidMeasureBpm = false;

            for (int i = 0; i <= maxMeasureIndex; i++)
            {
                if (measureBpmChanges.TryGetValue(i, out var bpms) && bpms.Count > 0)
                {
                    if (bpms.Count > 1)
                    {
                        bpms.Sort(static (a, b) =>
                        {
                            int cmp = a.BeatPosition.CompareTo(b.BeatPosition);
                            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                        });
                        if (!warnedMultiBpmInMeasure)
                        {
                            warnedMultiBpmInMeasure = true;
                            chart.Warnings.Add("마디 내 다중 BPM 변경은 지원하지 않아 해당 마디의 마지막 BPM으로 근사 적용됩니다.");
                        }
                    }
                    else if (bpms[0].BeatPosition > 0 && !warnedMidMeasureBpm)
                    {
                        // 마디 중간의 단일 변속도 마디 시작부터 적용된다(Area 단위 BPM). 다중 변속 경고와 같은 근사이므로 한 번만 알린다.
                        warnedMidMeasureBpm = true;
                        chart.Warnings.Add("마디 중간 위치의 BPM 변경은 지원하지 않아 해당 마디 시작부터 적용됩니다.");
                    }
                    currentBpm = bpms[bpms.Count - 1].Bpm;
                }

                if (measuresByIndex.TryGetValue(i, out BmsMeasure? measure))
                {
                    measure.Bpm = currentBpm;
                    chart.Measures.Add(measure);
                }
                else
                {
                    double ratio = measureLengthRatios.TryGetValue(i, out double r) ? r : 1.0;
                    chart.Measures.Add(new BmsMeasure(i, ratio, currentBpm));
                }
            }

            return chart;
        }

        private static bool IsIgnoredWavExtensionDirective(ReadOnlySpan<char> line)
        {
            return HasDirectivePrefix(line, "#WAVCMD")
                || HasDirectivePrefix(line, "#WAVVOL")
                || HasDirectivePrefix(line, "#WAVPAN");
        }

        private static bool IsIgnoredBpmExtensionDirective(ReadOnlySpan<char> line)
        {
            return HasDirectivePrefix(line, "#BPMMAX")
                || HasDirectivePrefix(line, "#BPMMIN")
                || HasDirectivePrefix(line, "#BPMINFO");
        }

        private static readonly string[] FlowControlDirectives =
        {
            "#RANDOM", "#SETRANDOM", "#ENDRANDOM", "#IF", "#ELSEIF", "#ELSE", "#ENDIF",
            "#SWITCH", "#SETSWITCH", "#CASE", "#SKIP", "#DEF", "#ENDSW",
        };

        private static bool IsFlowControlDirective(ReadOnlySpan<char> line)
        {
            // BMS 흐름 제어 지시어 전체(#RANDOM 계열 + #SWITCH 계열). 하나라도 있으면 모든 분기가 병합된다는 경고를 남긴다.
            foreach (string directive in FlowControlDirectives)
            {
                if (HasDirectivePrefix(line, directive))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasDirectivePrefix(ReadOnlySpan<char> line, string directive)
        {
            return line.Length >= directive.Length
                && line.Slice(0, directive.Length).Equals(directive.AsSpan(), StringComparison.OrdinalIgnoreCase)
                && (line.Length == directive.Length || char.IsWhiteSpace(line[directive.Length]));
        }

        // #LNOBJ 후처리: 모든 마디의 노트를 순회하며 SoundId가 lnObjNormalizedIds에 속한 노트를 HoldEnd로,
        // 동일 원본 채널에서 바로 앞선 Normal 노트를 HoldStart로 승격한다.
        // 정규화 레인이 아닌 원본 채널로 묶어야 7K/2P 확장 채널(예: 11과 18/21) 간 교차 오염을 막을 수 있다.
        private static void ApplyLnObjConversion(IEnumerable<BmsMeasure> measures, HashSet<string> lnObjNormalizedIds)
        {
            var notesByChannel = new Dictionary<int, List<BmsNoteEvent>>();
            var orderedMeasures = new List<BmsMeasure>(measures);
            orderedMeasures.Sort(static (a, b) => a.Index.CompareTo(b.Index));

            var measureNotesBuffer = new List<(BmsNoteEvent Note, int Order)>();
            foreach (BmsMeasure measure in orderedMeasures)
            {
                measureNotesBuffer.Clear();
                for (int i = 0; i < measure.Notes.Count; i++)
                {
                    measureNotesBuffer.Add((measure.Notes[i], i));
                }

                // 각 마디 내 노트 정렬: 정확한 분수 교차곱 기준 박자 오름차순 + 동일 박자 삽입 순서 유지
                measureNotesBuffer.Sort(static (a, b) =>
                {
                    long lhs = (long)a.Note.BeatNumerator * Math.Max(1, b.Note.BeatDenominator);
                    long rhs = (long)b.Note.BeatNumerator * Math.Max(1, a.Note.BeatDenominator);
                    int cmp = lhs.CompareTo(rhs);
                    return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                });

                for (int i = 0; i < measureNotesBuffer.Count; i++)
                {
                    BmsNoteEvent note = measureNotesBuffer[i].Note;
                    if (!notesByChannel.TryGetValue(note.OriginalChannel, out var list))
                    {
                        list = new List<BmsNoteEvent>();
                        notesByChannel[note.OriginalChannel] = list;
                    }
                    list.Add(note);
                }
            }

            foreach (KeyValuePair<int, List<BmsNoteEvent>> kvp in notesByChannel)
            {
                int origChannel = kvp.Key;
                if ((origChannel is >= 51 and <= 59) || (origChannel is >= 61 and <= 69))
                {
                    continue;
                }

                List<BmsNoteEvent> channelNotes = kvp.Value;
                for (int i = 0; i < channelNotes.Count; i++)
                {
                    BmsNoteEvent current = channelNotes[i];
                    if (lnObjNormalizedIds.Contains(current.SoundId)
                        && (current.Kind == BmsNoteKind.Normal || current.Kind == BmsNoteKind.HoldEnd))
                    {
                        // 바로 직전 노트가 일반(Normal) 노드일 때만 롱노트 쌍으로 승격한다.
                        // 이전 노트가 이미 HoldEnd/HoldStart이면 기존 롱노트를 감싸며 깨뜨리지 않도록 건너뛴다.
                        if (i > 0 && channelNotes[i - 1].Kind == BmsNoteKind.Normal)
                        {
                            channelNotes[i - 1].Kind = BmsNoteKind.HoldStart;
                            current.Kind = BmsNoteKind.HoldEnd;
                        }
                        else if (current.Kind == BmsNoteKind.HoldEnd
                            && !(i > 0 && channelNotes[i - 1].Kind == BmsNoteKind.HoldStart))
                        {
                            current.Kind = BmsNoteKind.Normal;
                        }
                    }
                }
            }
        }

        internal static (int Numerator, int Denominator) ToFraction(double value, int maxDenominator = 192)
        {
            if (!double.IsFinite(value) || value <= 0)
            {
                return (1, 1);
            }

            if (Math.Abs(value - 1.0) < 1e-6)
            {
                return (1, 1);
            }

            if (maxDenominator < 1)
            {
                maxDenominator = 1;
            }

            const double MaxRatio = 10000.0;
            if (value > MaxRatio)
            {
                value = MaxRatio;
            }

            double minThreshold = 0.5 / maxDenominator;
            if (value < minThreshold)
            {
                return (1, maxDenominator);
            }

            int bestNum = Math.Max(1, (int)Math.Round(value));
            int bestDenom = 1;
            double bestError = Math.Abs(value - bestNum);

            for (int denom = 1; denom <= maxDenominator; denom++)
            {
                long numLong = (long)Math.Round(value * denom);
                if (numLong <= 0 || numLong > int.MaxValue)
                {
                    continue;
                }

                int num = (int)numLong;
                double error = Math.Abs(value - (double)num / denom);
                if (error < bestError - 1e-9)
                {
                    bestError = error;
                    bestNum = num;
                    bestDenom = denom;
                    if (error < 1e-6)
                    {
                        break;
                    }
                }
            }

            int gcd = (int)Gcd(bestNum, bestDenom);
            return (bestNum / gcd, bestDenom / gcd);
        }

        private static long Gcd(long a, long b)
        {
            if (a == 0)
            {
                return Math.Max(b, 1);
            }

            while (b != 0)
            {
                (a, b) = (b, a % b);
            }

            return Math.Max(a, 1);
        }
    }
}
