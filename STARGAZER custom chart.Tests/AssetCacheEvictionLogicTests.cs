using System.Collections.Generic;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class AssetCacheEvictionLogicTests
    {
        [Theory]
        [InlineData(12, 0, 12)]
        [InlineData(12, 32, 12)]
        [InlineData(12, 12, 11)]
        [InlineData(12, 4, 3)]
        [InlineData(12, 1, 0)]
        public void ComputeEffectiveRecentKeepCount_CapsBelowMaxEntries(int configured, int maxEntries, int expected)
        {
            Assert.Equal(expected, AssetCacheEvictionLogic.ComputeEffectiveRecentKeepCount(configured, maxEntries));
        }

        [Fact]
        public void SelectOldestEvictableKey_SkipsPinnedKeysCaseInsensitivelyAndPicksLowestSeq()
        {
            var cache = new Dictionary<string, long>
            {
                [@"H:\hwa\songA\jacket.png"] = 1,
                [@"H:\hwa\songB\jacket.png"] = 2,
                [@"H:\hwa\songC\jacket.png"] = 3,
            };

            string? victim = AssetCacheEvictionLogic.SelectOldestEvictableKey(
                cache,
                static seq => seq,
                new[] { @"h:\hwa\songa\jacket.png" });

            Assert.Equal(@"H:\hwa\songB\jacket.png", victim);
        }

        [Fact]
        public void SelectOldestEvictableKey_ReturnsNullWhenAllPinned()
        {
            var cache = new Dictionary<string, long>
            {
                [@"H:\hwa\songA\jacket.png"] = 1,
            };

            Assert.Null(AssetCacheEvictionLogic.SelectOldestEvictableKey(
                cache,
                static seq => seq,
                new[] { @"H:\hwa\songA\jacket.png" }));
        }

        [Fact]
        public void SelectOldestEvictableKey_HandlesEmptyCacheAndEmptyPinnedKeys()
        {
            var empty = new Dictionary<string, long>();
            Assert.Null(AssetCacheEvictionLogic.SelectOldestEvictableKey(empty, static seq => seq, System.Array.Empty<string>()));

            var cache = new Dictionary<string, long>
            {
                [@"H:\hwa\b\jacket.png"] = 10,
                [@"H:\hwa\a\jacket.png"] = 2,
            };
            Assert.Equal(@"H:\hwa\a\jacket.png", AssetCacheEvictionLogic.SelectOldestEvictableKey(cache, static seq => seq, System.Array.Empty<string>()));
        }
    }
}
