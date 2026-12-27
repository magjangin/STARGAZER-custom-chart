using System;
using System.IO;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public class TextNormalizerTests
    {
        [Fact]
        public void RunsInTheSameModeAsTheGame() =>
            Assert.Equal("\u1100\u1161", "\u1100\u1161".Normalize(System.Text.NormalizationForm.FormC));

        [Theory]
        [InlineData("\u1112\u1169\u11AF\u1103\u1173 \u1109\u1175\u110C\u1161\u11A8", "홀드 시작")]
        [InlineData("\u110C\u1166\u1106\u1169\u11A8", "제목")]
        [InlineData("か\u3099ハ\u309A", "がパ")]
        [InlineData("Cafe\u0301", "Café")]
        [InlineData("이미 합쳐진 글 abc", "이미 합쳐진 글 abc")]
        [InlineData("", "")]
        public void Compose_JoinsMacStyleText(string text, string expected) =>
            Assert.Equal(expected, TextNormalizer.Compose(text));

        // 맥에서 압축한 곡 폴더: 폴더 이름과 info.txt 이름표가 자모로 풀려 있다.
        [Fact]
        public void Album_FromMac_ShowsJoinedHangul()
        {
            string root = Path.Combine(Path.GetTempPath(), "sg-nfd-" + Guid.NewGuid().ToString("N"));
            string dir = Path.Combine(root, "\u1107\u1169\u11B7\u1102\u1161\u11AF");
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "music.ogg"), "x");
                Assert.Equal("봄날", CustomAlbum.TryLoad(dir)!.DisplayName);
                File.WriteAllText(Path.Combine(dir, "info.txt"), "\u110C\u1166\u1106\u1169\u11A8 : \u1107\u1161\u1105\u1161\u11B7\n");
                Assert.Equal("바람", CustomAlbum.TryLoad(dir)!.DisplayName);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
