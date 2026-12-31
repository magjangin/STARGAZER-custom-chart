using System;
using System.Collections.Generic;
using System.Globalization;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
        /// <summary>마디 데이터에서 노트가 아닌 것(마디 길이·변속·정지)을 모두 읽고, 노트 줄은 위치만 추려 둔 결과.</summary>
        private sealed class MeasureData
        {
            public readonly Dictionary<int, double> LengthRatios = new Dictionary<int, double>();
            public readonly Dictionary<int, List<(double BeatPosition, int Order, double Bpm)>> BpmChanges = new Dictionary<int, List<(double, int, double)>>();
            public readonly Dictionary<int, List<(double BeatPosition, int Order, double Units)>> Stops = new Dictionary<int, List<(double, int, double)>>();
            public readonly List<(int LineIdx, int MeasureIndex, int Channel)> NoteLines;
            public int UndefinedStops;
            private int _bpmOrder;
            private int _stopOrder;

            public MeasureData(int lineCount) => NoteLines = new List<(int, int, int)>(lineCount);

            public void AddBpm(int measureIndex, double position, double bpm) => ListOf(BpmChanges, measureIndex).Add((position, _bpmOrder++, bpm));

            public void AddStop(int measureIndex, double position, double units) => ListOf(Stops, measureIndex).Add((position, _stopOrder++, units));

            private static List<(double, int, double)> ListOf(Dictionary<int, List<(double, int, double)>> byMeasure, int measureIndex)
            {
                if (!byMeasure.TryGetValue(measureIndex, out var list))
                {
                    list = new List<(double, int, double)>();
                    byMeasure[measureIndex] = list;
                }
                return list;
            }
        }

        // 1차 스캔: 마디/채널 번호를 한 번만 파싱해 채널 02(마디 길이 배율), 채널 03/08(BPM 변경)과 미지원 채널을 먼저 분류하고,
        // 노트 데이터 줄만 추려 둔다(중복 Trim/int.TryParse 제거).
        private static MeasureData ReadMeasureData(string[] rawLines, List<int> dataLineIndices, SoundIdTable ids, List<string> warnings)
        {
            var measures = new MeasureData(dataLineIndices.Count);
            foreach (int lineIdx in dataLineIndices)
            {
                ReadOnlySpan<char> line = rawLines[lineIdx].AsSpan().Trim();
                if (!int.TryParse(line.Slice(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int measureIndex)
                    || !int.TryParse(line.Slice(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int channel))
                {
                    continue;
                }

                ReadOnlySpan<char> data = line.Slice(7).Trim();
                switch (channel)
                {
                    case 2:
                        ReadMeasureLength(measures, measureIndex, data, warnings);
                        break;
                    case 3:
                        ReadHexBpmChanges(measures, measureIndex, data);
                        break;
                    case 8:
                        ReadBpmReferences(measures, measureIndex, data, ids);
                        break;
                    case 9:
                        ReadStopReferences(measures, measureIndex, data, ids);
                        break;
                    default:
                        if (IsPlayableBmsChannel(channel))
                        {
                            measures.NoteLines.Add((lineIdx, measureIndex, channel));
                        }
                        break;
                }
            }

            return measures;
        }

        private static void ReadMeasureLength(MeasureData measures, int measureIndex, ReadOnlySpan<char> data, List<string> warnings)
        {
            if (!TryParseNumber(data, out double ratio) || !double.IsFinite(ratio) || ratio <= 0)
            {
                return;
            }

            // 극대 배율(#00102:1e308)은 totalMeasureBeats가 Infinity가 되어 마디 중간 변속 시 노트가 첫 구간으로 뭉친다.
            // GRC2·sxtg2-update와 동일하게 1000(4/4 마디 1000개) 이하만 허용한다.
            if (ratio <= MaxMeasureLengthRatio)
            {
                measures.LengthRatios[measureIndex] = ratio;
            }
            else
            {
                warnings.Add($"마디 {measureIndex:D3}의 길이 배율({ratio})이 상한({MaxMeasureLengthRatio})을 넘어 무시했습니다(기본값 1.0 사용).");
            }
        }

        private static void ReadHexBpmChanges(MeasureData measures, int measureIndex, ReadOnlySpan<char> data)
        {
            if (data.Length % 2 != 0)
            {
                return;
            }

            int slots = data.Length / 2;
            for (int s = 0; s < slots; s++)
            {
                ReadOnlySpan<char> hex = data.Slice(s * 2, 2);
                if (!IsZeroSoundChunk(hex)
                    && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int bpm)
                    && bpm > 0)
                {
                    measures.AddBpm(measureIndex, (double)s / slots, bpm);
                }
            }
        }

        private static void ReadBpmReferences(MeasureData measures, int measureIndex, ReadOnlySpan<char> data, SoundIdTable ids)
        {
            int width = ReferenceTokenWidth(data.Length, ids.ChunkWidth, ids.Prefer2DigitBpm);
            int slots = width > 0 ? data.Length / width : 0;
            for (int s = 0; s < slots; s++)
            {
                ReadOnlySpan<char> id = data.Slice(s * width, width);
                if (!IsZeroSoundChunk(id) && ids.Bpms.TryGetValue(ids.Intern(id), out double bpm) && IsValidBpm(bpm))
                {
                    measures.AddBpm(measureIndex, (double)s / slots, bpm);
                }
            }
        }

        private static void ReadStopReferences(MeasureData measures, int measureIndex, ReadOnlySpan<char> data, SoundIdTable ids)
        {
            int width = ReferenceTokenWidth(data.Length, ids.ChunkWidth, ids.Prefer2DigitStop);
            int slots = width > 0 ? data.Length / width : 0;
            for (int s = 0; s < slots; s++)
            {
                ReadOnlySpan<char> id = data.Slice(s * width, width);
                if (IsZeroSoundChunk(id))
                {
                    continue;
                }

                if (ids.Stops.TryGetValue(ids.Intern(id), out double units))
                {
                    measures.AddStop(measureIndex, (double)s / slots, units);
                }
                else
                {
                    measures.UndefinedStops++;
                }
            }
        }

        private static Dictionary<int, BmsMeasure> ReadNotes(string[] rawLines, MeasureData measures, SoundIdTable ids, double bpm, List<string> warnings)
        {
            var measuresByIndex = new Dictionary<int, BmsMeasure>();
            Dictionary<int, (int Num, int Denom)> ratioFractions = BuildRatioFractions(measures.LengthRatios);

            // 채널 51~69 (LNTYPE 1 / 롱노트 채널) 노트는 원본 LN 채널별로 모아 마디·박자 순 정렬 후
            // HoldStart/HoldEnd를 교대 부여한다. 이렇게 하면:
            //  1) BMS 파일에 마디가 비순차 기록되거나 동일 마디에 여러 줄이 겹쳐도 시작/끝이 뒤집히지 않는다.
            //  2) 7키/2P 확장 LN 채널(예: 51과 58이 둘 다 레인 11로 정규화)이 서로의 토글 상태를 침범하지 않는다.
            var lnNotesByRawChannel = new Dictionary<int, List<(int MeasureIndex, int Order, BmsNoteEvent Note)>>();
            int lnNoteOrder = 0;
            int widthMismatchLines = 0;
            int chunkWidth = ids.ChunkWidth;

            foreach ((int lineIdx, int measureIndex, int channel) in measures.NoteLines)
            {
                if (!TryReadNoteLine(rawLines[lineIdx], measureIndex, channel, measures, ratioFractions, measuresByIndex, ids, bpm, lnNotesByRawChannel, ref lnNoteOrder))
                {
                    widthMismatchLines++;
                }
            }

            if (widthMismatchLines > 0)
            {
                warnings.Add($"노트 데이터 길이가 사운드 ID 폭({chunkWidth}자리)의 배수가 아닌 줄 {widthMismatchLines}개를 무시했습니다(#WAV ID 자릿수와 마디 데이터 자릿수를 맞추세요).");
            }

            ResolveLnChannelNotes(lnNotesByRawChannel, warnings);

            // #LNOBJ 후처리: 지정된 사운드 ID 노트를 HoldEnd로, 해당 레인에서 바로 앞 선행 노트를 HoldStart로 변환
            if (ids.LnObjIds.Count > 0)
            {
                ApplyLnObjConversion(measuresByIndex.Values, ids.LnObjIds);
            }

            return measuresByIndex;
        }

        private static Dictionary<int, (int Num, int Denom)> BuildRatioFractions(Dictionary<int, double> lengthRatios)
        {
            // 마디 길이 분수는 같은 마디의 여러 채널 줄에서 공유하므로 마디당 1회만 계산한다.
            var ratioFractions = new Dictionary<int, (int Num, int Denom)>(lengthRatios.Count);
            foreach (KeyValuePair<int, double> pair in lengthRatios)
            {
                ratioFractions[pair.Key] = ToPreciseFraction(pair.Value);
            }

            return ratioFractions;
        }

        /// <summary>한 노트 줄을 해석해 마디에 추가한다. 사운드 ID 폭 배수가 아니면 false를 반환한다.</summary>
        private static bool TryReadNoteLine(
            string rawLine,
            int measureIndex,
            int channel,
            MeasureData measures,
            Dictionary<int, (int Num, int Denom)> ratioFractions,
            Dictionary<int, BmsMeasure> measuresByIndex,
            SoundIdTable ids,
            double bpm,
            Dictionary<int, List<(int MeasureIndex, int Order, BmsNoteEvent Note)>> lnNotesByRawChannel,
            ref int lnNoteOrder)
        {
            int chunkWidth = ids.ChunkWidth;
            // "#00111: 0101"처럼 콜론 뒤에 빈칸이 있으면 길이가 홀수가 되어 줄 전체(노트 전부)가 빠졌다.
            ReadOnlySpan<char> data = rawLine.AsSpan().Trim().Slice(7).Trim();
            if (data.IsEmpty)
            {
                return true;
            }

            if (data.Length % chunkWidth != 0)
            {
                // 확장(3자리) 차트에 2자리 줄이 섞이는 등 폭이 맞지 않는 줄은 노트를 통째로 잃는다. 조용히 버리지 않고 경고로 남긴다.
                return false;
            }

            BmsMeasure measure = GetOrCreateMeasure(measuresByIndex, measures.LengthRatios, measureIndex, bpm);
            (int Num, int Denom) ratio = ratioFractions.TryGetValue(measureIndex, out var fraction) ? fraction : (1, 1);
            int slotCount = data.Length / chunkWidth;

            // 채널 51~59 (1P LN) 및 61~69 (2P LN) -> 일반 노트 채널(11~19 / 21~29)로 매핑하고 시작/끝 교대 적용
            bool isLnChannel = channel is (>= 51 and <= 59) or (>= 61 and <= 69);
            int effectiveChannel = NormalizeToCoreChannel(isLnChannel ? channel - 40 : channel);

            for (int slot = 0; slot < slotCount; slot++)
            {
                ReadOnlySpan<char> chunk = data.Slice(slot * chunkWidth, chunkWidth);
                if (IsZeroSoundChunk(chunk))
                {
                    continue;
                }

                string soundId = ids.Intern(chunk);
                (int numerator, int denominator) = SlotBeat(slot, slotCount, ratio);
                BmsNoteKind kind = !isLnChannel && ids.KindBySoundId.TryGetValue(soundId, out BmsNoteKind found)
                    ? found
                    : BmsNoteKind.Normal;

                var note = new BmsNoteEvent(effectiveChannel, numerator, denominator, soundId, kind, channel);
                measure.Notes.Add(note);

                if (isLnChannel)
                {
                    AddLnChannelNote(lnNotesByRawChannel, channel, measureIndex, ref lnNoteOrder, note);
                }
            }

            return true;
        }

        private static BmsMeasure GetOrCreateMeasure(
            Dictionary<int, BmsMeasure> measuresByIndex,
            Dictionary<int, double> lengthRatios,
            int measureIndex,
            double bpm)
        {
            if (!measuresByIndex.TryGetValue(measureIndex, out BmsMeasure? measure))
            {
                double lengthRatio = lengthRatios.TryGetValue(measureIndex, out double r) ? r : 1.0;
                measure = new BmsMeasure(measureIndex, lengthRatio, bpm);
                measuresByIndex[measureIndex] = measure;
            }

            return measure;
        }

        private static void AddLnChannelNote(
            Dictionary<int, List<(int MeasureIndex, int Order, BmsNoteEvent Note)>> lnNotesByRawChannel,
            int channel,
            int measureIndex,
            ref int lnNoteOrder,
            BmsNoteEvent note)
        {
            if (!lnNotesByRawChannel.TryGetValue(channel, out var lnNotes))
            {
                lnNotes = new List<(int, int, BmsNoteEvent)>();
                lnNotesByRawChannel[channel] = lnNotes;
            }

            lnNotes.Add((measureIndex, lnNoteOrder++, note));
        }

        /// <summary>마디 안 칸 위치를 박 단위의 약분한 분수로 바꾼다.</summary>
        private static (int Numerator, int Denominator) SlotBeat(int slot, int slotCount, (int Num, int Denom) ratio)
        {
            long numerator = (long)slot * MeasureBeats * ratio.Num;
            long denominator = (long)slotCount * ratio.Denom;
            long gcd = Gcd(numerator, denominator);
            numerator /= gcd;
            denominator /= gcd;
            return numerator > int.MaxValue || denominator > int.MaxValue
                ? ToFraction((double)numerator / Math.Max(1L, denominator), 10000)
                : ((int)numerator, (int)denominator);
        }
    }
}
