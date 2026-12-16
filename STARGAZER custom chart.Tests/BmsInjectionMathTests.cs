using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class BmsInjectionMathTests
    {
        [Theory]
        [InlineData(16, 0)]
        [InlineData(12, 1)]
        [InlineData(13, 2)]
        [InlineData(11, 3)]
        [InlineData(14, -1)]
        [InlineData(99, -1)]
        public void GetLaneIndex_MapsFourCoreChannelsOnly(int channel, int expected)
        {
            Assert.Equal(expected, BmsInjectionMath.GetLaneIndex(channel));
        }

        [Fact]
        public void ComputeMeasureLengthFraction_HandlesStandardAndCustomRatios()
        {
            Assert.Equal((4, 1), BmsInjectionMath.ComputeMeasureLengthFraction(1.0));
            Assert.Equal((4, 1), BmsInjectionMath.ComputeMeasureLengthFraction(double.NaN));
            Assert.Equal((4, 1), BmsInjectionMath.ComputeMeasureLengthFraction(-0.5));
            Assert.Equal((3, 1), BmsInjectionMath.ComputeMeasureLengthFraction(0.75));
            Assert.Equal((2, 1), BmsInjectionMath.ComputeMeasureLengthFraction(0.5));
            Assert.Equal((6, 1), BmsInjectionMath.ComputeMeasureLengthFraction(1.5));
        }

        [Fact]
        public void Gcd_HandlesNegativeAndZeroInputsSafely()
        {
            Assert.Equal(4, BmsInjectionMath.Gcd(-12, 8));
            Assert.Equal(5, BmsInjectionMath.Gcd(0, -5));
            Assert.Equal(1, BmsInjectionMath.Gcd(0, 0));
            Assert.Equal(8, BmsInjectionMath.Gcd(long.MinValue, 8));
            Assert.Equal(long.MaxValue, BmsInjectionMath.Gcd(long.MinValue, 0));
        }
    }
}
