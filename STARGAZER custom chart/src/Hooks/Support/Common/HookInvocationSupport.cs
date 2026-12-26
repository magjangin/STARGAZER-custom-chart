using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // ─────────────────────────────────────────────────────────────────────────────
        // 공용 Prefix/Postfix 디스패치
        //
        // MethodBase마다 HookSite를 한 번만 계산해 두고(역할 enum + 로그 자격 + 스로틀 상태),
        // 이후 호출은 사전 조회 1회 + switch로 끝난다. 각 대상은 PatchSpec.Phase에 따라 Prefix 또는
        // Postfix 한쪽에만 걸리므로(InvocationPatches.cs), 아래 두 switch는 서로 겹치지 않는다.
        // 역할은 PatchSpec 논리 이름으로 정하므로(RegisterResolvedTarget), 업데이트로 대체 해석된
        // 대상(이름이 바뀐 람다, 네임스페이스가 바뀐 타입, 오타 수정 이름)도 같은 핸들러로 연결된다.
        // ─────────────────────────────────────────────────────────────────────────────

        private enum HookKind
        {
            None,
            PlayerBasePlay,
            PatternLoaderLoad,
            PatternLoaderLambda,
            CurrentTrackViewerListen,
            PlayInfoViewerShowPlayInfo,
            TrackSelectorSet,
            LevelSelectorFetchTrackRecord,
            LevelSelectorFetchJacektImage,
        }

        private static readonly Dictionary<string, HookKind> HookKindsByLogicalName = new Dictionary<string, HookKind>(StringComparer.Ordinal)
        {
            ["Il2CppStargazer.Play.PlayerBase.Play"] = HookKind.PlayerBasePlay,
            [PatternLoaderTypeName + ".Load"] = HookKind.PatternLoaderLoad,
            [PatternLoaderTypeName + "." + PatternLoaderLambdaName] = HookKind.PatternLoaderLambda,
            ["Il2CppStargazer.Play.Widgets.CurrentTrackViewer.Listen"] = HookKind.CurrentTrackViewerListen,
            ["Il2CppStargazer.Travel.Result.PlayInfoViewer.ShowPlayInfo"] = HookKind.PlayInfoViewerShowPlayInfo,
            ["Il2CppStargazer.Travel.TrackSelector.TrackSelector.Set"] = HookKind.TrackSelectorSet,
            ["Il2CppStargazer.Travel.LevelSelector.LevelSelector.FetchTrackRecord"] = HookKind.LevelSelectorFetchTrackRecord,
            ["Il2CppStargazer.Travel.LevelSelector.LevelSelector.FetchJacektImage"] = HookKind.LevelSelectorFetchJacektImage,
        };

        // HookPrefix switch가 처리하는 역할. 나머지는 HookPostfix switch가 처리한다.
        // 새 HookKind를 추가할 때 어느 switch에 넣었는지 여기와 맞출 것(ValidateInvocationHookTable이 검사).
        private static readonly HashSet<HookKind> PrefixHookKinds = new HashSet<HookKind>
        {
            HookKind.PlayerBasePlay,
            HookKind.PatternLoaderLoad,
        };

        // 시작 시 1회: PatchSpec ↔ HookKind ↔ 단계 ↔ 포커스 로그 목록이 서로 맞는지 검사한다.
        // 표를 고치다 한쪽만 바꾸면 훅은 걸리는데 핸들러가 안 도는 "조용한 고장"이 생기므로 로그로 드러낸다.
        private static void ValidateInvocationHookTable()
        {
            var handlers = new Dictionary<string, bool>(HookKindsByLogicalName.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, HookKind> pair in HookKindsByLogicalName)
            {
                handlers[pair.Key] = PrefixHookKinds.Contains(pair.Value);
            }

            var specEntries = new List<(string LogicalName, bool IsPrefix)>(InvocationPatchSpecs.Length);
            for (int i = 0; i < InvocationPatchSpecs.Length; i++)
            {
                PatchSpec spec = InvocationPatchSpecs[i];
                specEntries.Add((spec.LogicalName, spec.Phase == HookPhase.Prefix));
            }

            List<string> problems = PatchResolutionLogic.FindDispatchTableMismatches(
                specEntries,
                handlers,
                FocusedHarmonyInvocationMethods);

            for (int i = 0; i < problems.Count; i++)
            {
                MelonLogger.Error($"[HookPatch][table] {problems[i]}");
            }
        }

        private sealed class HookSite
        {
            public HookSite(HookKind kind, string logicalName, bool focused)
            {
                Kind = kind;
                LogicalName = logicalName;
                Focused = focused;
            }

            public HookKind Kind { get; }
            public string LogicalName { get; }
            public bool Focused { get; }
            public long ThrottleWindowStartMs;
            public int ThrottleCount;
        }

        private static readonly ConcurrentDictionary<MethodBase, HookSite> HookSites =
            new ConcurrentDictionary<MethodBase, HookSite>();

        private static HookSite GetHookSite(MethodBase method)
        {
            return HookSites.GetOrAdd(method, static m =>
            {
                string logicalName = TryGetResolvedTargetLogicalName(m) ?? $"{m.DeclaringType?.FullName}.{m.Name}";
                HookKind kind = HookKindsByLogicalName.TryGetValue(logicalName, out HookKind mapped) ? mapped : HookKind.None;
                return new HookSite(kind, logicalName, FocusedHarmonyInvocationMethods.Contains(logicalName));
            });
        }

        private static void HookPrefix(MethodBase __originalMethod, object? __instance, object[]? __args)
        {
            try
            {
                HookSite site = GetHookSite(__originalMethod);
                object[] args = __args ?? Array.Empty<object>();

                switch (site.Kind)
                {
                    case HookKind.PatternLoaderLoad:
                        TryWrapPatternLoaderOnCompleted(__instance);
                        break;

                    case HookKind.PlayerBasePlay:
                        HandlePlayerBasePlayPrefix(__instance, args);
                        break;
                }

                if (EnableVerboseInvocationLogging && !ShouldSkipInvocationLog(site))
                {
                    MelonLogger.Msg($"[HookInvoke][PRE] {BuildInvocationSignature(__originalMethod, __instance, args)}");
                }
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure($"[HookInvoke][PRE] {__originalMethod?.Name ?? "?"} handler failed", ex);
            }
        }

        private static void HandlePlayerBasePlayPrefix(object? playerBase, object[] args)
        {
            UpdateCustomChartPlayState(args.Length > 0 ? args[0] : null);
            ResetNoteMotionState();
            TryStartCustomBgaForPlayScene(playerBase);
            MelonLogger.Msg("[PlayScene] 플레이씬 진입");

            if (EnableForceAutoPlayAtPlayerBasePlay)
            {
                TryEnablePlayerBaseAutoPlay(playerBase);
            }
        }

        private static void HookPostfix(MethodBase __originalMethod, object? __instance, object[]? __args)
        {
            try
            {
                HookSite site = GetHookSite(__originalMethod);
                object[] args = __args ?? Array.Empty<object>();
                if (EnableVerboseInvocationLogging && !ShouldSkipInvocationLog(site))
                {
                    MelonLogger.Msg($"[HookInvoke][POST] {BuildInvocationSignature(__originalMethod, __instance, args)}");
                }

                switch (site.Kind)
                {
                    case HookKind.CurrentTrackViewerListen:
                        ApplyCustomLevelDisplayToPlayScene(__instance);
                        break;

                    case HookKind.PlayInfoViewerShowPlayInfo:
                        CleanupCustomBga();
                        MelonLogger.Msg("[PlayScene] 결과 화면 진입");
                        HandleResultPlayInfoLevelDisplay(__instance, args);
                        break;

                    case HookKind.PatternLoaderLambda:
                        if (IsCustomChartPlayActive)
                        {
                            ProbeNoteArrayMembers(args.Length > 0 ? args[0] : null, PatternLoaderLambdaProbeSource);
                        }
                        break;

                    case HookKind.TrackSelectorSet:
                        if (args.Length > 0 && args[0] is not null)
                        {
                            HandleTrackSelectorSetTracks(args[0]);
                        }
                        break;

                    // Refresh는 패치하면 NRE가 나므로, 게임이 표시를 다시 채운 뒤 불리는 이 두 훅에서 재적용한다.
                    case HookKind.LevelSelectorFetchTrackRecord:
                    case HookKind.LevelSelectorFetchJacektImage:
                        HandleLevelSelectorRefresh(__instance);
                        break;
                }
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure($"[HookInvoke][POST] {__originalMethod?.Name ?? "?"} handler failed", ex);
            }
        }

        private static Type? _autoPlayOwnerType;
        private static PropertyInfo? _autoPlayProp;
        private static FieldInfo? _autoPlayField;
        private static MethodInfo? _autoPlaySetter;

        private static readonly object[] SingleTrueArg = { true };

        private static void TryEnablePlayerBaseAutoPlay(object? playerBaseInstance)
        {
            object? alivePlayer = UnwrapAliveIl2Cpp(playerBaseInstance);
            if (alivePlayer is null)
            {
                return;
            }
            playerBaseInstance = alivePlayer;

            try
            {
                Type type = playerBaseInstance.GetType();
                if (_autoPlayOwnerType != type)
                {
                    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    PropertyInfo? prop = null;
                    try
                    {
                        prop = type.GetProperty("IsAutoPlay", Flags) ?? type.GetProperty("AutoPlay", Flags);
                    }
                    catch (AmbiguousMatchException)
                    {
                        PropertyInfo[] props = PatchResolutionLogic.SafeGetProperties(type, Flags);
                        for (int i = 0; i < props.Length; i++)
                        {
                            PropertyInfo candidateProp = props[i];
                            if (string.Equals(candidateProp.Name, "IsAutoPlay", StringComparison.Ordinal)
                                || string.Equals(candidateProp.Name, "AutoPlay", StringComparison.Ordinal))
                            {
                                prop = candidateProp;
                                break;
                            }
                        }
                    }
                    _autoPlayProp = (prop is not null && prop.CanWrite && prop.PropertyType == typeof(bool)) ? prop : null;

                    FieldInfo? field = null;
                    if (_autoPlayProp is null)
                    {
                        FieldInfo? candidate = ResolveFieldWithHierarchy(type, "IsAutoPlay")
                            ?? ResolveFieldWithHierarchy(type, "isAutoPlay")
                            ?? ResolveFieldWithHierarchy(type, "autoPlay");
                        if (candidate is not null && candidate.FieldType == typeof(bool) && !candidate.IsInitOnly && !candidate.IsLiteral)
                        {
                            field = candidate;
                        }
                    }
                    _autoPlayField = field;

                    MethodInfo? setter = null;
                    if (_autoPlayProp is null && _autoPlayField is null)
                    {
                        MethodInfo[] methods = PatchResolutionLogic.SafeGetMethods(type, Flags);
                        for (int i = 0; i < methods.Length; i++)
                        {
                            MethodInfo m = methods[i];
                            if ((string.Equals(m.Name, "set_IsAutoPlay", StringComparison.Ordinal)
                                    || string.Equals(m.Name, "SetAutoPlay", StringComparison.Ordinal))
                                && PatchResolutionLogic.SafeGetParameters(m) is { Length: 1 } p
                                && p[0].ParameterType == typeof(bool))
                            {
                                setter = m;
                                break;
                            }
                        }
                    }
                    _autoPlaySetter = setter;

                    _autoPlayOwnerType = type;
                }

                bool applied = false;
                if (_autoPlayProp is not null)
                {
                    _autoPlayProp.SetValue(playerBaseInstance, true);
                    applied = true;
                }
                else if (_autoPlayField is not null)
                {
                    _autoPlayField.SetValue(playerBaseInstance, true);
                    applied = true;
                }
                else if (_autoPlaySetter is not null)
                {
                    _autoPlaySetter.Invoke(playerBaseInstance, SingleTrueArg);
                    applied = true;
                }
                else if (LogOnce($"PlayerBaseAutoPlay.Missing.{type.FullName}"))
                {
                    MelonLogger.Warning($"[PlayerBaseAutoPlay] {type.FullName} 에서 IsAutoPlay 멤버를 찾지 못해 오토플레이를 적용할 수 없습니다.");
                }

                if (EnableRuntimeProbeLogging)
                {
                    object? afterObj = TryGetMemberValue(playerBaseInstance, type, "IsAutoPlay")
                        ?? TryGetMemberValue(playerBaseInstance, type, "isAutoPlay");
                    MelonLogger.Msg($"[PlayerBaseAutoPlay] applied={applied} after={afterObj?.ToString() ?? "<unknown>"}");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[PlayerBaseAutoPlay] failed: {FormatExceptionMessage(ex)}");
            }
        }

        private static bool ShouldSkipInvocationLog(HookSite site)
        {
            if (!EnableVerboseInvocationLogging)
            {
                return true;
            }

            if (EnableFocusedHarmonyInvocationLogging && !site.Focused)
            {
                return true;
            }

            long now = Environment.TickCount64;
            lock (site)
            {
                if (site.ThrottleCount == 0 || now - site.ThrottleWindowStartMs > InvocationLogWindowMs)
                {
                    site.ThrottleWindowStartMs = now;
                    site.ThrottleCount = 1;
                    return false;
                }

                site.ThrottleCount++;
                return site.ThrottleCount > InvocationLogMaxPerWindow;
            }
        }

        private static string BuildInvocationSignature(MethodBase method, object? instance, object[] args)
        {
            var builder = new StringBuilder();
            builder.Append(method.DeclaringType?.FullName ?? "<unknown-type>");
            builder.Append('.');
            builder.Append(method.Name);
            builder.Append(" instance=");
            builder.Append(instance is null ? "<static>" : instance.GetType().FullName ?? instance.GetType().Name);
            builder.Append(" args=[");
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }

                builder.Append("arg");
                builder.Append(i);
                builder.Append('=');
                builder.Append(FormatInvocationValue(args[i]));
            }
            builder.Append(']');
            return builder.ToString();
        }

        private static string FormatInvocationValue(object? value)
        {
            if (value is null)
            {
                return "null";
            }

            Type type = value.GetType();
            if (type.IsPrimitive || value is string || value is decimal || type.IsEnum)
            {
                return $"{type.Name}:{value}";
            }

            return type.FullName ?? type.Name;
        }
    }
}
