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

        [Theory]
        [InlineData("CON", true)]
        [InlineData("prn", true)]
        [InlineData("AUX.txt", true)]
        [InlineData("nul.mp4", true)]
        [InlineData("COM1", true)]
        [InlineData("com9.bms", true)]
        [InlineData("LPT1", true)]
        [InlineData("lpt9 .ogg", true)]
        [InlineData("COM0", true)]
        [InlineData("COM10", false)]
        [InlineData("console.ogg", false)]
        [InlineData("normal.bms", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsWindowsReservedDeviceName_DetectsReservedNamesAcrossExtensions(string? fileName, bool expected)
        {
            Assert.Equal(expected, FileStampPathLogic.IsWindowsReservedDeviceName(fileName));
        }

        [Theory]
        [InlineData("bga.mp4", false)]
        [InlineData("video/bga.mp4", false)]
        [InlineData(@"video\bga.mp4", false)]
        [InlineData("._bga.mp4", true)]
        [InlineData("video/._bga.mp4", true)]
        [InlineData(@"._video\bga.mp4", true)]
        [InlineData("CON/bga.mp4", true)]
        [InlineData(@"video\nul.mp4", true)]
        [InlineData("sub/com1 .webm", true)]
        [InlineData("sub/LPT9/movie.mp4", true)]
        [InlineData("sub/console.mp4", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void HasDisallowedRelativePathSegment_RejectsAppleDoubleAndReservedSegments(string? relativePath, bool expected)
        {
            Assert.Equal(expected, FileStampPathLogic.HasDisallowedRelativePathSegment(relativePath));
        }

        [Theory]
        [InlineData("COM0.txt", true)]
        [InlineData("lpt0", true)]
        [InlineData("COM1.bms", true)]
        [InlineData("LPT9.ogg", true)]
        [InlineData("COMX.txt", false)]
        public void IsWindowsReservedDeviceName_CoversZeroAndSuperscriptDigits(string fileName, bool expected)
        {
            Assert.Equal(expected, FileStampPathLogic.IsWindowsReservedDeviceName(fileName));
            Assert.True(FileStampPathLogic.IsWindowsReservedDeviceName("COM" + (char)0x00B9 + ".txt"));
            Assert.True(FileStampPathLogic.IsWindowsReservedDeviceName("LPT" + (char)0x00B2));
            Assert.True(FileStampPathLogic.IsWindowsReservedDeviceName("COM" + (char)0x00B3));
        }

        [Theory]
        [InlineData("._chart.bms", true)]
        [InlineData(" ._music.ogg ", true)]
        [InlineData("._", true)]
        [InlineData("CON.bms", true)]
        [InlineData("nul", true)]
        [InlineData("lpt1 .ogg", true)]
        [InlineData("chart.bms", false)]
        [InlineData(".hidden.txt", false)]
        [InlineData("song..ogg", false)]
        [InlineData("", false)]
        [InlineData("   ", false)]
        [InlineData(null, false)]
        public void IsDisallowedFileName_RejectsAppleDoubleAndReservedNames(string? fileName, bool expected)
        {
            Assert.Equal(expected, FileStampPathLogic.IsDisallowedFileName(fileName));
        }
    }
}
