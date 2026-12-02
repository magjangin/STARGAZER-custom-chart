using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class FileStampPathLogicTests
    {
        [Theory]
        [InlineData(@"H:\hwa\song\music.ogg", false)]
        [InlineData(@"H:\hwa\song...title\music..ogg", false)]
        [InlineData(@"\\server\share\hwa\music.ogg", false)]
        [InlineData(@"H:\hwa\song\\music.ogg", true)]
        [InlineData(@"H:/hwa/song/music.ogg", true)]
        [InlineData(@"H:\hwa\song\..\music.ogg", true)]
        [InlineData(@"H:\hwa\song\.", true)]
        [InlineData(@"H:hwa\music.ogg", true)]
        [InlineData(@"\hwa\music.ogg", true)]
        [InlineData(@"hwa\song\music.ogg", true)]
        [InlineData("", true)]
        public void NeedsFullPathNormalization_DistinguishesDotsInNamesFromDotSegments(string path, bool expected)
        {
            Assert.Equal(expected, FileStampPathLogic.NeedsFullPathNormalization(path));
        }
    }
}
