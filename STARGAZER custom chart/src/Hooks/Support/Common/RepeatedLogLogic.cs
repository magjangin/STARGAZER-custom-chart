namespace STARGAZER_custom_chart
{
    // 같은 실패가 호출마다 되풀이될 때 몇 번째 발생을 로그로 남길지 정하는 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class RepeatedLogLogic
    {
        // 1, 10, 100, 1000 … 번째만 true. 첫 발생은 원인 파악용으로 항상 남기고, 그 뒤로는 자릿수가 바뀔 때만 남겨
        // "아직 반복 중"이라는 사실과 대략의 횟수는 보이되 호출마다 로그 파일을 쓰지는 않게 한다.
        internal static bool ShouldLogOccurrence(long occurrence)
        {
            if (occurrence <= 0)
            {
                return false;
            }

            while (occurrence % 10 == 0)
            {
                occurrence /= 10;
            }

            return occurrence == 1;
        }
    }
}
