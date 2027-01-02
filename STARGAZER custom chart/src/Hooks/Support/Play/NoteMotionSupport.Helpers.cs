using System;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static NoteMotionState CreateNoteMotionState(RectTransform transform)
        {
            int laneKey = TryGetLaneKey(transform);
            var state = new NoteMotionState
            {
                LaneKey = laneKey,
                SwayPhase = (float)(NoteMotionRandom.NextDouble() * Math.PI * 2d),
                ChaosFactor = PickNoteChaosFactor(laneKey),
            };

            // 같은 레인의 다른 노트가 이미 진행 방향을 재 뒀으면 첫 프레임부터 그대로 쓴다.
            // 그러지 않으면 노트마다 두 번째 프레임에 오프셋이 한꺼번에 붙어 눈에 띄게 튄다.
            if (laneKey != 0 && NoteMotionLanes.TryGetValue(laneKey, out NoteMotionLane? lane) && lane.HasVelocity)
            {
                state.VelocityX = lane.VelocityX;
                state.VelocityY = lane.VelocityY;
                state.HasVelocity = true;
                state.SwayOnX = lane.SwayOnX;
            }

            return state;
        }

        private static void StoreLaneMotion(NoteMotionState state)
        {
            if (state.LaneKey == 0)
            {
                return;
            }

            NoteMotionLane lane = GetOrCreateLane(state.LaneKey);
            lane.VelocityX = state.VelocityX;
            lane.VelocityY = state.VelocityY;
            lane.HasVelocity = true;
            lane.SwayOnX = state.SwayOnX;
        }

        private static NoteMotionLane GetOrCreateLane(int laneKey)
        {
            if (!NoteMotionLanes.TryGetValue(laneKey, out NoteMotionLane? lane))
            {
                lane = new NoteMotionLane();
                NoteMotionLanes[laneKey] = lane;
            }

            return lane;
        }

        private static int TryGetLaneKey(RectTransform transform)
        {
            Transform? parent = transform.parent;
            return parent == null || parent.Pointer == IntPtr.Zero ? 0 : parent.GetInstanceID();
        }

        private static float PickNoteChaosFactor(int laneKey)
        {
            if (!CustomConfig.NoteSpeedChaos)
            {
                return 1f;
            }

            if (!CustomConfig.NoteSpeedChaosPerLane || laneKey == 0)
            {
                return RandomChaosFactor();
            }

            // 같은 레인 = 같은 부모 아래. 레인마다 배율을 하나만 뽑으면 레인 안에서는 순서가 유지된다.
            NoteMotionLane lane = GetOrCreateLane(laneKey);
            if (!lane.HasChaosFactor)
            {
                lane.ChaosFactor = RandomChaosFactor();
                lane.HasChaosFactor = true;
            }

            return lane.ChaosFactor;
        }

        private static float RandomChaosFactor()
        {
            float min = CustomConfig.NoteSpeedChaosMin;
            float max = CustomConfig.NoteSpeedChaosMax;
            return min + ((float)NoteMotionRandom.NextDouble() * (max - min));
        }

        private static float ComputeNoteSwayOffset(float phase, float deltatime)
        {
            return NoteMotionLogic.ComputeSwayOffset(
                NoteMotionTime(),
                CustomConfig.NoteSwaySpeed,
                phase,
                CustomConfig.NoteSwayAmplitude,
                CustomConfig.NoteSwayDamping,
                CustomConfig.NoteSwayDampingTime,
                deltatime);
        }

        /// <summary>지금 프레임 번호. 프레임이 바뀐 첫 호출에서만 활성 틱을 하나 올린다.</summary>
        private static int AdvanceNoteMotionFrame()
        {
            int frame = CurrentNoteMotionFrame();
            if (_noteMotionLastActiveFrame != frame)
            {
                _noteMotionLastActiveFrame = frame;
                _noteMotionActiveTick++;
            }

            return frame;
        }

        // OnUpdate(프레임당 1회)에서 부른다. 노트 연출이 꺼져 있으면 IL2CPP 호출 없이 바로 돌아간다.
        private static void CacheNoteMotionFrame()
        {
            if (!NoteMotionEnabled)
            {
                return;
            }

            NoteMotionFrame = Time.frameCount;
            NoteMotionFrameTime = Time.time;
        }

        private static int CurrentNoteMotionFrame()
        {
            if (NoteMotionFrame < 0)
            {
                NoteMotionFrame = Time.frameCount;
                NoteMotionFrameTime = Time.time;
            }

            return NoteMotionFrame;
        }

        private static float NoteMotionTime()
        {
            CurrentNoteMotionFrame();
            return NoteMotionFrameTime;
        }

        private static bool IsAliveRectTransform(RectTransform? rect)
            => rect != null && rect.Pointer != IntPtr.Zero;

        private static RectTransform? ResolveActiveNoteTransform(
            Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase note,
            ref bool hasKnown,
            NoteMotionState? known,
            bool hasFrameGap)
        {
            RectTransform? transform = hasKnown && IsAliveRectTransform(known!.RectTransform)
                ? known.RectTransform
                : null;
            if (hasFrameGap && transform != null)
            {
                RectTransform? liveTransform = TryGetNoteRectTransform(note);
                if (!IsAliveRectTransform(liveTransform) || liveTransform!.Pointer != known!.TransformPtr)
                {
                    // 포인터가 새 노트로 재사용됨
                    transform = IsAliveRectTransform(liveTransform) ? liveTransform : null;
                    hasKnown = false;
                }
            }

            if (transform == null)
            {
                transform = TryGetNoteRectTransform(note);
                if (!IsAliveRectTransform(transform))
                {
                    return null;
                }

                if (hasKnown && transform!.Pointer != known!.TransformPtr)
                {
                    hasKnown = false;
                }
            }

            return transform;
        }

        private static RectTransform? TryGetNoteRectTransform(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase note)
        {
            // 새 노트를 처음 볼 때만 불린다. 파괴된 객체를 거르려면 여기서는 Unity 비교와 네이티브 포인터를 함께 확인한다.
            Component? component = note.TryCast<Component>();
            if (component == null || component.Pointer == IntPtr.Zero)
            {
                return null;
            }

            Transform? transform = component.transform;
            if (transform == null || transform.Pointer == IntPtr.Zero)
            {
                return null;
            }

            RectTransform? rect = transform.TryCast<RectTransform>();
            // 캐시 쪽은 is null로만 보므로, 파괴된 Unity 객체 래퍼가 남지 않게 null로 정규화한다.
            return IsAliveRectTransform(rect) ? rect : null;
        }

        private static void PruneNoteMotionStates()
        {
            if (_noteMotionActiveTick - NoteMotionLastPruneActiveTick < NoteMotionLogic.PruneIntervalActiveTicks)
            {
                return;
            }

            NoteMotionLastPruneActiveTick = _noteMotionActiveTick;

            StaleNoteMotionKeys.Clear();
            foreach (var pair in NoteMotionStates)
            {
                if (NoteMotionLogic.ShouldPruneState(
                    _noteMotionActiveTick,
                    pair.Value.LastActiveTick,
                    IsAliveRectTransform(pair.Value.RectTransform)))
                {
                    StaleNoteMotionKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < StaleNoteMotionKeys.Count; i++)
            {
                NoteMotionStates.Remove(StaleNoteMotionKeys[i]);
            }
            StaleNoteMotionKeys.Clear();
        }

        // 진행 방향을 제대로 쟀는지 로그로 확인할 수 있게 곡마다 한 번만 찍는다.
        private static void LogNoteMotionVelocityOnce(NoteMotionState state, Vector2 basePosition, float deltatime)
        {
            if (NoteMotionVelocityLogged)
            {
                return;
            }

            NoteMotionVelocityLogged = true;
            MelonLogger.Msg(
                $"[NoteMotion] 진행 방향 측정: pos=({basePosition.x:0.#},{basePosition.y:0.#}) deltatime={deltatime:0.###}s "
                + $"v=({state.VelocityX:0.#},{state.VelocityY:0.#})px/s swayAxis={(state.SwayOnX ? "X" : "Y")} "
                + $"chaos={state.ChaosFactor:0.##}");
        }

        private static void WarnNoteMotionOnce(string phase, Exception ex)
        {
            if (LogOnce($"NoteMotion.{phase}.{ex.GetType().Name}"))
            {
                MelonLogger.Warning($"[NoteMotion][{phase}] 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private sealed class NoteMotionState
        {
            public RectTransform? RectTransform;
            public IntPtr TransformPtr;
            public Vector2 BasePosition;
            public bool HasBase;
            public int LastFrame = -1;
            public int LastActiveTick;
            public float LastDeltatime;

            public float VelocityX;
            public float VelocityY;
            public bool HasVelocity;

            public int LaneKey;
            public float SwayPhase;
            public bool SwayOnX = true;
            public float ChaosFactor = 1f;

            public void RememberBase(Vector2 basePosition, float deltatime, int frame, int activeTick)
            {
                BasePosition = basePosition;
                LastDeltatime = deltatime;
                HasBase = true;
                LastFrame = frame;
                LastActiveTick = activeTick;
            }
        }

        private sealed class NoteMotionLane
        {
            public float VelocityX;
            public float VelocityY;
            public bool HasVelocity;
            public bool SwayOnX = true;
            public float ChaosFactor = 1f;
            public bool HasChaosFactor;
        }
    }
}
