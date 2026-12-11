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
                MelonLogger.Warning($"[HookInvoke][PRE] handler failed: {FormatExceptionMessage(ex)}");
            }
        }

        private static void HandlePlayerBasePlayPrefix(object? playerBase, object[] args)
        {
            UpdateCustomChartPlayState(args.Length > 0 ? args[0] : null);
            ResetNoteMotionState();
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
                MelonLogger.Warning($"[HookInvoke][POST] handler failed: {FormatExceptionMessage(ex)}");
            }
        }

        private static Type? _autoPlayOwnerType;
        private static PropertyInfo? _autoPlayProp;
        private static FieldInfo? _autoPlayField;
        private static MethodInfo? _autoPlaySetter;

        private static void TryEnablePlayerBaseAutoPlay(object? playerBaseInstance)
        {
            if (playerBaseInstance is null)
            {
                return;
            }

            if (playerBaseInstance is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase il2cpp && il2cpp.Pointer == IntPtr.Zero)
            {
                return;
            }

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
                        if (candidate is not null && candidate.FieldType == typeof(bool))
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
                    _autoPlaySetter.Invoke(playerBaseInstance, new object[] { true });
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

        // ─────────────────────────────────────────────────────────────────────────────
        // 2차 경로: INNER_PatternLoader.onCompleted 이중래퍼(Dual-Wrapper)
        //
        // 1차 경로(람다 _Load_b__5_0 Postfix)는 람다 이름에 의존한다. 이름이 바뀌어 1차 해석이 실패해도
        // 공개 프로퍼티 onCompleted(Action<Pattern>)는 남아 있을 가능성이 높으므로, Load 시점에 그것을
        // 감싸 패턴을 받는다. 둘 다 살아 있으면 람다 안에서 onCompleted(=래퍼)가 먼저 불리고 그 뒤에
        // 람다 Postfix가 불리므로, ProbeNoteArrayMembers가 패턴 포인터로 중복을 거른다.
        // ─────────────────────────────────────────────────────────────────────────────

        private const string PatternLoaderLambdaProbeSource = "PatternLoader.Lambda";
        private const string PatternLoaderDualWrapperProbeSource = "PatternLoader.DualWrapper";

        // PatternLoader 인스턴스 포인터 -> 우리가 onCompleted에 넣은 래퍼 델리게이트 포인터.
        // PlayerBase.Play마다 비운다(UpdateCustomChartPlayState).
        private static readonly Dictionary<IntPtr, IntPtr> WrappedPatternLoaders = new Dictionary<IntPtr, IntPtr>();

        // 우리가 만든 래퍼 델리게이트 포인터 -> 약참조(관리 래퍼).
        // 현재 진행 중인 플레이의 래퍼만 _activePatternLoaderWrapper로 강참조해 Play 씬 종료 시
        // 이전 origAction/StargazerPlayer 그래프가 GC되도록 하고, 재사용 로더 중복 래핑은 약참조로 걸러낸다.
        private static readonly Dictionary<IntPtr, WeakReference<object>> OwnPatternLoaderWrappers =
            new Dictionary<IntPtr, WeakReference<object>>();
        private static object? _activePatternLoaderWrapper;
        private const int OwnPatternLoaderWrappersLimit = 64;
        private static PropertyInfo? _patternLoaderOnCompletedProperty;
        private static FieldInfo? _patternLoaderOnCompletedField;
        private static Type? _patternLoaderOnCompletedOwner;

        private static bool IsPatternActionType(Type candidateType)
        {
            Type expectedType = typeof(Il2CppSystem.Action<Il2CppMikazuki.Pattern>);
            return candidateType == expectedType || MatchesShortTypeName(candidateType, "Action<Pattern>", matchGenericArgs: true);
        }

        private static void ResolvePatternLoaderOnCompletedMember(Type loaderType)
        {
            if (_patternLoaderOnCompletedOwner == loaderType)
            {
                return;
            }

            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            PropertyInfo? prop = null;
            try
            {
                PropertyInfo? found = loaderType.GetProperty("onCompleted", Flags);
                if (found is not null && found.CanRead && found.CanWrite
                    && PatchResolutionLogic.SafeGetIndexParameters(found) is { Length: 0 }
                    && IsPatternActionType(found.PropertyType))
                {
                    prop = found;
                }
            }
            catch
            {
            }

            FieldInfo? field = null;
            if (prop is null)
            {
                try
                {
                    FieldInfo? found = loaderType.GetField("onCompleted", Flags);
                    if (found is not null && !found.IsInitOnly && IsPatternActionType(found.FieldType))
                    {
                        field = found;
                    }
                }
                catch
                {
                }
            }

            // 업데이트로 onCompleted 이름이 바뀐 경우 타입(Action<Pattern>)으로 유일 멤버를 찾는다.
            if (prop is null && field is null)
            {
                PropertyInfo? singleProp = FindSinglePatternActionProperty(loaderType, Flags);
                if (singleProp is not null)
                {
                    prop = singleProp;
                    if (LogOnce($"dualwrapper.resolve.{loaderType.FullName}"))
                    {
                        MelonLogger.Warning($"[HookPatch][resolve] {loaderType.FullName}.onCompleted 대신 타입 일치 프로퍼티 '{prop.Name}' 로 연결합니다.");
                    }
                }
                else
                {
                    FieldInfo? singleField = FindSinglePatternActionField(loaderType, Flags);
                    if (singleField is not null)
                    {
                        field = singleField;
                        if (LogOnce($"dualwrapper.resolve.{loaderType.FullName}"))
                        {
                            MelonLogger.Warning($"[HookPatch][resolve] {loaderType.FullName}.onCompleted 대신 타입 일치 필드 '{field.Name}' 로 연결합니다.");
                        }
                    }
                }
            }

            _patternLoaderOnCompletedProperty = prop;
            _patternLoaderOnCompletedField = field;
            _patternLoaderOnCompletedOwner = loaderType;
        }

        private static PropertyInfo? FindSinglePatternActionProperty(Type loaderType, BindingFlags flags)
        {
            PropertyInfo[] props = PatchResolutionLogic.SafeGetProperties(loaderType, flags);
            PropertyInfo? single = null;
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo p = props[i];
                if (!p.CanRead || !p.CanWrite || PatchResolutionLogic.SafeGetIndexParameters(p) is not { Length: 0 }
                    || IsCompilerBackingMember(p.Name) || !IsPatternActionType(p.PropertyType))
                {
                    continue;
                }

                if (single is not null)
                {
                    return null;
                }

                single = p;
            }

            return single;
        }

        private static FieldInfo? FindSinglePatternActionField(Type loaderType, BindingFlags flags)
        {
            FieldInfo[] fields = PatchResolutionLogic.SafeGetFields(loaderType, flags);
            FieldInfo? single = null;
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.IsInitOnly || IsCompilerBackingMember(f.Name) || !IsPatternActionType(f.FieldType))
                {
                    continue;
                }

                if (single is not null)
                {
                    return null;
                }

                single = f;
            }

            return single;
        }

        public const string BmsInjectPathFeature = "BMS 채보 주입 경로";
        private static bool _bmsInjectPathReported;

        // 시작 시 1회: BMS 채보 주입의 두 경로가 살아 있는지 [Health]에 남긴다.
        //  1차 = 람다(_Load_b__5_0) Postfix가 실제로 걸렸는가, 2차 = Load Prefix가 걸렸고 onCompleted(또는 타입 일치 멤버)를 찾을 수 있는가.
        // 예전엔 둘 다 끊겨도 커스텀 곡을 실제로 플레이해야 "[NoteProbe]/[BmsInject]가 안 찍힌다"로만 알 수 있었다.
        // 둘 중 하나만 살아 있어도 주입은 동작한다(일부 = 업데이트로 한쪽이 어긋났다는 신호).
        private static void ReportBmsInjectPathHealth()
        {
            if (_bmsInjectPathReported)
            {
                return;
            }

            _bmsInjectPathReported = true;
            try
            {
                bool lambdaHooked = false;
                bool loadHooked = false;
                Type? resolvedLoaderType = null;
                lock (ResolvedTargetLock)
                {
                    foreach (KeyValuePair<MethodBase, string> pair in ResolvedTargetLogicalNames)
                    {
                        string logicalName = pair.Value;
                        lambdaHooked |= string.Equals(logicalName, PatternLoaderTypeName + "." + PatternLoaderLambdaName, StringComparison.Ordinal);
                        if (string.Equals(logicalName, PatternLoaderTypeName + ".Load", StringComparison.Ordinal))
                        {
                            loadHooked = true;
                            resolvedLoaderType ??= pair.Key.DeclaringType;
                        }
                    }
                }

                bool wrapperAvailable = false;
                if (loadHooked && (resolvedLoaderType ?? ResolveGameType(PatternLoaderTypeName)) is { } loaderType)
                {
                    ResolvePatternLoaderOnCompletedMember(loaderType);
                    wrapperAvailable = _patternLoaderOnCompletedProperty is not null || _patternLoaderOnCompletedField is not null;
                }

                string note = $"1차 람다 {(lambdaHooked ? "연결" : "끊김")}, 2차 onCompleted 래퍼 {(wrapperAvailable ? "가능" : "불가")}";
                HookHealth.Report(BmsInjectPathFeature, (lambdaHooked ? 1 : 0) + (wrapperAvailable ? 1 : 0), 2, note);
            }
            catch (Exception ex)
            {
                HookHealth.Report(BmsInjectPathFeature, 0, 2, $"점검 실패: {ex.GetType().Name}");
            }
        }

        private static void TryWrapPatternLoaderOnCompleted(object? instance)
        {
            object? aliveInstance = UnwrapAliveIl2Cpp(instance);
            if (!IsCustomChartPlayActive || aliveInstance is null)
            {
                return;
            }
            instance = aliveInstance;

            try
            {
                Type loaderType = instance.GetType();
                ResolvePatternLoaderOnCompletedMember(loaderType);

                if (_patternLoaderOnCompletedProperty is null && _patternLoaderOnCompletedField is null)
                {
                    if (LogOnce("dualwrapper.no-oncompleted"))
                    {
                        MelonLogger.Warning($"[DualWrapper] {loaderType.FullName}.onCompleted 를 찾지 못해 2차 경로를 설치하지 못했습니다.");
                    }
                    return;
                }

                object? rawAction = _patternLoaderOnCompletedProperty is not null
                    ? _patternLoaderOnCompletedProperty.GetValue(instance)
                    : _patternLoaderOnCompletedField!.GetValue(instance);

                Il2CppSystem.Action<Il2CppMikazuki.Pattern>? origAction = rawAction as Il2CppSystem.Action<Il2CppMikazuki.Pattern>
                    ?? (rawAction as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)?.TryCast<Il2CppSystem.Action<Il2CppMikazuki.Pattern>>();
                if (origAction is null || origAction.Pointer == IntPtr.Zero)
                {
                    if (rawAction is not null && LogOnce($"dualwrapper.badtype.{rawAction.GetType().FullName}"))
                    {
                        MelonLogger.Warning($"[DualWrapper] onCompleted 값이 Action<Pattern>이 아닙니다({rawAction.GetType().FullName}).");
                    }
                    return;
                }

                IntPtr loaderPtr = TryGetIl2CppPointer(instance);
                if (loaderPtr != IntPtr.Zero
                    && WrappedPatternLoaders.TryGetValue(loaderPtr, out IntPtr wrapperPtr)
                    && wrapperPtr == origAction.Pointer)
                {
                    return;
                }

                // 지난 플레이에서 설치한 우리 래퍼가 살아있으면 다시 감싸지 않는다(겹겹이 쌓임 방지).
                // 단, ResetPlaySessionState에서 _activePatternLoaderWrapper가 비워지므로 비동기 로드 중 GC되지 않도록 다시 강참조한다.
                if (origAction.Pointer != IntPtr.Zero
                    && OwnPatternLoaderWrappers.TryGetValue(origAction.Pointer, out WeakReference<object>? weakRef)
                    && weakRef.TryGetTarget(out object? existingWrapper))
                {
                    _activePatternLoaderWrapper = existingWrapper;
                    if (loaderPtr != IntPtr.Zero)
                    {
                        WrappedPatternLoaders[loaderPtr] = origAction.Pointer;
                    }
                    return;
                }

                Action<Il2CppMikazuki.Pattern> managedDelegate = pattern =>
                {
                    try
                    {
                        if (pattern != null && IsCustomChartPlayActive)
                        {
                            ProbeNoteArrayMembers(pattern, PatternLoaderDualWrapperProbeSource);
                        }
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[DualWrapper] Exception in pattern probe: {FormatExceptionMessage(ex)}");
                    }

                    origAction.Invoke(pattern!);
                };

                Il2CppSystem.Action<Il2CppMikazuki.Pattern> wrapper = managedDelegate;
                if (_patternLoaderOnCompletedProperty is not null)
                {
                    _patternLoaderOnCompletedProperty.SetValue(instance, wrapper);
                }
                else
                {
                    _patternLoaderOnCompletedField!.SetValue(instance, wrapper);
                }

                _activePatternLoaderWrapper = wrapper;

                if (loaderPtr != IntPtr.Zero)
                {
                    WrappedPatternLoaders[loaderPtr] = wrapper.Pointer;
                }

                if (wrapper.Pointer != IntPtr.Zero)
                {
                    if (OwnPatternLoaderWrappers.Count >= OwnPatternLoaderWrappersLimit)
                    {
                        PruneDeadPatternLoaderWrappers();
                        if (OwnPatternLoaderWrappers.Count >= OwnPatternLoaderWrappersLimit)
                        {
                            OwnPatternLoaderWrappers.Clear();
                        }
                    }

                    OwnPatternLoaderWrappers[wrapper.Pointer] = new WeakReference<object>(wrapper);
                }

                if (LogOnce("dualwrapper.installed"))
                {
                    MelonLogger.Msg("[DualWrapper] INNER_PatternLoader.onCompleted 이중래퍼(Dual-Wrapper) 설치 완료 (이후 설치는 로그 생략)");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[DualWrapper] 이중래퍼 설치 실패: {FormatExceptionMessage(ex)}");
            }
        }

        private static void PruneDeadPatternLoaderWrappers()
        {
            List<IntPtr>? dead = null;
            foreach (KeyValuePair<IntPtr, WeakReference<object>> pair in OwnPatternLoaderWrappers)
            {
                if (!pair.Value.TryGetTarget(out _))
                {
                    (dead ??= new List<IntPtr>()).Add(pair.Key);
                }
            }

            if (dead is null)
            {
                return;
            }

            for (int i = 0; i < dead.Count; i++)
            {
                OwnPatternLoaderWrappers.Remove(dead[i]);
            }
        }
    }
}
