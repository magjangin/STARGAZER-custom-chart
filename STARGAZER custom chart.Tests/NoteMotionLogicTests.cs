using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class NoteMotionLogicTests
    {
        [Fact]
        public void TryComputeVelocitySample_RejectsZeroSpeedAndMicroSpike()
        {
            // 멈춰 있는 노트(속도 0)
            Assert.False(NoteMotionLogic.TryComputeVelocitySample(0f, 100f, 1.0f, 0f, 100f, 0.98f, out _, out _));

            // 극미세 시간차(< 1ms) 스파이크
            Assert.False(NoteMotionLogic.TryComputeVelocitySample(0f, 100f, 1.0f, 0f, 99f, 0.9999f, out _, out _));

            // 큰 시간 공백(> 0.25s)
            Assert.False(NoteMotionLogic.TryComputeVelocitySample(0f, 500f, 2.0f, 0f, 100f, 1.5f, out _, out _));

            // 정상 낙하(deltatime이 줄어들며 Y도 감소 → v > 0)
            Assert.True(NoteMotionLogic.TryComputeVelocitySample(0f, 1000f, 2.0f, 0f, 980f, 1.98f, out float vx, out float vy));
            Assert.Equal(0f, vx, 3);
            Assert.Equal(1000f, vy, 1);
            Assert.True(NoteMotionLogic.ShouldSwayOnX(vx, vy));
        }

        [Fact]
        public void ShouldSwayOnX_SwitchesToYForHorizontalNotes()
        {
            Assert.False(NoteMotionLogic.ShouldSwayOnX(800f, 50f));
            Assert.True(NoteMotionLogic.ShouldSwayOnX(50f, 800f));
        }

        [Fact]
        public void ComputeChaosOffset_ConvergesToZeroAtJudgeLine()
        {
            (float ox, float oy) = NoteMotionLogic.ComputeChaosOffset(0f, 1000f, 1.5f, 1.8f);
            Assert.Equal(0f, ox, 3);
            Assert.Equal(1200f, oy, 1);

            (float zx, float zy) = NoteMotionLogic.ComputeChaosOffset(0f, 1000f, 0f, 1.8f);
            Assert.Equal(0f, zx, 3);
            Assert.Equal(0f, zy, 3);
        }

        [Fact]
        public void ComputeSwayOffset_RespectsDampingAndPostJudgeLine()
        {
            float full = NoteMotionLogic.ComputeSwayOffset(0.25f, 1f, 0f, 20f, enableDamping: true, dampingTime: 0.4f, deltatime: 0.8f);
            Assert.Equal(20f, full, 3);

            float half = NoteMotionLogic.ComputeSwayOffset(0.25f, 1f, 0f, 20f, enableDamping: true, dampingTime: 0.4f, deltatime: 0.2f);
            Assert.Equal(10f, half, 3);

            float past = NoteMotionLogic.ComputeSwayOffset(0.25f, 1f, 0f, 20f, enableDamping: true, dampingTime: 0.4f, deltatime: -0.1f);
            Assert.Equal(0f, past, 3);
        }

        [Fact]
        public void ShouldPruneState_PreservesLiveNotesAcrossLongPauseAndPrunesDestroyedOrExpired()
        {
            // 장시간 일시정지 후 복귀 첫 프레임에서도 활성 틱 차이는 1이므로 살아 있는 노트는 보존된다.
            Assert.False(NoteMotionLogic.ShouldPruneState(currentActiveTick: 51, stateLastActiveTick: 50, isTransformAlive: true));
            Assert.False(NoteMotionLogic.ShouldPruneState(currentActiveTick: 170, stateLastActiveTick: 50, isTransformAlive: true));

            // 120 활성 프레임 이상 갱신되지 않은 노트만 만료로 제거한다.
            Assert.True(NoteMotionLogic.ShouldPruneState(currentActiveTick: 171, stateLastActiveTick: 50, isTransformAlive: true));

            // RectTransform이 파괴된 노트는 활성 틱 차이와 무관하게 즉시 제거 대상이다.
            Assert.True(NoteMotionLogic.ShouldPruneState(currentActiveTick: 51, stateLastActiveTick: 50, isTransformAlive: false));
        }

        [Fact]
        public void ComputeOffsets_ReturnZeroOnNonFiniteInputs()
        {
            Assert.Equal((0f, 0f), NoteMotionLogic.ComputeChaosOffset(float.NaN, 100f, 0.5f, 1.5f));
            Assert.Equal((0f, 0f), NoteMotionLogic.ComputeChaosOffset(0f, float.PositiveInfinity, 0.5f, 1.5f));
            Assert.Equal(0f, NoteMotionLogic.ComputeSwayOffset(0.25f, float.NaN, 0f, 20f, true, 0.4f, 0.5f));
            Assert.Equal(0f, NoteMotionLogic.ComputeSwayOffset(0.25f, 1f, float.PositiveInfinity, 20f, true, 0.4f, 0.5f));
        }

        [Fact]
        public void ComputeChaosOffset_GuardsOverflowAndClampsExtremeDeltatime()
        {
            Assert.Equal((0f, 0f), NoteMotionLogic.ComputeChaosOffset(50000f, 50000f, 1e36f, 2f));

            (float ox, float oy) = NoteMotionLogic.ComputeChaosOffset(50000f, -50000f, 100f, 2f);
            Assert.Equal(NoteMotionLogic.MaxChaosOffsetPx, ox);
            Assert.Equal(-NoteMotionLogic.MaxChaosOffsetPx, oy);
        }

        [Fact]
        public void SmoothVelocity_IgnoresNonFiniteSamples()
        {
            Assert.Equal(100f, NoteMotionLogic.SmoothVelocity(100f, float.NaN));
            Assert.Equal(100f, NoteMotionLogic.SmoothVelocity(100f, float.PositiveInfinity));
            Assert.Equal(0f, NoteMotionLogic.SmoothVelocity(float.NaN, float.NaN));
            Assert.Equal(50f, NoteMotionLogic.SmoothVelocity(float.NaN, 50f));
        }
    }
}
