using System;

namespace STARGAZER_custom_chart
{
    // BMS 차트 주입 시 레인 인덱스 및 마디 길이 분수 계산 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class BmsInjectionMath
    {
        internal static int GetLaneIndex(int channel) => channel switch
        {
            16 => 0,
            12 => 1,
            13 => 2,
            11 => 3,
            _ => -1,
        };

        internal static long Gcd(long a, long b)
        {
            a = Math.Abs(a);
            b = Math.Abs(b);
            while (b != 0)
            {
                (a, b) = (b, a % b);
            }

            return Math.Max(a, 1);
        }

        internal static (int Numerator, int Denominator) ComputeMeasureLengthFraction(
            double lengthRatio,
            int baseBeats = 4,
            int baseSplit = 1)
        {
            if (baseBeats <= 0) baseBeats = 4;
            if (baseSplit <= 0) baseSplit = 1;

            if (!double.IsFinite(lengthRatio) || lengthRatio <= 0 || Math.Abs(lengthRatio - 1.0) < 1e-6)
            {
                return (baseBeats, baseSplit);
            }

            (int ratioNum, int ratioDenom) = BmsChart.ToFraction(lengthRatio);
            long rawNum = (long)baseBeats * ratioNum;
            long rawDenom = (long)baseSplit * ratioDenom;
            long gcd = Gcd(rawNum, rawDenom);
            int num = (int)Math.Clamp(rawNum / gcd, 1, int.MaxValue);
            int denom = (int)Math.Clamp(rawDenom / gcd, 1, int.MaxValue);
            return (num, denom);
        }
    }
}
