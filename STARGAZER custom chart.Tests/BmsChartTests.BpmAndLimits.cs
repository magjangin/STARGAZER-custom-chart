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
