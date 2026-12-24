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

        [Theory]
        [InlineData(@"H:\hwa\song\music.ogg", "file:///H:/hwa/song/music.ogg")]
        [InlineData(@"H:\hwa\my song\music.ogg", "file:///H:/hwa/my%20song/music.ogg")]
        [InlineData(@"H:\hwa\a%41b\c#1?.ogg", "file:///H:/hwa/a%2541b/c%231%3F.ogg")]
        [InlineData(@"H:\hwa\a+b\c%20d#1.ogg", "file:///H:/hwa/a%2Bb/c%2520d%231.ogg")]
        [InlineData(@"H:\hwa\곡\music.ogg", "file:///H:/hwa/%EA%B3%A1/music.ogg")]
        [InlineData(@"\\server\share\hwa\music.ogg", "file://server/share/hwa/music.ogg")]
        [InlineData("/home/user/hwa/music.ogg", "file:///home/user/hwa/music.ogg")]
        [InlineData("", "")]
        public void ToFileUri_EscapesEverySegmentButKeepsDriveAndHost(string path, string expected)
        {
            Assert.Equal(expected, FileStampPathLogic.ToFileUri(path));
        }
    }
}
