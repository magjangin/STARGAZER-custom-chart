using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class SaveGuardLogicTests
    {
        [Fact]
        public void Evaluate_NullResult_BlocksOnlyWhenCustomPlayActive()
        {
            Assert.Equal(SaveGuardDecision.BlockDefensiveNullResult,
                SaveGuardLogic.Evaluate(false, false, false, true, false, true, false));
            Assert.Equal(SaveGuardDecision.Allow,
                SaveGuardLogic.Evaluate(false, false, false, false, false, true, false));
        }

        [Fact]
        public void Evaluate_MissingPlayTrack_BlocksOnlyWhenCustomPlayActive()
        {
            Assert.Equal(SaveGuardDecision.BlockDefensiveMissingTrack,
                SaveGuardLogic.Evaluate(true, false, false, true, false, true, false));
            Assert.Equal(SaveGuardDecision.Allow,
                SaveGuardLogic.Evaluate(true, false, false, false, false, true, false));
        }

        [Fact]
        public void Evaluate_CustomTrack_AlwaysBlocked()
        {
            Assert.Equal(SaveGuardDecision.BlockCustomTrack,
                SaveGuardLogic.Evaluate(true, true, true, true, false, true, false));
            // 씬 전환 등으로 isCustomPlayActive가 먼저 내려갔더라도 주입 트랙 포인터가 일치하면 무조건 차단한다.
            Assert.Equal(SaveGuardDecision.BlockCustomTrack,
                SaveGuardLogic.Evaluate(true, true, true, false, false, true, false));
        }

        // 플레이 시작 시엔 커스텀으로 판정됐는데 결과의 트랙이 우리 주입 객체로 식별되지 않는 경우
        // (업데이트로 결과 데이터가 트랙을 복사/래핑해 포인터가 달라지는 등). 공식 기록을 지키려고 막는다.
        [Fact]
        public void Evaluate_TrackNotRecognizedDuringCustomPlay_BlocksDefensively()
        {
            Assert.Equal(SaveGuardDecision.BlockDefensiveTrackMismatch,
                SaveGuardLogic.Evaluate(true, true, false, true, false, true, false));
            Assert.Equal(SaveGuardDecision.BlockDefensiveTrackMismatch,
                SaveGuardLogic.Evaluate(true, true, false, true, true, false, false));
        }

        [Fact]
        public void Evaluate_OfficialTrack_BlocksOnlyWhenAllPerfectAppliesToOfficial()
        {
            Assert.Equal(SaveGuardDecision.Allow,
                SaveGuardLogic.Evaluate(true, true, false, false, true, true, false));
            Assert.Equal(SaveGuardDecision.BlockOfficialAllPerfect,
                SaveGuardLogic.Evaluate(true, true, false, false, true, false, false));
            Assert.Equal(SaveGuardDecision.Allow,
                SaveGuardLogic.Evaluate(true, true, false, false, false, false, false));
            // 결과·트랙 추출에 실패해도 공식 곡 AllPerfect가 켜져 있으면 치트 점수가 저장되지 않게 막는다.
            Assert.Equal(SaveGuardDecision.BlockOfficialAllPerfect,
                SaveGuardLogic.Evaluate(false, false, false, false, true, false, false));
            Assert.Equal(SaveGuardDecision.BlockOfficialAllPerfect,
                SaveGuardLogic.Evaluate(true, false, false, false, true, false, false));
            // 커스텀 전용 AllPerfect(AllPerfectCustomOnly=true)는 공식 곡 추출 실패 시 막지 않는다.
            Assert.Equal(SaveGuardDecision.Allow,
                SaveGuardLogic.Evaluate(true, false, false, false, true, true, false));
        }
    
        // autoplay는 곡 구분 없이 켜지므로 공식 곡 자동 연주 결과도 기록에 남지 않게 막는다.
        [Fact]
        public void Evaluate_OfficialTrack_BlockedWhenAutoPlayEnabled()
        {
            Assert.Equal(SaveGuardDecision.BlockOfficialAutoPlay,
                SaveGuardLogic.Evaluate(true, true, false, false, false, true, true));
            // 공식 곡 AllPerfect 차단이 먼저 판정된다(둘 다 막는 결과는 같음).
            Assert.Equal(SaveGuardDecision.BlockOfficialAllPerfect,
                SaveGuardLogic.Evaluate(true, true, false, false, true, false, true));
            // 커스텀 트랙/커스텀 플레이 판정은 autoplay와 무관하게 그대로.
            Assert.Equal(SaveGuardDecision.BlockCustomTrack,
                SaveGuardLogic.Evaluate(true, true, true, true, false, true, true));
            // 결과·트랙 추출에 실패해도 autoplay면 어느 곡이든 자동 연주 결과이므로 막는다.
            Assert.Equal(SaveGuardDecision.BlockOfficialAutoPlay,
                SaveGuardLogic.Evaluate(true, false, false, false, false, true, true));
            Assert.Equal(SaveGuardDecision.BlockOfficialAutoPlay,
                SaveGuardLogic.Evaluate(false, false, false, false, false, true, true));
        }

        [Theory]
        [InlineData("Play", true)]
        [InlineData("play", true)]
        [InlineData("PlayScene", true)]
        [InlineData("ResultClear", true)]
        [InlineData("ResultFail", true)]
        [InlineData("Loading", true)]
        [InlineData("SceneTransition", true)]
        [InlineData("Playlist", false)]
        [InlineData("ReplayViewer", false)]
        [InlineData("DisplaySettings", false)]
        [InlineData("HowToPlay", false)]
        [InlineData("TravelMode", false)]
        [InlineData("Title", false)]
        [InlineData("ModeSelect", false)]
        [InlineData("EnterTravel", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void ShouldPreservePlaySession_PreservesPlayAndResultScenesOnly(string? sceneName, bool expected)
        {
            Assert.Equal(expected, SaveGuardLogic.ShouldPreservePlaySession(sceneName));
        }

        [Theory]
        [InlineData("Title", true)]
        [InlineData("MainMenu", true)]
        [InlineData("ModeSelect", true)]
        [InlineData("EnterTravel", true)]
        [InlineData("Play", false)]
        [InlineData("ResultClear", false)]
        [InlineData(null, false)]
        public void ShouldClearLevelSelectorAlbum_ClearsOnMenuAndModeReturnScenes(string? sceneName, bool expected)
        {
            Assert.Equal(expected, SaveGuardLogic.ShouldClearLevelSelectorAlbum(sceneName));
        }

        [Fact]
        public void ShouldApplyAllPerfect_MatchesSaveGuardPolicy()
        {
            Assert.False(SaveGuardLogic.ShouldApplyAllPerfect(false, true, true, true));
            Assert.False(SaveGuardLogic.ShouldApplyAllPerfect(true, true, false, false));
            Assert.False(SaveGuardLogic.ShouldApplyAllPerfect(true, true, true, false));
            Assert.True(SaveGuardLogic.ShouldApplyAllPerfect(true, true, true, true));
            Assert.True(SaveGuardLogic.ShouldApplyAllPerfect(true, false, false, false));
        }
    }
}
