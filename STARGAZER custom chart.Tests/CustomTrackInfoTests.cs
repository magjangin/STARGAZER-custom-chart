using System;
using System.IO;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class CustomTrackInfoTests : IDisposable
    {
        private readonly string _tempDir;

        public CustomTrackInfoTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sgz_test_info_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void TryParse_StripsSurroundingQuotesFromValues()
        {
            string path = Path.Combine(_tempDir, "info.txt");
            File.WriteAllText(path, "title = \"Re:Quote\"\nartist = 'Someone'\ncosmic = \"12\"");

            CustomTrackInfo? info = CustomTrackInfo.TryParse(path);

            Assert.NotNull(info);
            Assert.Equal("Re:Quote", info!.Title);
            Assert.Equal("Someone", info.Artist);
            Assert.Equal("12", info.Levels["cosmic"]);
        }

        [Theory]
        [InlineData("곡제목", "작곡")]
        [InlineData("標題", "藝術家")]
        [InlineData("曲名", "曲師")]
        [InlineData("タイトル", "アーティスト")]
        public void TryParse_AcceptsSameKeysAsOtherMods(string titleKey, string artistKey)
        {
            string path = Path.Combine(_tempDir, "info.txt");
            File.WriteAllText(path, titleKey + " : A\n" + artistKey + " = B");

            CustomTrackInfo? info = CustomTrackInfo.TryParse(path);

            Assert.Equal("A", info!.Title);
            Assert.Equal("B", info.Artist);
        }

        [Fact]
        public void TryParse_SupportsMultilingualKeysAndLevels()
        {
            string path = Path.Combine(_tempDir, "info.txt");
            File.WriteAllText(path, string.Join("\n",
                "# comment",
                "曲名 = 星之门",
                "作曲 : Hwa",
                "宇宙 = 3",
                "恒星 : 8",
                "void = 14+"));

            CustomTrackInfo? info = CustomTrackInfo.TryParse(path);

            Assert.NotNull(info);
            Assert.Equal("星之门", info!.Title);
            Assert.Equal("Hwa", info.Artist);
            Assert.Equal("3", info.Levels["cosmic"]);
            Assert.Equal("8", info.Levels["stellar"]);
            Assert.Equal("14+", info.Levels["void"]);
        }

        [Fact]
        public void TryParse_SupportsFullWidthSeparatorsAndKoreanKeys()
        {
            string path = Path.Combine(_tempDir, "info_kr.txt");
            File.WriteAllText(path, string.Join("\n",
                "곡 제목 ： 별빛 여정",
                "작곡 ＝ 홍길동",
                "cosmic ： 5",
                "stellar ＝ 10",
                "void ＝ 15"));

            CustomTrackInfo? info = CustomTrackInfo.TryParse(path);

            Assert.NotNull(info);
            Assert.Equal("별빛 여정", info!.Title);
            Assert.Equal("홍길동", info.Artist);
            Assert.Equal("5", info.Levels["cosmic"]);
            Assert.Equal("10", info.Levels["stellar"]);
            Assert.Equal("15", info.Levels["void"]);
        }

        [Fact]
        public void TryParse_MissingOrOversizedFile_ReturnsNull()
        {
            Assert.Null(CustomTrackInfo.TryParse(Path.Combine(_tempDir, "missing.txt")));

            string bigPath = Path.Combine(_tempDir, "big_info.txt");
            using (var stream = new FileStream(bigPath, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            Assert.Null(CustomTrackInfo.TryParse(bigPath));
        }

        [Fact]
        public void TryParse_SupportsKoreanAndTraditionalChineseLevelKeys()
        {
            string path = Path.Combine(_tempDir, "info_i18n.txt");
            File.WriteAllText(path, string.Join("\n",
                "코스믹 : 4",
                "스텔라 : 9",
                "보이드 : 13",
                "title = Test"));

            CustomTrackInfo? ko = CustomTrackInfo.TryParse(path);
            Assert.NotNull(ko);
            Assert.Equal("4", ko!.Levels["cosmic"]);
            Assert.Equal("9", ko.Levels["stellar"]);
            Assert.Equal("13", ko.Levels["void"]);

            File.WriteAllText(path, "恆星 : 10\n虛空 : 14");
            CustomTrackInfo? tc = CustomTrackInfo.TryParse(path);
            Assert.NotNull(tc);
            Assert.Equal("10", tc!.Levels["stellar"]);
            Assert.Equal("14", tc.Levels["void"]);
        }
    }
}
