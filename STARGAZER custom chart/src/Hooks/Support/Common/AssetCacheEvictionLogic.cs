using System;
using System.Collections.Generic;

namespace STARGAZER_custom_chart
{
    // 자켓·BGM LRU 캐시 방출 대상 선정용 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class AssetCacheEvictionLogic
    {
        internal static int ComputeEffectiveRecentKeepCount(int configuredKeepCount, int maxEntries)
        {
            if (configuredKeepCount <= 0)
            {
                return 0;
            }

            if (maxEntries <= 0)
            {
                return configuredKeepCount;
            }

            return Math.Min(configuredKeepCount, Math.Max(0, maxEntries - 1));
        }

        internal static string? SelectOldestEvictableKey<TEntry>(
            IReadOnlyDictionary<string, TEntry> cache,
            Func<TEntry, long> getAccessSeq,
            IReadOnlyCollection<string> pinnedKeys)
        {
            if (cache is null || cache.Count == 0)
            {
                return null;
            }

            bool hasPinned = pinnedKeys is not null && pinnedKeys.Count > 0;
            string? oldestKey = null;
            long oldestSeq = long.MaxValue;

            foreach (KeyValuePair<string, TEntry> kvp in cache)
            {
                if (hasPinned && IsPinned(kvp.Key, pinnedKeys!))
                {
                    continue;
                }

                long seq = getAccessSeq(kvp.Value);
                if (seq < oldestSeq)
                {
                    oldestSeq = seq;
                    oldestKey = kvp.Key;
                }
            }

            return oldestKey;
        }

        private static bool IsPinned(string key, IReadOnlyCollection<string> pinnedKeys)
        {
            foreach (string pinned in pinnedKeys)
            {
                if (string.Equals(key, pinned, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
