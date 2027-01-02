using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class AlbumDiscoveryLogicTests
    {
        [Theory]
        [InlineData("chart.bms", 0)]
        [InlineData("CHART.BMS", 0)]
        [InlineData("chart.bme", 1)]
        [InlineData("chart.bml", 2)]
        [InlineData("chart.pms", -1)]
        [InlineData("chart.txt", -1)]
        [InlineData("chart", -1)]
        public void ChartExtensionRank_OrdersBmsThenBmeThenBmlAndRejectsOthers(string file, int expected)
        {
            Assert.Equal(expected, AlbumDiscoveryLogic.ChartExtensionRank(file));
        }

        [Fact]
        public void IsBetterLevelChart_PrefersExactStemThenExtensionRank()
        {
            Assert.True(AlbumDiscoveryLogic.IsBetterLevelChart("cosmic.bml", "song_cosmic.bms", "cosmic"));
            Assert.False(AlbumDiscoveryLogic.IsBetterLevelChart("song_cosmic.bms", "cosmic.bml", "cosmic"));
            Assert.True(AlbumDiscoveryLogic.IsBetterLevelChart("cosmic.bms", "COSMIC.bme", "cosmic"));
            Assert.True(AlbumDiscoveryLogic.IsBetterLevelChart("a_stellar.bms", "b_stellar.bme", "stellar"));
            Assert.False(AlbumDiscoveryLogic.IsBetterLevelChart("z_stellar.bms", "a_stellar.bms", "stellar"));
        }

        [Fact]
        public void PickPreferredChart_ChoosesLowestRankAndKeepsFirstOnTie()
        {
            Assert.Equal("b.bms", AlbumDiscoveryLogic.PickPreferredChart(new[] { "a.bml", "b.bms", "c.bme", "d.bms" }));
            Assert.Equal("a.bme", AlbumDiscoveryLogic.PickPreferredChart(new[] { "a.bme", "b.bml" }));
        }

        [Theory]
        [InlineData("cosmic", "cosmic")]
        [InlineData("  COSMIC  ", "cosmic")]
        [InlineData("song_stellar", "stellar")]
        [InlineData("song-void", "void")]
        [InlineData("song cosmic", "cosmic")]
        [InlineData("song (stellar)", "stellar")]
        [InlineData("song [void]", "void")]
        [InlineData("songcosmic", null)]
        [InlineData("cosmic_extra", null)]
        [InlineData("hard", null)]
        public void MatchLevelFromStem_RecognizesExactAndDelimitedSuffixes(string stem, string? expected)
        {
            Assert.Equal(expected, AlbumDiscoveryLogic.MatchLevelFromStem(stem));
        }

        [Theory]
        [InlineData(".png", true)]
        [InlineData(".PNG", true)]
        [InlineData(".jpg", true)]
        [InlineData(".jpeg", true)]
        [InlineData(".bmp", false)]
        [InlineData(".webp", false)]
        [InlineData("", false)]
        public void IsImageExtension_MatchesSupportedJacketExtensionsCaseInsensitively(string ext, bool expected)
        {
            Assert.Equal(expected, AlbumDiscoveryLogic.IsImageExtension(ext));
        }
    }
}
