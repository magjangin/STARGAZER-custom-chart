using System;

namespace STARGAZER_custom_chart
{
    // 노트 연출(속도 측정·스웨이·카오스 오프셋) 순수 수학 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class NoteMotionLogic
    {
        internal const float MinElapsedSeconds = 0.001f;
        internal const float MaxElapsedSeconds = 0.25f;
        internal const float MinMeasuredSpeedPxPerSec = 1f;
        internal const float MaxMeasuredSpeedPxPerSec = 50000f;
        internal const float MaxChaosOffsetPx = 100000f;
        internal const float VelocityFollowRate = 0.25f;

        internal static bool TryComputeVelocitySample(
            float prevX,
            float prevY,
            float prevDeltatime,
            float curX,
            float curY,
            float curDeltatime,
            out float velocityX,
            out float velocityY)
        {
            float elapsed = curDeltatime - prevDeltatime;
            float absElapsed = MathF.Abs(elapsed);
            if (!float.IsFinite(elapsed) || absElapsed < MinElapsedSeconds || absElapsed > MaxElapsedSeconds)
            {
                velocityX = 0f;
                velocityY = 0f;
                return false;
            }

            float vx = (curX - prevX) / elapsed;
            float vy = (curY - prevY) / elapsed;
            if (!float.IsFinite(vx) || !float.IsFinite(vy))
            {
                velocityX = 0f;
                velocityY = 0f;
                return false;
            }

            float speedL1 = MathF.Abs(vx) + MathF.Abs(vy);
            if (speedL1 < MinMeasuredSpeedPxPerSec || speedL1 > MaxMeasuredSpeedPxPerSec)
            {
                velocityX = 0f;
                velocityY = 0f;
                return false;
            }

            velocityX = vx;
            velocityY = vy;
            return true;
        }

        internal static float SmoothVelocity(float current, float sample)
        {
            if (!float.IsFinite(sample))
            {
                return float.IsFinite(current) ? current : 0f;
            }

            if (!float.IsFinite(current))
            {
                return sample;
            }

            float smoothed = current + ((sample - current) * VelocityFollowRate);
            return float.IsFinite(smoothed) ? smoothed : sample;
        }

        internal static bool ShouldSwayOnX(float velocityX, float velocityY)
        {
            return MathF.Abs(velocityY) >= MathF.Abs(velocityX);
        }

        internal static (float OffsetX, float OffsetY) ComputeChaosOffset(
            float velocityX,
            float velocityY,
            float deltatime,
            float chaosFactor)
        {
            if (chaosFactor == 1f
                || !float.IsFinite(velocityX)
                || !float.IsFinite(velocityY)
                || !float.IsFinite(deltatime)
                || !float.IsFinite(chaosFactor))
            {
                return (0f, 0f);
            }

            float scale = deltatime * (chaosFactor - 1f);
            float ox = velocityX * scale;
            float oy = velocityY * scale;
            if (!float.IsFinite(scale) || !float.IsFinite(ox) || !float.IsFinite(oy))
            {
                return (0f, 0f);
            }

            if (ox > MaxChaosOffsetPx) ox = MaxChaosOffsetPx;
            else if (ox < -MaxChaosOffsetPx) ox = -MaxChaosOffsetPx;
            if (oy > MaxChaosOffsetPx) oy = MaxChaosOffsetPx;
            else if (oy < -MaxChaosOffsetPx) oy = -MaxChaosOffsetPx;
            return (ox, oy);
        }

        internal static float ComputeSwayOffset(
            float timeSeconds,
            float speedHz,
            float phase,
            float amplitude,
            bool enableDamping,
            float dampingTime,
            float deltatime)
        {
            if (amplitude <= 0f
                || !float.IsFinite(amplitude)
                || !float.IsFinite(timeSeconds)
                || !float.IsFinite(speedHz)
                || !float.IsFinite(phase)
                || !float.IsFinite(deltatime))
            {
                return 0f;
            }

            float wave = MathF.Sin((timeSeconds * speedHz * 2f * MathF.PI) + phase);
            if (!float.IsFinite(wave))
            {
                return 0f;
            }

            if (!enableDamping || dampingTime <= 0f || !float.IsFinite(dampingTime))
            {
                return amplitude * wave;
            }

            float damping = deltatime / dampingTime;
            if (damping < 0f)
            {
                damping = 0f;
            }
            else if (damping > 1f)
            {
                damping = 1f;
            }

            return amplitude * wave * damping;
        }

        internal const int StaleNoteActiveTickThreshold = 120;
        internal const int PruneIntervalActiveTicks = 600;

        internal static bool ShouldPruneState(
            int currentActiveTick,
            int stateLastActiveTick,
            bool isTransformAlive,
            int staleThreshold = StaleNoteActiveTickThreshold)
        {
            if (!isTransformAlive)
            {
                return true;
            }

            return currentActiveTick >= stateLastActiveTick
                && (currentActiveTick - stateLastActiveTick) > staleThreshold;
        }
    }
}
