using System;
using System.Collections.Generic;

namespace STARGAZER_custom_chart
{
    // 곡 선택·난이도 선택·결과 화면에서 난이도 키(Cosmic/Stellar/Void)를 해석하는 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class LevelKeyResolutionLogic
    {
        internal static readonly string[] LevelOrderFallback = { "Cosmic", "Stellar", "Void" };

        internal static bool IsKnownLevelKey(string? key) =>
            !string.IsNullOrEmpty(key)
            && (string.Equals(key, "Cosmic", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "Stellar", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "Void", StringComparison.OrdinalIgnoreCase));

        internal static bool IsUsableLevelKey(string? key, IReadOnlyDictionary<string, string>? knownLevels)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            string trimmed = key.Trim();
            return IsKnownLevelKey(trimmed) || (knownLevels is not null && knownLevels.ContainsKey(trimmed));
        }

        internal static string? ResolveLevelKey(
            string? enumText,
            string? objectName,
            int orderIndex,
            string? fallbackKey,
            IReadOnlyDictionary<string, string>? knownLevels)
        {
            if (IsUsableLevelKey(enumText, knownLevels))
            {
                return enumText!.Trim();
            }

            string? normalizedObjectName = NormalizeUnityObjectName(objectName);
            if (IsUsableLevelKey(normalizedObjectName, knownLevels))
            {
                return normalizedObjectName;
            }

            if (IsUsableLevelKey(fallbackKey, knownLevels))
            {
                return fallbackKey!.Trim();
            }

            return orderIndex >= 0 && orderIndex < LevelOrderFallback.Length
                ? LevelOrderFallback[orderIndex]
                : null;
        }

        // 지금(1.0.7)은 LevelItem/LevelUnit 오브젝트 이름이 "Cosmic"처럼 정확히 들어 있지만, 업데이트로 프리팹을
        // 런타임 Instantiate하게 되면 Unity가 "Cosmic(Clone)"을, 에디터에서 복제한 오브젝트는 "Cosmic (1)"을 붙인다.
        // 그때 이름 매칭이 통째로 빠져 순서 폴백(목록 순서가 바뀌면 엉뚱한 난이도 값)에 기대지 않도록 두 접미사를 벗긴다.
        internal static string? NormalizeUnityObjectName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string trimmed = name.Trim();
            while (true)
            {
                if (trimmed.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase))
                {
                    trimmed = trimmed.Substring(0, trimmed.Length - "(Clone)".Length).TrimEnd();
                    continue;
                }

                // " (숫자)" 복제 접미사. 이름 전체가 "(1)"이면 벗기지 않는다.
                int open = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
                if (open > 0 && trimmed.Length - open > 3 && trimmed[trimmed.Length - 1] == ')'
                    && IsAllAsciiDigits(trimmed, open + 2, trimmed.Length - 1))
                {
                    trimmed = trimmed.Substring(0, open).TrimEnd();
                    continue;
                }

                break;
            }

            return trimmed.Length == 0 ? null : trimmed;
        }

        private static bool IsAllAsciiDigits(string text, int start, int endExclusive)
        {
            for (int i = start; i < endExclusive; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return endExclusive > start;
        }
    }
}
