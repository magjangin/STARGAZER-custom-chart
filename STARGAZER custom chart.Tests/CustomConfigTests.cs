using System;
using System.IO;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class CustomConfigTests : IDisposable
    {
        private readonly string _tempDir;

        public CustomConfigTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sgz_test_cfg_" + Guid.NewGuid().ToString("N"));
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
        public void LoadFromFolder_CreatesDefaultFileWithSafeDefaults()
        {
            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(File.Exists(Path.Combine(_tempDir, "config.txt")));
            Assert.False(settings.AutoPlay);
            Assert.False(settings.AllPerfect);
            Assert.True(settings.AllPerfectCustomOnly);
            Assert.True(settings.UnlockAll);
            Assert.False(settings.VerboseInvocationLogging);
            Assert.True(settings.FocusedHarmonyInvocationLogging);
            Assert.Equal(24, settings.BgmCacheMaxEntries);
            Assert.Equal(32, settings.JacketCacheMaxEntries);
        }

        // 무인 점검은 늘 자동 연주로 돌고, 사용자의 설정 파일은 고치지 않는다.
        [Fact]
        public void LoadFromFolder_SmokeTest_ForcesAutoPlayInMemoryOnly()
        {
            Assert.False(CustomConfig.LoadFromFolder(_tempDir).SmokeTest);
            string path = Path.Combine(_tempDir, "config.txt");
            string text = File.ReadAllText(path).Replace("SmokeTest=false", "SmokeTest=true").Replace("AllPerfect=false", "AllPerfect=true");
            File.WriteAllText(path, text);

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(settings.SmokeTest);
            Assert.True(settings.AutoPlay);
            Assert.False(settings.AllPerfect);
            Assert.Equal(text, File.ReadAllText(path));
        }

        // 다른 커스텀 모드의 config.txt에서 되던 표기가 여기서도 돼야 한다.
        [Theory]
        [InlineData("켬", true)]
        [InlineData("사용", true)]
        [InlineData("활성", true)]
        [InlineData("예", true)]
        [InlineData("开", true)]
        [InlineData("启用", true)]
        [InlineData("有効", true)]
        [InlineData("t", true)]
        [InlineData("끔", false)]
        [InlineData("사용안함", false)]
        [InlineData("사용 안 함", false)]
        [InlineData("미사용", false)]
        [InlineData("아니오", false)]
        [InlineData("关", false)]
        [InlineData("禁用", false)]
        [InlineData("無効", false)]
        [InlineData("f", false)]
        public void LoadFromFolder_AcceptsWordsAndCommentsTheOtherModsAccept(string raw, bool expected)
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), $"// AutoPlay = {(expected ? 0 : 1)}\nAutoPlay = {raw} // 메모\nUnlockAll = {raw}  # 메모");

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.Equal(expected, settings.AutoPlay);
            Assert.Equal(expected, settings.UnlockAll);
        }

        [Fact]
        public void LoadFromFolder_ParsesJacketCacheMaxEntries()
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), "JacketCacheMaxEntries = 64\nBgmCacheMaxEntries = 12");

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.Equal(64, settings.JacketCacheMaxEntries);
            Assert.Equal(12, settings.BgmCacheMaxEntries);
        }

        [Fact]
        public void LoadFromFolder_ParsesLocalizedBoolsAndNormalizesChaosRange()
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), string.Join("\n",
                "autoplay = 켜기",
                "AllPerfect : 是",
                "NoteSpeedChaos = 1",
                "NoteSpeedChaosMin = 2.5",
                "NoteSpeedChaosMax = 0.01"));

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(settings.AutoPlay);
            Assert.True(settings.AllPerfect);
            Assert.True(settings.NoteSpeedChaos);
            Assert.Equal(0.05f, settings.NoteSpeedChaosMin, 3);
            Assert.Equal(2.5f, settings.NoteSpeedChaosMax, 3);
        }
    
        [Fact]
        public void FindUnknownKeys_SuggestsNearestKnownKeyForTypos()
        {
            var unknown = CustomConfig.FindUnknownKeys(new[] { "AllPerfet", "auto_play", "UnlockAll", "autoplay", "Note Sway", "TotallyUnrelatedSetting" });

            Assert.Equal(4, unknown.Count);
            Assert.Contains(("AllPerfet", (string?)"AllPerfect"), unknown);
            Assert.Contains(("auto_play", (string?)"autoplay"), unknown);
            Assert.Contains(("Note Sway", (string?)"NoteSway"), unknown);
            Assert.Contains(("TotallyUnrelatedSetting", (string?)null), unknown);
        }

        [Fact]
        public void FindUnknownKeys_KnownKeysAreCaseInsensitive()
        {
            Assert.Empty(CustomConfig.FindUnknownKeys(new[] { "AUTOPLAY", "allperfect", "bgmcachemaxentries", "jacketcachemaxentries" }));
            // 예전 버전이 만들던 설정은 오타로 보지 않는다.
            Assert.Empty(CustomConfig.FindUnknownKeys(new[] { "EnableNoiseSuppression" }));
        }

        [Fact]
        public void LoadFromFolder_Utf16LeWithoutTrailingNewline_AppendsMissingEntriesPreservingEncoding()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            File.WriteAllText(configPath, "autoplay = true", System.Text.Encoding.Unicode);

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);
            string[] lines = SafeTextReader.ReadAllLines(configPath);

            Assert.True(settings.AutoPlay);
            Assert.Equal("autoplay = true", lines[0]);
            Assert.Contains(lines, l => l.StartsWith("UnlockAll=", StringComparison.Ordinal));
        }

        [Fact]
        public void LoadFromFolder_OversizedConfig_IsNotModifiedAndUsesDefaults()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            using (var stream = new FileStream(configPath, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            long beforeLength = new FileInfo(configPath).Length;
            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.Equal(beforeLength, new FileInfo(configPath).Length);
            Assert.False(settings.AutoPlay);
            Assert.Equal(24, settings.BgmCacheMaxEntries);
        }

        [Fact]
        public void LoadFromFolder_NegativeCacheLimits_FallBackToDefaultsAndEmptyValueKeyIsNotDuplicated()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            File.WriteAllText(configPath, string.Join("\n",
                "autoplay =",
                "BgmCacheMaxEntries = -5",
                "JacketCacheMaxEntries = -1"));

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);
            string[] lines = File.ReadAllLines(configPath);

            Assert.False(settings.AutoPlay);
            Assert.Equal(24, settings.BgmCacheMaxEntries);
            Assert.Equal(32, settings.JacketCacheMaxEntries);
            // 빈 값이라도 이미 있는 autoplay 키는 파일 끝에 중복 추가하지 않는다.
            Assert.DoesNotContain(lines, l => l.StartsWith("autoplay=", StringComparison.Ordinal));
        }

        [Fact]
        public void LoadFromFolder_QuotedValuesAndDuplicateKeys_LastQuotedValueWins()
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), string.Join("\n",
                "autoplay = false",
                "AllPerfect = \"true\"",
                "NoteSwaySpeed = '1.5'",
                "autoplay = “true”"));

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(settings.AutoPlay);
            Assert.True(settings.AllPerfect);
            Assert.Equal(1.5f, settings.NoteSwaySpeed, 3);
        }

        [Theory]
        [InlineData("\"on\"", "on")]
        [InlineData("'1'", "1")]
        [InlineData("\"", "\"")]
        [InlineData("\"abc'", "\"abc'")]
        [InlineData("plain", "plain")]
        public void StripSurroundingQuotes_OnlyStripsMatchingPairs(string input, string expected)
        {
            Assert.Equal(expected, CustomConfig.StripSurroundingQuotes(input));
        }

        [Fact]
        public void LoadFromFolder_ParsesInlineCommentsFullwidthSeparatorsAndClampsSwayBounds()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            File.WriteAllText(configPath, string.Join("\n",
                "autoplay ： true # inline comment",
                "NoteSway ＝ 1",
                "NoteSwayAmplitude = -5",
                "NoteSwaySpeed = 9999",
                "NoteSpeedChaosMax = 5000"));

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(settings.AutoPlay);
            Assert.True(settings.NoteSway);
            Assert.Equal(0f, settings.NoteSwayAmplitude);
            Assert.Equal(100f, settings.NoteSwaySpeed);
            Assert.Equal(100f, settings.NoteSpeedChaosMax);
        }

        [Fact]
        public void LoadFromFolder_Utf32LeWithoutTrailingNewline_AppendsMissingEntriesPreservingEncoding()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            File.WriteAllText(configPath, "autoplay = true", System.Text.Encoding.UTF32);

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);
            string[] lines = SafeTextReader.ReadAllLines(configPath);

            Assert.True(settings.AutoPlay);
            Assert.Equal("autoplay = true", lines[0]);
            Assert.Contains(lines, l => l.StartsWith("UnlockAll=", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("0.6", 0.6f, false)]
        [InlineData(" 1.8 ", 1.8f, false)]
        [InlineData("0,6", 0.6f, true)]
        [InlineData("０．６", 0.6f, false)]   // 전각 "０．６"
        [InlineData("１，５", 1.5f, true)]    // 전각 "１，５"
        [InlineData("-2", -2f, false)]
        public void TryParseLenientFloat_AcceptsFullWidthAndCommaDecimal(string text, float expected, bool usedComma)
        {
            Assert.True(CustomConfig.TryParseLenientFloat(text, out float value, out bool usedCommaDecimal));
            Assert.Equal(expected, value, 4);
            Assert.Equal(usedComma, usedCommaDecimal);
        }

        [Theory]
        [InlineData("1,000.5")]
        [InlineData("1,2,3")]
        [InlineData("abc")]
        [InlineData("NaN")]
        [InlineData("")]
        public void TryParseLenientFloat_RejectsAmbiguousOrInvalid(string text)
        {
            Assert.False(CustomConfig.TryParseLenientFloat(text, out _, out _));
        }

        [Fact]
        public void LoadFromFolder_ReadsFullWidthIntegersAndCommaDecimals()
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), "BgmCacheMaxEntries=８\nNoteSpeedChaosMin=0,7\nNoteSpeedChaosMax=1,9\n");

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.Equal(8, settings.BgmCacheMaxEntries);
            Assert.Equal(0.7f, settings.NoteSpeedChaosMin, 4);
            Assert.Equal(1.9f, settings.NoteSpeedChaosMax, 4);
        }

        [Fact]
        public void LoadFromFolder_ReadsFullWidthBooleanValues()
        {
            File.WriteAllText(Path.Combine(_tempDir, "config.txt"), "NoteSway=１\nUnlockAll=０\nAllPerfect=ｔｒｕｅ\n");

            CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);

            Assert.True(settings.NoteSway);
            Assert.False(settings.UnlockAll);
            Assert.True(settings.AllPerfect);
        }

        [Fact]
        public void AttachLogger_NullArguments_DoNotThrow()
        {
            CustomConfig.AttachLogger(null!, null!);
            CustomConfig.LogInfo("[Test] buffered safely");
        }

        [Fact]
        public void LoadFromFolder_AppendsMissingEntriesWithSharedHandleOpen()
        {
            string configPath = Path.Combine(_tempDir, "config.txt");
            File.WriteAllText(configPath, "autoplay = true\n");

            using (var reader = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                CustomConfig.Settings settings = CustomConfig.LoadFromFolder(_tempDir);
                Assert.True(settings.AutoPlay);
            }

            string content = File.ReadAllText(configPath);
            Assert.Contains("UnlockAll=", content);
        }

        [Theory]
        [InlineData(65001, new byte[] { 0x0A }, true)]
        [InlineData(65001, new byte[] { 0x0D }, true)]
        [InlineData(65001, new byte[] { 0x41 }, false)]
        [InlineData(65001, new byte[] { }, false)]
        [InlineData(1200, new byte[] { 0x0A, 0x00 }, true)]
        [InlineData(1200, new byte[] { 0x0D, 0x00 }, true)]
        [InlineData(1200, new byte[] { 0x00, 0x0A }, false)]
        [InlineData(1200, new byte[] { 0x0A }, false)]
        [InlineData(1201, new byte[] { 0x00, 0x0A }, true)]
        [InlineData(1201, new byte[] { 0x00, 0x0D }, true)]
        [InlineData(1201, new byte[] { 0x0A, 0x00 }, false)]
        [InlineData(12000, new byte[] { 0x0A, 0x00, 0x00, 0x00 }, true)]
        [InlineData(12000, new byte[] { 0x0D, 0x00, 0x00, 0x00 }, true)]
        [InlineData(12000, new byte[] { 0x00, 0x00, 0x00, 0x0A }, false)]
        [InlineData(12000, new byte[] { 0x0A, 0x00 }, false)]
        [InlineData(12001, new byte[] { 0x00, 0x00, 0x00, 0x0A }, true)]
        [InlineData(12001, new byte[] { 0x00, 0x00, 0x00, 0x0D }, true)]
        [InlineData(12001, new byte[] { 0x0A, 0x00, 0x00, 0x00 }, false)]
        public void BufferEndsWithNewLine_HandlesAllSupportedEncodingsAndTruncatedTails(int codePage, byte[] tail, bool expected)
        {
            Assert.Equal(expected, CustomConfig.BufferEndsWithNewLine(tail, codePage));
        }
    }
}
