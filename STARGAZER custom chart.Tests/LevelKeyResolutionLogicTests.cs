using System.Collections.Generic;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class LevelKeyResolutionLogicTests
    {
        private static readonly IReadOnlyDictionary<string, string> StandardLevels =
            new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
            {
                ["cosmic"] = "5",
                ["stellar"] = "10",
                ["void"] = "15",
            };

        [Fact]
        public void ResolveLevelKey_PrefersValidEnumThenObjectNameThenFallbackThenOrder()
        {
            Assert.Equal("Stellar", LevelKeyResolutionLogic.ResolveLevelKey("Stellar", "Cosmic", 0, "Void", StandardLevels));
            Assert.Equal("Cosmic", LevelKeyResolutionLogic.ResolveLevelKey("847634592", "Cosmic", 2, "Void", StandardLevels));
            Assert.Equal("Void", LevelKeyResolutionLogic.ResolveLevelKey(null, "UnknownUnit", 0, "Void", StandardLevels));
            Assert.Equal("Stellar", LevelKeyResolutionLogic.ResolveLevelKey("", " ", 1, null, StandardLevels));
            Assert.Null(LevelKeyResolutionLogic.ResolveLevelKey("12345", "Unknown", 5, null, StandardLevels));
        }

        [Fact]
        public void ResolveLevelKey_DoesNotFallbackToOrderOnPartialLevelMap_WhenObjectNameIsKnown()
        {
            var partialLevels = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
            {
                ["void"] = "16",
            };

            string? key = LevelKeyResolutionLogic.ResolveLevelKey(null, "Cosmic", 0, null, partialLevels);
            Assert.Equal("Cosmic", key);
            Assert.False(partialLevels.ContainsKey(key!));
        }

        [Theory]
        [InlineData("Cosmic", "Cosmic")]
        [InlineData(" Stellar(Clone) ", "Stellar")]
        [InlineData("Void (Clone)", "Void")]
        [InlineData("Void (2)", "Void")]
        [InlineData("Cosmic(Clone) (1)", "Cosmic")]
        [InlineData("(1)", "(1)")]
        [InlineData("Level (x)", "Level (x)")]
        [InlineData("(Clone)", null)]
        [InlineData("  ", null)]
        [InlineData(null, null)]
        public void NormalizeUnityObjectName_StripsCloneAndDuplicateSuffixes(string? name, string? expected)
        {
            Assert.Equal(expected, LevelKeyResolutionLogic.NormalizeUnityObjectName(name));
        }

        [Fact]
        public void ResolveLevelKey_MatchesInstantiatedObjectNamesBeforeOrderFallback()
        {
            // 순서 폴백(0 → Cosmic)이 아니라 이름(Void)이 이겨야 한다.
            Assert.Equal("Void", LevelKeyResolutionLogic.ResolveLevelKey(null, "Void(Clone)", 0, null, StandardLevels));
            Assert.Equal("Stellar", LevelKeyResolutionLogic.ResolveLevelKey("847634592", "Stellar (1)", 2, null, StandardLevels));
        }
    }
}
