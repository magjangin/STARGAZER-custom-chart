using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed partial class BmsChartTests
    {
        [Fact]
        public void TryParse_BeatSortedBpm_ExtendedCh08_AndNoTrailingEmptyMeasures()
        {
            // 마디 1에 박자 슬롯 0.5(#00103:0096 = 150)가 슬롯 0.0(#00108:001000 = 200)보다 파일상 먼저 적혀 있어도
            // 박자 순으로 정렬해 슬롯 0.5의 150 BPM이 최종 적용되어야 한다.
            // 또한 마지막 노트(마디 1) 뒤의 고아 ch 02/03/08 줄(#09902/#09903/#09908)이 빈 마디를 부풀리면 안 된다.
            string path = WriteBms("bpm_sort_extended_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM001 200",
                "#WAV001 tap.wav",
                "#00016:001",
                "#00103:0096",
                "#00108:001000",
                "#00116:001",
                "#09902:0.5",
                "#09903:78",
                "#09908:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            // 마디 1은 슬롯 0.0(200 BPM)과 슬롯 0.5(150 BPM) 두 구간으로 유연하게 분할된다.
            Assert.Equal(3, chart!.Measures.Count);
            Assert.Equal(120.0, chart.Measures[0].Bpm);
            Assert.Equal(200.0, chart.Measures[1].Bpm);
            Assert.Equal(0.5, chart.Measures[1].LengthRatio, 6);
            Assert.Equal(150.0, chart.Measures[2].Bpm);
            Assert.Equal(0.5, chart.Measures[2].LengthRatio, 6);
        }

        [Fact]
        public void TryParse_RejectsNonFiniteBpmAndRatio_AndClampsTinyFraction()
        {
            string path = WriteBms("nonfinite_and_tiny.bms", string.Join("\n",
                "#BPM Infinity",
                "#BPM01 NaN",
                "#WAV01 tap.wav",
                "#00002:Infinity",
                "#00102:0.001",
                "#00116:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(120.0, chart!.Bpm);
            Assert.Equal(1.0, chart.Measures[0].LengthRatio);
            Assert.Equal(0.001, chart.Measures[1].LengthRatio, 6);

            (int tinyNum, int tinyDenom) = BmsChart.ToFraction(0.001);
            Assert.Equal((1, 192), (tinyNum, tinyDenom));
            Assert.Equal((1, 1), BmsChart.ToFraction(double.PositiveInfinity));
            Assert.Equal((1, 1), BmsChart.ToFraction(-1.0));
        }

        // 게임이 Area를 이어 붙여 재는 방식 그대로 노트 시각(ms)을 구한다.
        private static double[] NoteTimes(BmsChart chart)
        {
            var times = new List<double>();
            double start = 0;
            foreach (BmsMeasure measure in chart.Measures)
            {
                foreach (BmsNoteEvent note in measure.Notes)
                {
                    times.Add(Math.Round(start + (double)note.BeatNumerator / note.BeatDenominator * 60000.0 / measure.Bpm, 3));
                }

                (int num, int denom) = BmsInjectionMath.ComputeMeasureLengthFraction(measure.LengthRatio);
                start += (double)num / denom * 60000.0 / measure.Bpm;
            }

            times.Sort();
            return times.ToArray();
        }

        [Fact]
        public void TryParse_Stops_DelayLaterNotesOnly()
        {
            string path = WriteBms("stops.bms", string.Join("\n",
                "#BPM 120", "#WAV01 tap.wav", "#STOP01 48", "#STOP02 192", "#BPM01 240",
                "#00009:00010000",   // 1박에서 48/192마디 = 500ms
                "#00016:01010001",
                "#00108:01",
                "#00109:01",         // 같은 자리 변속(240) 뒤의 BPM으로 잰다 = 250ms
                "#00116:0101",
                "#00209:01",
                "#00209:02",         // 겹쳐 적으면 뒤엣것: 192 = 1000ms
                "#00209:0009",       // 정의 없음 → 경고
                "#00216:0001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(new[] { 0.0, 500.0, 2000.0, 2500.0, 3250.0, 5250.0 }, NoteTimes(chart!));
            Assert.Contains(chart!.Warnings, w => w.Contains("채널 09") && w.Contains("1개"));
        }

        [Theory]
        [InlineData("#STOP01 192", "#00009:010000")]
        [InlineData("#STOP001 192", "#00009:001000")]
        public void TryParse_Stops_InThreeCharCharts(string definition, string stopLine)
        {
            string path = WriteBms("stops_3char.bms", string.Join("\n", "#BPM 120", "#WAV001 tap.wav", definition, stopLine, "#00016:001001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(new[] { 0.0, 3000.0 }, NoteTimes(chart!));
        }

        [Fact]
        public void TryParse_TinyBpmSegment_KeepsLaterNotesInTime()
        {
            // 반 마디짜리 마디의 1/192 자리 변속 = 1/384마디 구간. 예전에는 반올림이 0이 되어 한 마디(2초)로 늘어났다.
            string slots = string.Concat(Enumerable.Repeat("00", 190));
            string path = WriteBms("tiny_segment.bms", string.Join("\n",
                "#BPM 120", "#WAV01 tap.wav", "#BPM01 60", "#00002:0.5", "#00008:0001" + slots, "#00116:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            double expected = 2000.0 / 384 + 4000.0 * (0.5 - 1.0 / 384);
            Assert.Equal(Math.Round(expected, 3), NoteTimes(chart!)[0], 2);
        }

        [Theory]
        [InlineData(0.75, 3, 4)]
        [InlineData(1.0 / 384, 1, 384)]
        [InlineData(0.001, 1, 1000)]
        [InlineData(0.6666667, 2, 3)]
        [InlineData(3.0, 3, 1)]
        public void ToPreciseFraction_FindsExactValue(double value, int num, int denom)
            => Assert.Equal((num, denom), BmsChart.ToPreciseFraction(value));

        [Fact]
        public void TryParse_IgnoresWavCmdPrefixAndNonPlayableChannels()
        {
            string path = WriteBms("wavcmd_and_bga.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 tap.wav",
                "#WAVCMD 00 01 60",
                "#00016:0100",
                "#09904:01",
                "#09931:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            // #WAVCMD가 3자리 확장 포맷으로 오판되지 않아 2자리 노트가 정상 파싱되고,
            // 마디 99의 BGA(04)/비가시(31) 채널이 꼬리 빈 마디를 부풀리지 않아야 한다.
            Assert.Single(chart!.Measures);
            Assert.Single(chart.Measures[0].Notes);
        }

        [Fact]
        public void TryParse_SpaceAfterColon_KeepsNotesAndBpmChanges()
        {
            // "#00111: 0101"처럼 콜론 뒤에 빈칸이 있으면 길이가 홀수가 되어 그 줄의 노트가 전부 빠졌다.
            string body = "#BPM 120\n#WAV01 tap.wav\n#BPM01 180\n#00003:{0}00F0\n#00108:{0}0100\n#00111:{0}01000100\n#00212:{0}0001";
            BmsChart? plain = BmsChart.TryParse(WriteBms("colon_plain.bms", string.Format(body, "")));
            BmsChart? spaced = BmsChart.TryParse(WriteBms("colon_space.bms", string.Format(body, " ")));

            Assert.NotNull(plain);
            Assert.NotNull(spaced);
            Assert.Equal(3, plain!.Measures.Sum(m => m.Notes.Count));
            Assert.Empty(spaced!.Warnings);
            Assert.Equal(
                plain.Measures.Select(m => (m.Bpm, m.LengthRatio, string.Join(",", m.Notes.Select(n => (n.BeatNumerator, n.BeatDenominator))))),
                spaced.Measures.Select(m => (m.Bpm, m.LengthRatio, string.Join(",", m.Notes.Select(n => (n.BeatNumerator, n.BeatDenominator))))));
        }

        [Fact]
        public void TryParse_BgaOnlyChart_ReturnsNoMeasures()
        {
            string path = WriteBms("bga_only.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 bg.bmp",
                "#00004:01",
                "#00031:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Empty(chart!.Measures);
        }

        [Fact]
        public void TryParse_ExtendedChartWith2DigitChannel08_ParsesSixCharLineAsTwoDigitSlots()
        {
            string path = WriteBms("ext_2digit_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM01 180",
                "#BPM02 210",
                "#WAV001 tap.wav",
                "#00008:010002",
                "#00016:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            // #00008:010002 -> 0/3 구간 180 BPM(길이 2/3), 2/3 구간 210 BPM(길이 1/3)으로 분할
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(180.0, chart.Measures[0].Bpm);
            Assert.Equal(2.0 / 3.0, chart.Measures[0].LengthRatio, 6);
            Assert.Equal(210.0, chart.Measures[1].Bpm);
            Assert.Equal(1.0 / 3.0, chart.Measures[1].LengthRatio, 6);
        }

        [Fact]
        public void TryParse_MidMeasureMultiBpmSplit_AssignsEveryNoteToExactlyOneSubMeasure()
        {
            string path = WriteBms("mid_multi_bpm_notes.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 tap.wav",
                "#00003:780096C8",
                "#00016:01010101"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            // 0/4~2/4: 120 BPM (노트 2개: 0, 1박), 2/4~3/4: 150 BPM (노트 1개: 0박), 3/4~4/4: 200 BPM (노트 1개: 0박)
            Assert.Equal(3, chart!.Measures.Count);
            Assert.Equal(4, chart.Measures.Sum(m => m.Notes.Count));
            Assert.Equal(2, chart.Measures[0].Notes.Count);
            Assert.Single(chart.Measures[1].Notes);
            Assert.Equal((0, 1), (chart.Measures[1].Notes[0].BeatNumerator, chart.Measures[1].Notes[0].BeatDenominator));
            Assert.Single(chart.Measures[2].Notes);
            Assert.Equal((0, 1), (chart.Measures[2].Notes[0].BeatNumerator, chart.Measures[2].Notes[0].BeatDenominator));
        }

        [Fact]
        public void TryGetOrParse_InvalidPath_ReturnsNullWithoutThrowing()
        {
            Assert.Null(BmsChart.TryGetOrParse(string.Empty));
            Assert.Null(BmsChart.TryGetOrParse("bad\0path.bms"));
        }

        [Fact]
        public void TryParse_WavExtensionDirectivesAndBpmMax_DoNotFlipExtendedMode()
        {
            string path = WriteBms("wavvol_bpmmax.bms", string.Join("\n",
                "#BPM 140",
                "#BPM01 180",
                "#BPMMAX 220",
                "#WAV01 tap.wav",
                "#WAVVOL 01 80",
                "#WAVPAN 01 0",
                "#WAVCMD 00 01 60",
                "#WAVBAR",
                "#00008:0100",
                "#00016:0100"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Single(chart.Measures[0].Notes);
            Assert.Equal("01", chart.Measures[0].Notes[0].SoundId);
            Assert.Equal(180.0, chart.Measures[0].Bpm);
        }

        [Fact]
        public void TryParse_MultipleLnObj_AndUnpairedLnChannelAndRandom_WorkWithWarnings()
        {
            string path = WriteBms("multi_lnobj_unpaired.bms", string.Join("\n",
                "#BPM 150",
                "#RANDOM 2",
                "#IF 1",
                "#WAV01 a.wav",
                "#WAV02 b.wav",
                "#WAV03 c.wav",
                "#LNOBJ 02",
                "#LNOBJ 03",
                "#00011:01020103",
                "#00052:01",
                "#ENDIF"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var ch11 = chart!.Measures[0].Notes.Where(n => n.Channel == 11).ToList();
            Assert.Equal(4, ch11.Count);
            Assert.Equal(BmsNoteKind.HoldStart, ch11[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, ch11[1].Kind);
            Assert.Equal(BmsNoteKind.HoldStart, ch11[2].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, ch11[3].Kind);

            // 홀수 개 LN 채널 노트는 마지막 홀드 시작이 일반 노트로 내려가고 경고가 남는다.
            var ch12 = chart.Measures[0].Notes.Where(n => n.Channel == 12).ToList();
            Assert.Single(ch12);
            Assert.Equal(BmsNoteKind.Normal, ch12[0].Kind);
            Assert.Contains(chart.Warnings, w => w.Contains("홀수"));
            Assert.Contains(chart.Warnings, w => w.Contains("#RANDOM"));
        }

        [Fact]
        public void TryParse_SimultaneousBeatLnObj_PreservesInsertionOrder()
        {
            string path = WriteBms("simultaneous_lnobj.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 normal.wav",
                "#WAV02 end.wav",
                "#LNOBJ 02",
                "#00016:0100",
                "#00016:0200"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var notes = chart!.Measures[0].Notes;
            Assert.Equal(2, notes.Count);
            Assert.Equal(BmsNoteKind.HoldStart, notes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, notes[1].Kind);
        }

        [Fact]
        public void TryParse_ExcludesUnmappedChannels17And27_FromMeasures()
        {
            string path = WriteBms("unmapped_17_27.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 a.wav",
                "#00016:01",
                "#01017:01",
                "#01027:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
        }

        [Fact]
        public void TryGetOrParse_InvalidatesStaleCacheWhenReplacedWithOversizedFile()
        {
            string path = WriteBms("shrink_oversize.bms", "#BPM 140\n#WAV01 a.wav\n#00016:01");
            BmsChart? first = BmsChart.TryGetOrParse(path);
            Assert.NotNull(first);

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            Assert.Null(BmsChart.TryGetOrParse(path));
        }

        [Fact]
        public void TryParse_ExtendedChartWithBpmMaxAnd2DigitChannel08_PreservesTwoDigitWidth()
        {
            string path = WriteBms("ext_bpmmax_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM01 180",
                "#BPM02 210",
                "#BPMMAX 220",
                "#BPMMIN 100",
                "#WAV001 tap.wav",
                "#00008:010002",
                "#00016:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(180.0, chart.Measures[0].Bpm);
            Assert.Equal(210.0, chart.Measures[1].Bpm);
        }

        [Fact]
        public void TryParse_WavHoldPairWithMatchingLnObj_PreservesValidHoldEnd()
        {
            string path = WriteBms("wav_hold_with_lnobj.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 hold 시작.wav",
                "#WAV02 hold 끝.wav",
                "#LNOBJ 02",
                "#00016:01020000",
                "#00116:02000000"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(2, chart.Measures[0].Notes.Count);
            Assert.Equal(BmsNoteKind.HoldStart, chart.Measures[0].Notes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.Measures[0].Notes[1].Kind);
            // 마디 1의 단독 #WAV02 고아만 Normal로 정리되고, 마디 0의 유효 HoldStart-HoldEnd 쌍은 유지돼야 한다.
            Assert.Single(chart.Measures[1].Notes);
            Assert.Equal(BmsNoteKind.Normal, chart.Measures[1].Notes[0].Kind);
        }

        [Fact]
        public void TryParse_WidthMismatchedDataLine_IsWarnedNotSilentlyDropped()
        {
            string path = WriteBms("width_mismatch.bms", string.Join("\n",
                "#BPM 120",
                "#WAV001 a.wav",
                "#00016:001000",
                "#00112:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures[0].Notes);
            Assert.Contains(chart.Warnings, w => w.Contains("배수가 아닌 줄 1개"));
        }

        [Fact]
        public void TryParse_SingleMidMeasureBpmChange_SplitsMeasureAndShiftsNotes()
        {
            string path = WriteBms("mid_bpm.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#00003:0096",
                "#00016:01000100")); // beat 0 (앞 구간) + beat 2 (뒤 구간 시작)

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Empty(chart!.Warnings);
            Assert.Equal(2, chart.Measures.Count);
            Assert.Equal(120d, chart.Measures[0].Bpm);
            Assert.Equal(0.5d, chart.Measures[0].LengthRatio, 6);
            Assert.Single(chart.Measures[0].Notes);
            Assert.Equal(0, chart.Measures[0].Notes[0].BeatNumerator);

            Assert.Equal(150d, chart.Measures[1].Bpm);
            Assert.Equal(0.5d, chart.Measures[1].LengthRatio, 6);
            Assert.Single(chart.Measures[1].Notes);
            Assert.Equal(0, chart.Measures[1].Notes[0].BeatNumerator);
        }

        [Fact]
        public void TryParse_RedundantSameBpmChange_KeepsSingleMeasure()
        {
            string path = WriteBms("same_bpm.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#00003:0078", // 0x78 = 120 (변속 없음)
                "#00016:01000100"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(120d, chart.Measures[0].Bpm);
            Assert.Equal(1.0d, chart.Measures[0].LengthRatio, 6);
            Assert.Equal(2, chart.Measures[0].Notes.Count);
        }

        [Fact]
        public void TryParse_BranchedChart_ReadsOnlyOneBranch()
        {
            // 예전에는 경고만 남기고 모든 갈래의 노트를 겹쳐 넣었다(v1.8.6).
            string path = WriteBms("branches.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#RANDOM 2",
                "#IF 1",
                "#00016:01",
                "#ENDIF",
                "#IF 2",
                "#00011:01",
                "#ENDIF",
                "#ENDRANDOM",
                "#SWITCH 2",
                "#CASE 2",
                "#00011:01",
                "#SKIP",
                "#CASE 1",
                "#00012:01",
                "#SKIP",
                "#DEF",
                "#00011:01",
                "#ENDSW"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(new[] { 12, 16 }, chart!.Measures[0].Notes.Select(n => (int)n.Channel).OrderBy(c => c).ToArray());
        }

        [Theory]
        [InlineData("#SETRANDOM 1")]
        [InlineData("#SWITCH 2")]
        [InlineData("#ELSEIF 2")]
        [InlineData("#ENDRANDOM")]
        public void TryParse_ExtendedFlowControlDirectives_AreWarned(string directive)
        {
            string path = WriteBms("flow.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                directive,
                "#00016:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Contains(chart!.Warnings, w => w.Contains("#RANDOM/#IF"));
        }

        [Fact]
        public void TryParse_ExtremeMeasureLengthRatio_IsIgnoredWithWarning()
        {
            string path = WriteBms("extreme_measure_ratio.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#00002:1e308",
                "#00003:00F0",
                "#00016:0101"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(0.5d, chart.Measures[0].LengthRatio, 6);
            Assert.Equal(0.5d, chart.Measures[1].LengthRatio, 6);
            Assert.Single(chart.Measures[0].Notes);
            Assert.Single(chart.Measures[1].Notes);
            Assert.Contains(chart.Warnings, w => w.Contains("길이 배율"));
        }

        [Fact]
        public void TryParse_ExtremeAndInvalidStopDefinitions_AreIgnoredWithWarning()
        {
            string path = WriteBms("extreme_stop.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#STOP01 1e308",
                "#STOP02 192001",
                "#STOP03 -48",
                "#STOP04 NaN",
                "#STOP05 Infinity",
                "#STOP06 48",
                "#00009:010203040506",
                "#00016:01",
                "#00116:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Contains(chart!.Warnings, w => w.Contains("#STOP01") && w.Contains("상한"));
            Assert.Contains(chart.Warnings, w => w.Contains("#STOP02") && w.Contains("상한"));
            Assert.Contains(chart.Warnings, w => w.Contains("채널 09") && w.Contains("5개"));
            Assert.Equal(2, chart.Measures.Sum(m => m.Notes.Count));
            // 06 정지(48/192 = 0.25마디 = 500ms)만 정상 적용되고 앞의 극대/음수/비유한 정지는 무시된다.
            double[] times = NoteTimes(chart);
            Assert.Equal(new[] { 0.0, 2500.0 }, times);
        }

        [Fact]
        public void TryParse_SubnormalOverflowBpm_IsIgnored()
        {
            string path = WriteBms("subnormal_bpm.bms", string.Join("\n",
                "#BPM 1e-308",
                "#BPM01 1e-308",
                "#WAV01 a.wav",
                "#00008:01",
                "#00016:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(120.0, chart!.Bpm);
            Assert.Equal(120.0, chart.Measures[0].Bpm);
        }

        [Fact]
        public void InsertStopSegments_NearEndOfSegment_DoesNotEmitZeroLengthTail()
        {
            var segments = new List<(double StartFrac, double EndFrac, double Bpm, double StopUnits)>
            {
                (0.0, 1.0, 120.0, 0.0),
            };
            var stops = new List<(double BeatPosition, int Order, double Units)>
            {
                (1.0 - 1e-10, 0, 48.0),
            };

            BmsChart.InsertStopSegments(segments, stops);

            Assert.Equal(2, segments.Count);
            Assert.Equal(0.0, segments[0].StartFrac);
            Assert.Equal(0.0, segments[0].StopUnits);
            Assert.Equal(48.0, segments[1].StopUnits);
        }

        [Fact]
        public void TryParse_ExtremeHugeBpm_IsIgnored()
        {
            string path = WriteBms("huge_bpm.bms", string.Join("\n",
                "#BPM 1e308",
                "#BPM01 1e308",
                "#WAV01 a.wav",
                "#00008:01",
                "#00016:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(120.0, chart!.Bpm);
            Assert.Equal(120.0, chart.Measures[0].Bpm);
        }
    }
}
