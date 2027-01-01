using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static readonly HashSet<string> FocusedTrackViewerHookMethodNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "SetTrack", "Refresh", "FetchJacketImage", "LoadPreviewBGM",
        };

        // 게임 원본의 오타(LevelSelector.FetchJacektImage)가 이 타입에도 있을 수 있고, 수정/되돌림될 수도 있어
        // 같은 역할의 철자 변형을 하나로 취급한다(키 = 기대 이름, 값 = 허용하는 대체 이름).
        private static readonly Dictionary<string, string[]> FocusedTrackViewerAlternateNames = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["SetTrack"] = new[] { "SetFocusedTrack", "BindTrack" },
            ["Refresh"] = new[] { "UpdateView", "RefreshView" },
            ["FetchJacketImage"] = new[] { "FetchJacektImage", "SetJacketImage", "UpdateJacketImage" },
            ["LoadPreviewBGM"] = new[] { "LoadPreviewClip", "LoadPreviewBgm", "PlayPreviewBGM" },
        };

        private static readonly MethodInfo? FocusedTrackViewerPostfixMethod =
            typeof(StargazerCustomChartMod).GetMethod(nameof(FocusedTrackViewerPostfix), BindingFlags.Static | BindingFlags.NonPublic);

        // 이미 패치된 메서드((Module, MetadataToken))와 충족된 논리 역할 이름, 그리고 동일 프레임 스킵 허용 여부.
        private static readonly HashSet<(Module Module, int Token)> PatchedFocusedTrackViewerTokenKeys = new HashSet<(Module, int)>();
        private static readonly HashSet<MethodBase> PatchedFocusedTrackViewerMethods = new HashSet<MethodBase>();
        private static readonly HashSet<string> PatchedFocusedTrackViewerRoles = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<MethodBase, bool> FocusedMethodAllowsSameFrameSkip = new Dictionary<MethodBase, bool>();
        private static readonly Dictionary<(Module Module, int Token), bool> FocusedTokenAllowsSameFrameSkip = new Dictionary<(Module, int), bool>();
        private static int _focusedViewerLastScanAssemblyCount = -1;

        [ThreadStatic]
        private static bool _isProbingFocusedTrackViewer;

        private void TryApplyFocusedTrackViewerPatches()
        {
            if (PatchedFocusedTrackViewerRoles.Count >= FocusedTrackViewerHookMethodNames.Count)
            {
                return;
            }

            int currentAssemblyCount = AppDomain.CurrentDomain.GetAssemblies().Length;
            if (_focusedViewerLastScanAssemblyCount == currentAssemblyCount)
            {
                return;
            }
            _focusedViewerLastScanAssemblyCount = currentAssemblyCount;

            try
            {
                Type? type = ResolveGameType("Il2CppStargazer.Travel.FocusedTrackViewer");
                if (type is null)
                {
                    HookHealth.Report("선택 화면 난이도(FocusedTrackViewer)", 0, FocusedTrackViewerHookMethodNames.Count, "타입 미발견");
                    if (LogOnce("FocusedTrackViewerProbe.TypeMissing"))
                    {
                        LoggerInstance.Warning("[FocusedTrackViewerProbe] 로드된 어셈블리에서 Il2CppStargazer.Travel.FocusedTrackViewer 타입을 찾지 못했습니다.");
                    }
                    return;
                }

                if (FocusedTrackViewerPostfixMethod is null)
                {
                    return;
                }

                List<MethodInfo> declaredMethods = FilterFocusedTrackViewerMethods(
                    PatchResolutionLogic.SafeGetMethods(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));

                int newlyPatched = 0;
                var postfixHarmony = new HarmonyMethod(FocusedTrackViewerPostfixMethod);
                foreach (string expectedRole in FocusedTrackViewerHookMethodNames)
                {
                    newlyPatched += PatchFocusedTrackViewerRole(declaredMethods, expectedRole, postfixHarmony);
                }

                HookHealth.Report("선택 화면 난이도(FocusedTrackViewer)", PatchedFocusedTrackViewerRoles.Count, FocusedTrackViewerHookMethodNames.Count);
                if (newlyPatched > 0)
                {
                    LoggerInstance.Msg($"[FocusedTrackViewerProbe] Successfully patched {PatchedFocusedTrackViewerRoles.Count}/{FocusedTrackViewerHookMethodNames.Count} roles ({PatchedFocusedTrackViewerMethods.Count} methods, postfix only).");
                }
                else if (PatchedFocusedTrackViewerRoles.Count == 0 && LogOnce("FocusedTrackViewerProbe.NoneApplied"))
                {
                    LoggerInstance.Warning("[FocusedTrackViewerProbe] 패치된 메서드가 없습니다. 다음 씬 로드에서 다시 시도합니다.");
                }
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"[FocusedTrackViewerProbe] 패치를 적용하지 못했습니다: {ex.GetType().Name}: {ex.Message}");
            }
        }

        // 역할 하나(예: FetchJacketImage)에 해당하는 메서드를 모두 찾아 건다. 새로 건 개수를 돌려준다.
        private int PatchFocusedTrackViewerRole(List<MethodInfo> declaredMethods, string expectedRole, HarmonyMethod postfixHarmony)
        {
            List<MethodInfo> exactMatches = FilterMethodsByName(declaredMethods, expectedRole);
            List<MethodInfo> roleMatches = exactMatches.Count > 0
                ? exactMatches
                : FindAlternateMatchesInPriorityOrder(declaredMethods, expectedRole);

            if (roleMatches.Count == 0)
            {
                if (LogOnce($"FocusedTrackViewerProbe.Missing.{expectedRole}"))
                {
                    LoggerInstance.Warning($"[FocusedTrackViewerProbe] {expectedRole} 메서드를 찾지 못했습니다(게임 업데이트로 이름이 바뀌었을 수 있음).");
                }
                return 0;
            }

            int newlyPatched = 0;
            bool roleAllowsSameFrameSkip = expectedRole is "FetchJacketImage" or "LoadPreviewBGM";
            for (int i = 0; i < roleMatches.Count; i++)
            {
                if (TryPatchFocusedTrackViewerMethod(roleMatches[i], expectedRole, roleAllowsSameFrameSkip, postfixHarmony))
                {
                    newlyPatched++;
                }
            }

            return newlyPatched;
        }

        private bool TryPatchFocusedTrackViewerMethod(
            MethodInfo method,
            string expectedRole,
            bool allowsSameFrameSkip,
            HarmonyMethod postfixHarmony)
        {
            (Module Module, int Token)? tokenKey = TryGetMethodTokenKey(method);
            if (PatchedFocusedTrackViewerMethods.Contains(method)
                || (tokenKey is { } knownKey && PatchedFocusedTrackViewerTokenKeys.Contains(knownKey)))
            {
                PatchedFocusedTrackViewerRoles.Add(expectedRole);
                return false;
            }

            if (!string.Equals(method.Name, expectedRole, StringComparison.Ordinal)
                && LogOnce($"FocusedTrackViewerProbe.Resolve.{expectedRole}.{method.Name}"))
            {
                LoggerInstance.Warning($"[HookPatch][resolve] FocusedTrackViewer.{expectedRole} 대신 대체 이름 '{method.Name}' 으로 연결합니다.");
            }

            try
            {
                RuntimeHarmonyInstance.Patch(method, postfix: postfixHarmony);
                PatchedFocusedTrackViewerMethods.Add(method);
                if (tokenKey is { } addedKey)
                {
                    PatchedFocusedTrackViewerTokenKeys.Add(addedKey);
                    FocusedTokenAllowsSameFrameSkip[addedKey] = allowsSameFrameSkip;
                }
                FocusedMethodAllowsSameFrameSkip[method] = allowsSameFrameSkip;
                PatchedFocusedTrackViewerRoles.Add(expectedRole);
                return true;
            }
            catch (Exception ex)
            {
                if (LogOnce($"FocusedTrackViewerProbe.PatchFail.{method.Name}"))
                {
                    LoggerInstance.Warning($"[FocusedTrackViewerProbe] {method.Name} 패치 실패: {ex.GetType().Name}: {ex.Message}");
                }

                return false;
            }
        }

        private static bool IsBaseUnityOrIl2CppType(Type? decl)
        {
            if (decl is null)
            {
                return true;
            }

            if (decl == typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)
                || decl == typeof(Il2CppSystem.Object))
            {
                return true;
            }

            string? ns = decl.Namespace;
            return ns is not null && ns.StartsWith("UnityEngine", StringComparison.Ordinal);
        }

        private static List<MethodInfo> FilterFocusedTrackViewerMethods(MethodInfo[] rawMethods)
        {
            var result = new List<MethodInfo>(rawMethods.Length);
            for (int i = 0; i < rawMethods.Length; i++)
            {
                MethodInfo m = rawMethods[i];
                if (!m.IsGenericMethod
                    && !m.IsGenericMethodDefinition
                    && !m.ContainsGenericParameters
                    && !m.IsAbstract
                    && m.DeclaringType != typeof(object)
                    && !IsBaseUnityOrIl2CppType(m.DeclaringType))
                {
                    result.Add(m);
                }
            }

            return result;
        }

        private static readonly List<MethodInfo> EmptyMethods = new List<MethodInfo>(0);

        private static List<MethodInfo> FilterMethodsByName(List<MethodInfo> methods, string methodName)
        {
            List<MethodInfo>? result = null;
            for (int i = 0; i < methods.Count; i++)
            {
                if (string.Equals(methods[i].Name, methodName, StringComparison.Ordinal))
                {
                    (result ??= new List<MethodInfo>(1)).Add(methods[i]);
                }
            }

            return result ?? EmptyMethods;
        }

        private static List<MethodInfo> FindAlternateMatchesInPriorityOrder(List<MethodInfo> declaredMethods, string expected)
        {
            if (FocusedTrackViewerAlternateNames.TryGetValue(expected, out string[]? alternates))
            {
                for (int i = 0; i < alternates.Length; i++)
                {
                    List<MethodInfo> hits = FilterMethodsByName(declaredMethods, alternates[i]);
                    if (hits.Count > 0)
                    {
                        return hits;
                    }
                }
            }

            return EmptyMethods;
        }

        private static void FocusedTrackViewerPostfix(MethodBase? __originalMethod, object? __instance)
        {
            if (_isProbingFocusedTrackViewer || UnwrapAliveIl2Cpp(__instance) is not { } aliveInstance)
            {
                return;
            }
            __instance = aliveInstance;

            _isProbingFocusedTrackViewer = true;
            try
            {
                bool allowSameFrameSkip = __originalMethod is not null
                    && (FocusedMethodAllowsSameFrameSkip.TryGetValue(__originalMethod, out bool cachedSkip)
                        ? cachedSkip
                        : (TryGetMethodTokenKey(__originalMethod) is { } tokenKey
                            && FocusedTokenAllowsSameFrameSkip.TryGetValue(tokenKey, out bool tokenSkip)
                            && tokenSkip));
                // 게임이 난이도 표시를 채운 뒤에 덮어쓴다(표시 전용 — 메타데이터는 건드리지 않는다).
                ApplyCustomLevelDisplayToFocusedViewer(__instance, allowSameFrameSkip);
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure($"[FocusedTrackViewer][POST] {__originalMethod?.Name ?? "?"} 예외", ex);
            }
            finally
            {
                _isProbingFocusedTrackViewer = false;
            }
        }
    }
}
