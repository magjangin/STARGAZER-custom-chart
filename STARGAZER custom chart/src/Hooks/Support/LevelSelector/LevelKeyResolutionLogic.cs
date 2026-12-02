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

            if (IsUsableLevelKey(objectName, knownLevels))
            {
                return objectName!.Trim();
            }

            if (IsUsableLevelKey(fallbackKey, knownLevels))
            {
                return fallbackKey!.Trim();
            }

            return orderIndex >= 0 && orderIndex < LevelOrderFallback.Length
                ? LevelOrderFallback[orderIndex]
                : null;
        }
    }
}
