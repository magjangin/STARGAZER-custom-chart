using STARGAZER_custom_chart;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public class BgaSyncLogicTests
    {
        [Theory]
        [InlineData(120f, 30.0)]   // 영상이 훨씬 짧음
        [InlineData(120f, 300.0)]  // 영상이 훨씬 김
        [InlineData(12f, 120.0)]   // 20초보다 짧은 커스텀 곡
        public void CurrentCustomClipWinsRegardlessOfLength(float clipLength, double videoLength)
        {
            Assert.Equal(-1.0, BgaSyncLogic.ScoreMusicCandidate(true, clipLength, videoLength));
        }

        [Theory]
        [InlineData(120f, 125.0, 5.0)]
        [InlineData(120f, 130.0, 10.0)]
        [InlineData(120f, 0.0, 0.0)]   // 영상 길이를 모를 때
        public void UnknownClipFallsBackToLengthMatch(float clipLength, double videoLength, double expected)
        {
            Assert.Equal(expected, BgaSyncLogic.ScoreMusicCandidate(false, clipLength, videoLength));
        }

        [Theory]
        [InlineData(120f, 130.5)]
        [InlineData(19.9f, 19.9)]
        [InlineData(float.NaN, 120.0)]
        public void UnrelatedClipIsRejected(float clipLength, double videoLength)
        {
            Assert.Null(BgaSyncLogic.ScoreMusicCandidate(false, clipLength, videoLength));
        }

        [Theory]
        [InlineData(10.0, 30.0, false)]
        [InlineData(29.95, 30.0, true)]
        [InlineData(60.0, 30.0, true)]
        [InlineData(60.0, 0.0, false)] // 길이를 모르면 기존처럼 재생을 잇는다
        public void ResumeDoesNotRestartFinishedVideo(double musicTime, double videoLength, bool expected)
        {
            Assert.Equal(expected, BgaSyncLogic.IsPastVideoEnd(musicTime, videoLength));
        }
    }
}
