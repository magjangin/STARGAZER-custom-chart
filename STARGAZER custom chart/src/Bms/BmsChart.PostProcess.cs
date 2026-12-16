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

            for (int i = 0; i <= maxMeasureIndex; i++)
            {
                double ratio = measureLengthRatios.TryGetValue(i, out double r) ? r : 1.0;
                measuresByIndex.TryGetValue(i, out BmsMeasure? measure);
                if (measure is not null)
                {
                    ratio = measure.LengthRatio;
                }

                if (!measureBpmChanges.TryGetValue(i, out var bpms) || bpms.Count == 0)
                {
                    // 비변속 마디: 기존 1마디 = 1 Area 공식 그대로 유지
                    if (measure is not null)
                    {
                        measure.Bpm = currentBpm;
                        chart.Measures.Add(measure);
                    }
                    else
                    {
                        chart.Measures.Add(new BmsMeasure(i, ratio, currentBpm));
                    }
                    continue;
                }

                // 마디 내 변속 이벤트를 박자 위치 → 파일 출현 순서로 안정 정렬하고 동일 위치는 마지막 값으로 병합
                bpms.Sort(static (a, b) =>
                {
                    int cmp = a.BeatPosition.CompareTo(b.BeatPosition);
                    return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                });

                var collapsed = new List<(double BeatPosition, double Bpm)>(bpms.Count);
                for (int k = 0; k < bpms.Count; k++)
                {
                    var item = bpms[k];
                    if (collapsed.Count > 0 && Math.Abs(collapsed[collapsed.Count - 1].BeatPosition - item.BeatPosition) < 1e-9)
                    {
                        collapsed[collapsed.Count - 1] = (item.BeatPosition, item.Bpm);
                    }
                    else
                    {
                        collapsed.Add((item.BeatPosition, item.Bpm));
                    }
                }

                // 변속 지점별로 실제 BPM이 바뀌는 구간(StartFrac, EndFrac, Bpm)을 분할 구성
                var segments = new List<(double StartFrac, double EndFrac, double Bpm)>(collapsed.Count + 1);
                double segStart = 0.0;
                double segBpm = currentBpm;
                double? trailingBpm = null;
                int startIdx = 0;
                if (collapsed.Count > 0 && collapsed[0].BeatPosition <= 1e-9)
                {
                    segBpm = collapsed[0].Bpm;
                    startIdx = 1;
                }

                for (int k = startIdx; k < collapsed.Count; k++)
                {
                    double pos = collapsed[k].BeatPosition;
                    double nextBpm = collapsed[k].Bpm;
                    if (pos <= segStart + 1e-9)
                    {
                        segBpm = nextBpm;
                        continue;
                    }
                    if (pos >= 1.0 - 1e-9)
                    {
                        // 마디 끝점(>= 1.0) 변속은 현재 구간 BPM을 덮어쓰지 않고 다음 마디 시작 BPM으로만 이월한다.
                        trailingBpm = nextBpm;
                        continue;
                    }
                    if (Math.Abs(nextBpm - segBpm) < 1e-9)
                    {
                        continue;
                    }

                    segments.Add((segStart, pos, segBpm));
                    segStart = pos;
                    segBpm = nextBpm;
                }
                segments.Add((segStart, 1.0, segBpm));
                currentBpm = trailingBpm ?? segBpm;

                // 마디 중간/다중 변속이 없으면(마디 시작 단일 변속 또는 동일 BPM 반복) 기존 단일 마디 그대로 유지
                if (segments.Count == 1)
                {
                    if (measure is not null)
                    {
                        measure.Bpm = segBpm;
                        chart.Measures.Add(measure);
                    }
                    else
                    {
                        chart.Measures.Add(new BmsMeasure(i, ratio, segBpm));
                    }
                    continue;
                }

                // 변속곡(마디 중간/다중 변속) 감지 시: 변속 지점마다 서브 Area(BmsMeasure)로 유연하게 분할하고
                // 각 노트는 단일 패스로 정확히 하나의 서브 마디에 배정한다(경계 중복/누락 방지).
                double totalMeasureBeats = MeasureBeats * ratio;
                var subMeasures = new BmsMeasure[segments.Count];
                for (int s = 0; s < segments.Count; s++)
                {
                    var (segStartFrac, segEndFrac, segmentBpm) = segments[s];
                    subMeasures[s] = new BmsMeasure(i, ratio * (segEndFrac - segStartFrac), segmentBpm);
                }

                if (measure is not null && measure.Notes.Count > 0)
                {
                    int lastSegIndex = segments.Count - 1;
                    for (int n = 0; n < measure.Notes.Count; n++)
                    {
                        BmsNoteEvent note = measure.Notes[n];
                        double noteBeat = (double)note.BeatNumerator / Math.Max(1, note.BeatDenominator);

                        int targetSeg = lastSegIndex;
                        for (int s = 0; s < lastSegIndex; s++)
                        {
                            double segEndBeat = segments[s].EndFrac * totalMeasureBeats;
                            if (noteBeat < segEndBeat - 1e-9)
                            {
                                targetSeg = s;
                                break;
                            }
                        }

                        double segStartBeat = segments[targetSeg].StartFrac * totalMeasureBeats;
                        double localBeat = Math.Max(0.0, noteBeat - segStartBeat);
                        (int localNum, int localDenom) = localBeat < 1e-9
                            ? (0, 1)
                            : ToFraction(localBeat, 192);
                        subMeasures[targetSeg].Notes.Add(new BmsNoteEvent(
                            note.Channel,
                            localNum,
                            localDenom,
                            note.SoundId,
                            note.Kind,
                            note.OriginalChannel));
                    }
                }

                for (int s = 0; s < subMeasures.Length; s++)
                {
                    chart.Measures.Add(subMeasures[s]);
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
