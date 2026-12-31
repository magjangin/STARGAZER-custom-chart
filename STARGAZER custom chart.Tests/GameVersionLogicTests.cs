using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class GameVersionLogicTests
    {
        private const string SampleAcf = "\"AppState\"\n{\n\t\"appid\"\t\t\"3446490\"\n\t\"buildid\"\t\t\"21205351\"\n"
            + "\t\"TargetBuildID\"\t\t\"21300000\"\n\t\"AutoUpdateBehavior\"\t\t\"0\"\n}\n";

        [Fact]
        public void TryReadAcfValue_ReadsExactKey_NotTargetBuildId()
        {
            Assert.Equal("21205351", GameVersionLogic.TryReadAcfValue(SampleAcf, "buildid"));
            Assert.Equal("21300000", GameVersionLogic.TryReadAcfValue(SampleAcf, "TargetBuildID"));
            Assert.Equal("0", GameVersionLogic.TryReadAcfValue(SampleAcf, "autoupdatebehavior"));
            Assert.Null(GameVersionLogic.TryReadAcfValue(SampleAcf, "missing"));
            Assert.Null(GameVersionLogic.TryReadAcfValue(null, "buildid"));
        }

        [Fact]
        public void ClassifyBuild_ComparesWithPinnedBuild()
        {
            Assert.Equal(SteamBuildState.Pinned, GameVersionLogic.ClassifyBuild(GameVersionLogic.PinnedSteamBuildId));
            Assert.Equal(SteamBuildState.Different, GameVersionLogic.ClassifyBuild("99999999"));
            Assert.Equal(SteamBuildState.Unknown, GameVersionLogic.ClassifyBuild(" "));
        }

        [Fact]
        public void IsAutoUpdateGuarded_RequiresBehaviorOneOrReadOnly()
        {
            Assert.True(GameVersionLogic.IsAutoUpdateGuarded("1", acfReadOnly: false));
            Assert.True(GameVersionLogic.IsAutoUpdateGuarded("0", acfReadOnly: true));
            Assert.False(GameVersionLogic.IsAutoUpdateGuarded("0", acfReadOnly: false));
            Assert.False(GameVersionLogic.IsAutoUpdateGuarded(null, acfReadOnly: false));
        }

        [Fact]
        public void Compare_DetectsFirstRunSameAndChanged()
        {
            string current = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            Assert.Equal("v2|ga=100:200|meta=300:400", current);
            Assert.Equal(FingerprintComparison.FirstRun, GameVersionLogic.Compare(null, current));
            Assert.Equal(FingerprintComparison.Same, GameVersionLogic.Compare(current + "\n", current));
            Assert.Equal(FingerprintComparison.Changed,
                GameVersionLogic.Compare(GameVersionLogic.BuildFingerprint(100, 200, 300, 999), current));
        }

        [Fact]
        public void Compare_LegacyV1_ComparesOnlyGameAssembly()
        {
            string current = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            Assert.Equal(FingerprintComparison.Same, GameVersionLogic.Compare("100:200", current));
            Assert.Equal(FingerprintComparison.Changed, GameVersionLogic.Compare("100:201", current));
        }

        [Fact]
        public void HasPartChanged_NamesTheChangedFile()
        {
            string previous = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            string current = GameVersionLogic.BuildFingerprint(100, 200, 300, 401);
            Assert.False(GameVersionLogic.HasPartChanged(previous, current, "ga"));
            Assert.True(GameVersionLogic.HasPartChanged(previous, current, "meta"));

            // v1에는 meta 정보가 없으므로 바뀌었다고 단정하지 않는다.
            Assert.True(GameVersionLogic.HasPartChanged("100:199", current, "ga"));
            Assert.False(GameVersionLogic.HasPartChanged("100:199", current, "meta"));
        }

        [Fact]
        public void BuildFingerprint_MissingMetadata_UsesNone()
        {
            string fingerprint = GameVersionLogic.BuildFingerprint(1, 2, null, null);
            Assert.Equal("none", GameVersionLogic.TryGetPart(fingerprint, "meta"));
            Assert.Equal("1:2", GameVersionLogic.TryGetPart(fingerprint, "ga"));
        }

        [Theory]
        // 실측 ACF(2026-11-23): buildid == TargetBuildID, StateFlags 4 → 대기 없음.
        [InlineData("21205351", "21205351", "4", false)]
        // Steam 은 대기 중인 업데이트가 없을 때 TargetBuildID 를 0 으로 쓰기도 한다 → 거짓 경고 금지.
        [InlineData("21205351", "0", "4", false)]
        [InlineData("21205351", "", "4", false)]
        [InlineData("21205351", null, null, false)]
        // 다른 빌드를 목표로 대기 중.
        [InlineData("21205351", "22000000", "4", true)]
        // StateFlags 의 UpdateRequired(2) 비트만으로도 대기 중으로 본다(4|2 = 6).
        [InlineData("21205351", "0", "6", true)]
        [InlineData("21205351", "21205351", " 6 ", true)]
        // 숫자가 아니면 플래그는 무시한다.
        [InlineData("21205351", "21205351", "abc", false)]
        // buildId가 비어 있을 때는 TargetBuildID 불일치만으로 대기 중으로 오판하지 않는다.
        [InlineData(null, "21205351", "4", false)]
        [InlineData("", "21205351", "4", false)]
        [InlineData("21205351", "21205351", "1028", true)] // UpdateQueued(1024) | Installed(4)
        public void IsUpdatePending_IgnoresZeroTargetAndReadsStateFlags(string? buildId, string? target, string? flags, bool expected)
        {
            Assert.Equal(expected, GameVersionLogic.IsUpdatePending(buildId, target, flags));
        }

        [Fact]
        public void Compare_CorruptedV2WithoutGaPart_TreatedAsFirstRun()
        {
            string current = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            Assert.Equal(FingerprintComparison.FirstRun, GameVersionLogic.Compare("v2|corrupted", current));
            Assert.Equal(FingerprintComparison.FirstRun, GameVersionLogic.Compare("v2|ga=|meta=300:400", current));
            Assert.Equal(FingerprintComparison.FirstRun, GameVersionLogic.Compare("v2|ga=none|meta=300:400", current));
        }

        [Fact]
        public void Compare_MissingMetadataOnEitherSide_IsNotTreatedAsUpdate()
        {
            string withMeta = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            string withoutMeta = GameVersionLogic.BuildFingerprint(100, 200, null, null);
            Assert.Equal(FingerprintComparison.Same, GameVersionLogic.Compare(withoutMeta, withMeta));
            Assert.Equal(FingerprintComparison.Same, GameVersionLogic.Compare(withMeta, withoutMeta));
            Assert.Equal(FingerprintComparison.Changed,
                GameVersionLogic.Compare(withoutMeta, GameVersionLogic.BuildFingerprint(101, 200, 300, 400)));
        }

        [Fact]
        public void ShouldWriteFingerprint_UpdatesWhenGaChangedEvenIfMetadataMissing()
        {
            string prevWithMeta = GameVersionLogic.BuildFingerprint(100, 200, 300, 400);
            string sameGaNoMeta = GameVersionLogic.BuildFingerprint(100, 200, null, null);
            string changedGaNoMeta = GameVersionLogic.BuildFingerprint(101, 200, null, null);

            Assert.False(GameVersionLogic.ShouldWriteFingerprint(prevWithMeta, sameGaNoMeta, hasMetadata: false));
            Assert.True(GameVersionLogic.ShouldWriteFingerprint(prevWithMeta, changedGaNoMeta, hasMetadata: false));
            Assert.True(GameVersionLogic.ShouldWriteFingerprint(null, sameGaNoMeta, hasMetadata: false));
        }

        [Theory]
        [InlineData("21205351", "21205351", "260", true)]     // UpdateRunning(256) | Installed(4)
        [InlineData("21205351", "21205351", "1048580", true)] // Downloading(1048576) | Installed(4)
        [InlineData("21205351", "21205351", "2147483654", true)]  // 최상위 비트(2^31) | UpdateRequired(2) | Installed(4) — int 범위 밖
        [InlineData("21205351", "21205351", "2147483652", false)] // 최상위 비트(2^31) | Installed(4) — 대기 비트 없음
        [InlineData("21205351", "21205351", "-1", false)]         // 손상된 음수 StateFlags — 부호 없는 정수만 허용
        [InlineData("21205351", "21205351", "-2", false)]
        public void IsUpdatePending_RecognizesDownloadAndRunningFlags(string? buildId, string? target, string? flags, bool expected)
        {
            Assert.Equal(expected, GameVersionLogic.IsUpdatePending(buildId, target, flags));
        }

        [Fact]
        public void TryReadAcfValue_IgnoresKeyTextInsideQuotedValues()
        {
            string acf = "\"AppState\"\n{\n\t\"name\"\t\t\"\"buildid\" \"999\"\"\n\t\"buildid\"\t\t\"21205351\"\n}\n";
            Assert.Equal("21205351", GameVersionLogic.TryReadAcfValue(acf, "buildid"));
        }

        [Theory]
        [InlineData("\"buildid\"\t\"21205351\"\r\n", "buildid", "21205351")]
        [InlineData("   \"buildid\"  \"21205351\"", "BUILDID", "21205351")]
        [InlineData("\"appid\" \"1\"\r\"buildid\" \"42\"\r", "buildid", "42")]
        [InlineData("\"buildid\" \"\"", "buildid", "")]
        [InlineData("\"buildid\"\"21205351\"", "buildid", null)]
        [InlineData("\"buildid_extra\" \"999\"", "buildid", null)]
        [InlineData("\"buildid\" \"unclosed", "buildid", null)]
        [InlineData("\"buildid\" \"1\"\n", "", null)]
        public void TryReadAcfValue_HandlesLineEndingsWhitespaceAndMalformedLines(string acf, string key, string? expected)
        {
            Assert.Equal(expected, GameVersionLogic.TryReadAcfValue(acf, key));
        }

        [Theory]
        [InlineData("v2|ga=none|meta=300:400")]
        [InlineData("v2|ga=|meta=300:400")]
        [InlineData("v2|corrupted")]
        [InlineData("")]
        public void ShouldWriteFingerprint_RepairsCorruptedV2WithoutGaEvenIfMetadataMissing(string corruptedPrevious)
        {
            string currentNoMeta = GameVersionLogic.BuildFingerprint(100, 200, null, null);
            Assert.True(GameVersionLogic.ShouldWriteFingerprint(corruptedPrevious, currentNoMeta, hasMetadata: false));
        }
    }
}
