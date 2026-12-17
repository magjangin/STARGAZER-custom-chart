using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class RepeatedLogLogicTests
    {
        [Theory]
        [InlineData(1L, true)]
        [InlineData(2L, false)]
        [InlineData(9L, false)]
        [InlineData(10L, true)]
        [InlineData(11L, false)]
        [InlineData(20L, false)]
        [InlineData(100L, true)]
        [InlineData(1000L, true)]
        [InlineData(1001L, false)]
        [InlineData(1000000000000L, true)]
        [InlineData(0L, false)]
        [InlineData(-10L, false)]
        public void ShouldLogOccurrence_OnlyFirstAndPowersOfTen(long occurrence, bool expected)
        {
            Assert.Equal(expected, RepeatedLogLogic.ShouldLogOccurrence(occurrence));
        }

        [Fact]
        public void ShouldLogOccurrence_LogsFourTimesInFirstThousandCalls()
        {
            int logged = 0;
            for (long i = 1; i <= 1000; i++)
            {
                if (RepeatedLogLogic.ShouldLogOccurrence(i))
                {
                    logged++;
                }
            }

            Assert.Equal(4, logged);
        }
    }
}
