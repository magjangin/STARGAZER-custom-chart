using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class BmsControlFlowTests
    {
        [Fact]
        public void Apply_WithoutControlFlow_ReturnsOriginalReference()
        {
            const string input = "#BPM 120\n#00011:0101";
            string output = BmsControlFlow.Apply(input, out BmsControlFlow.Report report);

            Assert.Same(input, output);
            Assert.False(report.HasControlFlow);
            Assert.Null(report.Describe());

            string[] lines = { "#BPM 120", "#00011:0101" };
            string[] lineOutput = BmsControlFlow.Apply(lines, out BmsControlFlow.Report lineReport);
            Assert.Same(lines, lineOutput);
            Assert.False(lineReport.HasControlFlow);
        }

        [Fact]
        public void Apply_Random_PicksDefaultBranchOne_AndPreservesLineIndexes()
        {
            string[] lines =
            {
                "#BPM 120",
                "#RANDOM 2",
                "#IF 1",
                "#00011:0100",
                "#ELSE",
                "#00011:0200",
                "#ENDIF",
                "#ENDRANDOM",
            };

            string[] result = BmsControlFlow.Apply(lines, out BmsControlFlow.Report report);

            Assert.Equal(lines.Length, result.Length);
            Assert.Equal("#BPM 120", result[0]);
            Assert.Equal("#00011:0100", result[3]);
            Assert.Equal(string.Empty, result[5]);
            Assert.Equal(1, report.RandomBlocks);
            Assert.Equal(1, report.UnpinnedBlocks);
            Assert.Equal(1, report.SkippedLines);
            Assert.Equal(0, report.Mismatches);
            Assert.NotNull(report.Describe());
        }

        [Fact]
        public void Apply_SetRandom_PicksSpecifiedBranch_WithoutUnpinnedCount()
        {
            string[] lines =
            {
                "#SETRANDOM 2",
                "#IF 1",
                "#00011:01",
                "#ELSEIF 2",
                "#00011:02",
                "#ELSE",
                "#00011:03",
                "#ENDIF",
                "#ENDRANDOM",
            };

            string[] result = BmsControlFlow.Apply(lines, out BmsControlFlow.Report report);

            Assert.Equal(string.Empty, result[2]);
            Assert.Equal("#00011:02", result[4]);
            Assert.Equal(string.Empty, result[6]);
            Assert.Equal(1, report.RandomBlocks);
            Assert.Equal(0, report.UnpinnedBlocks);
            Assert.Equal(2, report.SkippedLines);
            Assert.Equal(0, report.Mismatches);
        }

        [Fact]
        public void Apply_SetSwitch_RespectsCaseSkipAndDefault()
        {
            string[] caseMatch =
            {
                "#SETSWITCH 2",
                "#CASE 1",
                "#00011:01",
                "#SKIP",
                "#CASE 2",
                "#00011:02",
                "#00012:02",
                "#SKIP",
                "#DEF",
                "#00011:03",
                "#ENDSW",
            };

            string[] matched = BmsControlFlow.Apply(caseMatch, out BmsControlFlow.Report matchReport);
            Assert.Equal(string.Empty, matched[2]);
            Assert.Equal("#00011:02", matched[5]);
            Assert.Equal("#00012:02", matched[6]);
            Assert.Equal(string.Empty, matched[9]);
            Assert.Equal(1, matchReport.SwitchBlocks);
            Assert.Equal(0, matchReport.UnpinnedBlocks);
            Assert.Equal(2, matchReport.SkippedLines);
            Assert.Equal(0, matchReport.Mismatches);

            string[] defMatch =
            {
                "#SETSWITCH 9",
                "#CASE 1",
                "#00011:01",
                "#SKIP",
                "#DEF",
                "#00011:09",
                "#ENDSW",
            };

            string[] fallback = BmsControlFlow.Apply(defMatch, out BmsControlFlow.Report defReport);
            Assert.Equal(string.Empty, fallback[2]);
            Assert.Equal("#00011:09", fallback[5]);
            Assert.Equal(1, defReport.SkippedLines);
            Assert.Equal(0, defReport.Mismatches);
        }

        [Fact]
        public void Apply_UnclosedIfAndExtraEndIf_RecordsMismatches()
        {
            string[] unclosed =
            {
                "#SETRANDOM 1",
                "#IF 1",
                "#00011:01",
            };

            BmsControlFlow.Apply(unclosed, out BmsControlFlow.Report unclosedReport);
            Assert.Equal(1, unclosedReport.UnclosedBlocks);
            Assert.Equal(1, unclosedReport.Mismatches);
            Assert.Contains("짝이 1곳 맞지 않습니다", unclosedReport.Describe());

            string[] extraEnd =
            {
                "#BPM 120",
                "#ENDIF",
            };

            BmsControlFlow.Apply(extraEnd, out BmsControlFlow.Report extraReport);
            Assert.Equal(0, extraReport.UnclosedBlocks);
            Assert.Equal(1, extraReport.Mismatches);
        }
    }
}
