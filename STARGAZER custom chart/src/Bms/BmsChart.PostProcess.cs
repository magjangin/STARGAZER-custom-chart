using System;
using System.Collections.Generic;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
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

        private static void ResolveLnChannelNotes(
            Dictionary<int, List<(int MeasureIndex, int Order, BmsNoteEvent Note)>> lnNotesByRawChannel,
            List<string> warnings)
        {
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
                        warnings.Add("짝이 맞지 않는 홀수 개수의 LN 채널 노트가 있어 마지막 홀드 시작 노트를 일반 노트로 처리합니다.");
                    }
                }
            }
        }

        private static void PopulateTimelineMeasures(
            BmsChart chart,
            Dictionary<int, BmsMeasure> measuresByIndex,
            Dictionary<int, double> measureLengthRatios,
            Dictionary<int, List<(double BeatPosition, int Order, double Bpm)>> measureBpmChanges,
            double initialBpm)
        {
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

            double currentBpm = initialBpm;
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
