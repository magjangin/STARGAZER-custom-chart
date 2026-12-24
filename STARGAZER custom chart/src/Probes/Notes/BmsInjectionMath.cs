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
            ulong ua = a < 0 ? unchecked((ulong)(-(a + 1)) + 1UL) : (ulong)a;
            ulong ub = b < 0 ? unchecked((ulong)(-(b + 1)) + 1UL) : (ulong)b;
            while (ub != 0UL)
            {
                (ua, ub) = (ub, ua % ub);
            }

            if (ua == 0UL)
            {
                return 1;
            }

            return ua > (ulong)long.MaxValue ? long.MaxValue : (long)ua;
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

            (int ratioNum, int ratioDenom) = BmsChart.ToPreciseFraction(lengthRatio);
            long rawNum = (long)baseBeats * ratioNum;
            long rawDenom = (long)baseSplit * ratioDenom;
            long gcd = Gcd(rawNum, rawDenom);
            int num = (int)Math.Clamp(rawNum / gcd, 1, int.MaxValue);
            int denom = (int)Math.Clamp(rawDenom / gcd, 1, int.MaxValue);
            return (num, denom);
        }
    }
}
