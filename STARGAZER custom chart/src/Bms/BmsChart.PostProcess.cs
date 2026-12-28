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

        // 정의(#BPMxx / #STOPxx)의 ID가 전부 두 글자인가. iBMSC 계열 편집기는 #WAV001 차트에서도 채널 08/09를 두 글자로 저장한다.
        private static bool HasOnlyTwoCharIds(List<(string RawId, double Value)> definitions)
        {
            foreach ((string rawId, double _) in definitions)
            {
                if (rawId.Length != 2)
                {
                    return false;
                }
            }

            return definitions.Count > 0;
        }

        // 채널 08/09 줄의 값 하나가 몇 글자인가. 나눠떨어지지 않으면 0(줄을 무시).
        private static int ReferenceTokenWidth(int dataLength, int chunkWidth, bool preferTwoDigits)
        {
            if (dataLength == 0)
            {
                return 0;
            }

            if (preferTwoDigits && dataLength % 2 == 0)
            {
                return 2;
            }

            if (dataLength % chunkWidth == 0)
            {
                return chunkWidth;
            }

            return dataLength % 2 == 0 ? 2 : 0;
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
        // "홀드 시작"은 DEFLATE·PLATiNA LAB·PUMP IT UP RISE 차트의 표기다. 차트를 옮겨 와도 롱노트로 읽는다.
        private static BmsNoteKind ClassifyNoteKind(string fileName)
        {
            if (fileName.IndexOf("hold", StringComparison.OrdinalIgnoreCase) < 0
                && fileName.IndexOf("long", StringComparison.OrdinalIgnoreCase) < 0
                && fileName.IndexOf("롱", StringComparison.Ordinal) < 0
                && fileName.IndexOf("홀드", StringComparison.Ordinal) < 0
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
            Dictionary<int, List<(double BeatPosition, int Order, double Units)>> measureStops,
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

                bool hasStops = measureStops.TryGetValue(i, out var stops) && stops.Count > 0;
                if (!measureBpmChanges.TryGetValue(i, out var bpms))
                {
                    bpms = new List<(double BeatPosition, int Order, double Bpm)>();
                }

                if (bpms.Count == 0 && !hasStops)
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
                // StopUnits > 0이면 정지 구간: 마디 안 길이는 0이고 StopUnits/192마디만큼 시간만 흐른다.
                var segments = new List<(double StartFrac, double EndFrac, double Bpm, double StopUnits)>(collapsed.Count + 1);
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

                    segments.Add((segStart, pos, segBpm, 0.0));
                    segStart = pos;
                    segBpm = nextBpm;
                }
                segments.Add((segStart, 1.0, segBpm, 0.0));
                currentBpm = trailingBpm ?? segBpm;
                if (hasStops)
                {
                    InsertStopSegments(segments, stops!);
                }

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
                    var (segStartFrac, segEndFrac, segmentBpm, stopUnits) = segments[s];
                    double segmentRatio = stopUnits > 0 ? stopUnits / 192.0 : ratio * (segEndFrac - segStartFrac);
                    subMeasures[s] = new BmsMeasure(i, segmentRatio, segmentBpm);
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
                            // 정지 자리의 노트는 멈추기 전에 친다: 정지 구간의 맨 앞에 둔다.
                            if (segments[s].StopUnits > 0 ? noteBeat <= segEndBeat + 1e-9 : noteBeat < segEndBeat - 1e-9)
                            {
                                targetSeg = s;
                                break;
                            }
                        }

                        double segStartBeat = segments[targetSeg].StartFrac * totalMeasureBeats;
                        double localBeat = Math.Max(0.0, noteBeat - segStartBeat);
                        (int localNum, int localDenom) = localBeat < 1e-9
                            ? (0, 1)
                            : ToPreciseFraction(localBeat);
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

        // 정지(채널 09)를 구간 목록에 끼워 넣는다. 같은 자리의 변속은 이미 구간에 반영돼 있으므로 정지 길이는 바뀐 BPM으로 잰다.
        internal static void InsertStopSegments(
            List<(double StartFrac, double EndFrac, double Bpm, double StopUnits)> segments,
            List<(double BeatPosition, int Order, double Units)> stops)
        {
            stops.Sort(static (a, b) =>
            {
                int cmp = a.BeatPosition.CompareTo(b.BeatPosition);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });

            for (int k = 0; k < stops.Count; k++)
            {
                double pos = stops[k].BeatPosition;
                if (k + 1 < stops.Count && stops[k + 1].BeatPosition - pos < 1e-9)
                {
                    continue; // 같은 자리에 겹쳐 적으면 뒤엣것
                }

                for (int s = segments.Count - 1; s >= 0; s--)
                {
                    var (start, end, bpm, stopUnits) = segments[s];
                    if (stopUnits > 0 || pos < start - 1e-9)
                    {
                        continue;
                    }

                    segments.RemoveAt(s);
                    if (pos > start + 1e-9)
                    {
                        segments.Insert(s++, (start, pos, bpm, 0.0));
                    }
                    segments.Insert(s++, (pos, pos, bpm, stops[k].Units));
                    if (end > pos + 1e-9)
                    {
                        segments.Insert(s, (pos, end, bpm, 0.0));
                    }
                    break;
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

        /// <summary>
        /// 마디 길이·마디 안 위치용 분수. 분모 192 이하로 맞으면 <see cref="ToFraction"/>과 같은 값이고, 안 맞으면(짧은 변박 마디를
        /// 변속으로 다시 나눈 구간 등) 연분수로 더 정확한 값을 찾는다. 구간마다 조금씩 반올림하면 그 오차가 곡 끝까지 쌓인다.
        /// 게임은 BeatInfo를 실수로 나눠 쓰므로(BeatValue·GetTiming) 분모가 커도 된다.
        /// </summary>
        internal static (int Numerator, int Denominator) ToPreciseFraction(double value)
        {
            (int num, int denom) = ToFraction(value);
            const double MaxRatio = 10000.0;
            if (!double.IsFinite(value) || value <= 0 || value >= MaxRatio
                || Math.Abs(value - (double)num / denom) < 1e-7)
            {
                return (num, denom);
            }

            const int MaxDenominator = 50000;
            long prevNum = 1, prevDenom = 0;
            long curNum = (long)Math.Floor(value), curDenom = 1;
            double rest = value - curNum;
            while (rest > 1e-12)
            {
                double inverted = 1.0 / rest;
                double whole = Math.Floor(inverted);
                if (whole * curDenom + prevDenom > MaxDenominator)
                {
                    break;
                }

                long step = (long)whole;
                (prevNum, curNum) = (curNum, step * curNum + prevNum);
                (prevDenom, curDenom) = (curDenom, step * curDenom + prevDenom);
                rest = inverted - whole;
            }

            // 5만분의 1보다 짧은 값 등 연분수가 더 낫지 않으면 원래 값을 쓴다(0은 돌려주지 않는다).
            return curNum > 0 && Math.Abs(value - (double)curNum / curDenom) < Math.Abs(value - (double)num / denom)
                ? ((int)curNum, (int)curDenom)
                : (num, denom);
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
            if (value <= minThreshold)
            {
                // 경계값(0.5/분모)도 여기서 끝낸다. 아래 반올림은 0.5를 0으로 만들어 후보가 하나도 없게 되고, 그러면 (1, 1)이 되어 버린다.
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
