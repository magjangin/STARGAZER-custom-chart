using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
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
            TryResolvePatternActionMemberByName(loaderType, Flags, out PropertyInfo? prop, out FieldInfo? field);

            // 업데이트로 onCompleted 이름이 바뀐 경우 타입(Action<Pattern>)으로 유일 멤버를 찾는다.
            if (prop is null && field is null)
            {
                TryResolvePatternActionMemberByType(loaderType, Flags, out prop, out field);
            }

            _patternLoaderOnCompletedProperty = prop;
            _patternLoaderOnCompletedField = field;
            _patternLoaderOnCompletedOwner = loaderType;
        }

        private static void TryResolvePatternActionMemberByName(Type loaderType, BindingFlags flags, out PropertyInfo? prop, out FieldInfo? field)
        {
            prop = null;
            field = null;
            try
            {
                PropertyInfo? found = loaderType.GetProperty("onCompleted", flags);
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

            if (prop is not null)
            {
                return;
            }

            try
            {
                FieldInfo? found = loaderType.GetField("onCompleted", flags);
                if (found is not null && !found.IsInitOnly && !found.IsLiteral && IsPatternActionType(found.FieldType))
                {
                    field = found;
                }
            }
            catch
            {
            }
        }

        private static void TryResolvePatternActionMemberByType(Type loaderType, BindingFlags flags, out PropertyInfo? prop, out FieldInfo? field)
        {
            prop = null;
            field = null;
            PropertyInfo? singleProp = FindSinglePatternActionProperty(loaderType, flags);
            if (singleProp is not null)
            {
                prop = singleProp;
                if (LogOnce($"dualwrapper.resolve.{loaderType.FullName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {loaderType.FullName}.onCompleted 대신 타입 일치 프로퍼티 '{prop.Name}' 로 연결합니다.");
                }
                return;
            }

            FieldInfo? singleField = FindSinglePatternActionField(loaderType, flags);
            if (singleField is not null)
            {
                field = singleField;
                if (LogOnce($"dualwrapper.resolve.{loaderType.FullName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {loaderType.FullName}.onCompleted 대신 타입 일치 필드 '{field.Name}' 로 연결합니다.");
                }
            }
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
                if (f.IsInitOnly || f.IsLiteral || IsCompilerBackingMember(f.Name) || !IsPatternActionType(f.FieldType))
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
            object? loader = UnwrapAliveIl2Cpp(instance);
            if (!IsCustomChartPlayActive || loader is null)
            {
                return;
            }

            try
            {
                Il2CppSystem.Action<Il2CppMikazuki.Pattern>? origAction = ReadPatternLoaderOnCompleted(loader);
                if (origAction is null)
                {
                    return;
                }

                IntPtr loaderPtr = TryGetIl2CppPointer(loader);
                if (IsAlreadyWrapped(loaderPtr, origAction.Pointer))
                {
                    return;
                }

                Il2CppSystem.Action<Il2CppMikazuki.Pattern> wrapper = CreatePatternLoaderWrapper(origAction);
                if (_patternLoaderOnCompletedProperty is not null)
                {
                    _patternLoaderOnCompletedProperty.SetValue(loader, wrapper);
                }
                else
                {
                    _patternLoaderOnCompletedField!.SetValue(loader, wrapper);
                }

                RememberPatternLoaderWrapper(loaderPtr, wrapper);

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

        // 로더에 걸린 원래 콜백을 읽는다. 멤버가 없거나 형식이 다르면 까닭을 한 번만 남기고 null.
        private static Il2CppSystem.Action<Il2CppMikazuki.Pattern>? ReadPatternLoaderOnCompleted(object loader)
        {
            Type loaderType = loader.GetType();
            ResolvePatternLoaderOnCompletedMember(loaderType);
            if (_patternLoaderOnCompletedProperty is null && _patternLoaderOnCompletedField is null)
            {
                if (LogOnce("dualwrapper.no-oncompleted"))
                {
                    MelonLogger.Warning($"[DualWrapper] {loaderType.FullName}.onCompleted 를 찾지 못해 2차 경로를 설치하지 못했습니다.");
                }

                return null;
            }

            object? rawAction = _patternLoaderOnCompletedProperty is not null
                ? _patternLoaderOnCompletedProperty.GetValue(loader)
                : _patternLoaderOnCompletedField!.GetValue(loader);

            object? aliveAction = UnwrapAliveIl2Cpp(rawAction);
            Il2CppSystem.Action<Il2CppMikazuki.Pattern>? origAction = aliveAction as Il2CppSystem.Action<Il2CppMikazuki.Pattern>
                ?? (aliveAction as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)?.TryCast<Il2CppSystem.Action<Il2CppMikazuki.Pattern>>();
            if (origAction is not null && origAction.Pointer != IntPtr.Zero)
            {
                return origAction;
            }

            if (rawAction is not null && LogOnce($"dualwrapper.badtype.{rawAction.GetType().FullName}"))
            {
                MelonLogger.Warning($"[DualWrapper] onCompleted 값이 Action<Pattern>이 아닙니다({rawAction.GetType().FullName}).");
            }

            return null;
        }

        private static bool IsAlreadyWrapped(IntPtr loaderPtr, IntPtr callbackPtr)
        {
            if (loaderPtr != IntPtr.Zero
                && WrappedPatternLoaders.TryGetValue(loaderPtr, out IntPtr wrapperPtr)
                && wrapperPtr == callbackPtr)
            {
                return true;
            }

            // 지난 플레이에서 설치한 우리 래퍼가 살아있으면 다시 감싸지 않는다(겹겹이 쌓임 방지).
            // 단, ResetPlaySessionState에서 _activePatternLoaderWrapper가 비워지므로 비동기 로드 중 GC되지 않도록 다시 강참조한다.
            if (!OwnPatternLoaderWrappers.TryGetValue(callbackPtr, out WeakReference<object>? weakRef)
                || !weakRef.TryGetTarget(out object? existingWrapper))
            {
                return false;
            }

            _activePatternLoaderWrapper = existingWrapper;
            if (loaderPtr != IntPtr.Zero)
            {
                WrappedPatternLoaders[loaderPtr] = callbackPtr;
            }

            return true;
        }

        private static Il2CppSystem.Action<Il2CppMikazuki.Pattern> CreatePatternLoaderWrapper(
            Il2CppSystem.Action<Il2CppMikazuki.Pattern> origAction)
        {
            Action<Il2CppMikazuki.Pattern> managedDelegate = pattern =>
            {
                try
                {
                    if (pattern != null && pattern.Pointer != IntPtr.Zero && IsCustomChartPlayActive)
                    {
                        ProbeNoteArrayMembers(pattern, PatternLoaderDualWrapperProbeSource);
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[DualWrapper] Exception in pattern probe: {FormatExceptionMessage(ex)}");
                }

                if (origAction.Pointer != IntPtr.Zero)
                {
                    origAction.Invoke(pattern!);
                }
            };

            return managedDelegate;
        }

        private static void RememberPatternLoaderWrapper(IntPtr loaderPtr, Il2CppSystem.Action<Il2CppMikazuki.Pattern> wrapper)
        {
            _activePatternLoaderWrapper = wrapper;
            if (loaderPtr != IntPtr.Zero)
            {
                WrappedPatternLoaders[loaderPtr] = wrapper.Pointer;
            }

            if (wrapper.Pointer == IntPtr.Zero)
            {
                return;
            }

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
