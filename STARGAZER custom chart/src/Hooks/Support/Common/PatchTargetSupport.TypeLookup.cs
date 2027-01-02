using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // ─────────────────────────────────────────────────────────────────────────────
        // 타입 해석 (캐시 + 네임스페이스 변경 대비 폴백)
        // ─────────────────────────────────────────────────────────────────────────────

        private static readonly object TypeLookupLock = new object();
        private static readonly Dictionary<string, Type> TypeLookupCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static Dictionary<string, List<Type>>? _shortTypeNameIndex;
        private static int _shortTypeNameIndexAssemblyCount = -1;

        private static readonly string[] NonGameAssemblyPrefixes =
        {
            "System", "Microsoft", "mscorlib", "netstandard", "MelonLoader", "0Harmony", "Harmony",
            "Il2CppInterop", "Il2Cppmscorlib", "Il2CppSystem", "Il2CppUnity", "Il2CppTMPro",
            "Il2CppNewtonsoft", "Il2CppDOTween", "Il2CppTextMeshPro",
            "Mono.", "UnityEngine", "Unity.",
            "AssetRipper", "Iced", "Tomlet", "WebSocket", "bHaptics", "STARGAZER custom chart",
        };

        // 정확한 FullName으로 먼저 찾고, 없으면 "외부타입+중첩타입" 꼴의 짧은 이름이 게임 어셈블리 안에서
        // 유일할 때만 그 타입을 쓴다(인터롭 재생성으로 네임스페이스 접두사가 바뀌는 업데이트 대비).
        // 찾은 결과만 캐시한다 — 못 찾은 이름을 캐시하면 늦게 로드되는 어셈블리를 영영 못 본다.
        internal static Type? ResolveGameType(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return null;
            }

            lock (TypeLookupLock)
            {
                if (TypeLookupCache.TryGetValue(fullName, out Type? cached))
                {
                    return cached;
                }
            }

            Type? found = null;
            Assembly[] loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (Assembly assembly in loadedAssemblies)
            {
                if (assembly.IsDynamic)
                {
                    continue;
                }

                try
                {
                    found = assembly.GetType(fullName, false);
                }
                catch
                {
                    found = null;
                }

                if (found is not null)
                {
                    break;
                }
            }

            if (found is null)
            {
                found = ResolveGameTypeByShortName(fullName, loadedAssemblies);
            }

            if (found is not null)
            {
                lock (TypeLookupLock)
                {
                    TypeLookupCache[fullName] = found;
                }
            }

            return found;
        }

        private static string GetShortTypeKey(string fullName) => PatchResolutionLogic.GetShortTypeKey(fullName);

        private static Type? ResolveGameTypeByShortName(string fullName, Assembly[] loadedAssemblies)
        {
            string shortKey = GetShortTypeKey(fullName);
            Dictionary<string, List<Type>> index = GetGameTypeIndex(loadedAssemblies);

            if (!index.TryGetValue(shortKey, out List<Type>? matches) || matches.Count == 0)
            {
                return null;
            }

            if (matches.Count > 1)
            {
                var matchNames = new List<string>(matches.Count);
                for (int i = 0; i < matches.Count; i++)
                {
                    matchNames.Add(matches[i].FullName ?? string.Empty);
                }
                int affinity = PatchResolutionLogic.PickByNamespaceAffinity(fullName, matchNames);
                if (affinity >= 0)
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {fullName} → {matches[affinity].FullName} (짧은 이름 후보 {matches.Count}개 중 네임스페이스 꼬리가 유일하게 가장 많이 일치해 대체 해석)");
                    return matches[affinity];
                }

                if (LogOnce($"type.ambiguous.{fullName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {fullName} 정확한 이름이 없고, 짧은 이름 '{shortKey}' 후보가 {matches.Count}개라 모호해서 쓰지 않습니다: {JoinTypeFullNames(matches)}");
                }

                return null;
            }

            MelonLogger.Warning($"[HookPatch][resolve] {fullName} → {matches[0].FullName} (네임스페이스 변경으로 판단해 짧은 이름으로 대체 해석)");
            return matches[0];
        }

        // 게임 어셈블리 타입의 짧은 이름 색인. 로드된 어셈블리 수가 바뀌면(지연 로드) 락 밖에서 새 색인을 만들어 atomic swap 한다.
        // 반환된 사전은 교체만 되고 수정되지 않으므로 락 밖에서 읽어도 안전하다.
        private static Dictionary<string, List<Type>> GetGameTypeIndex(Assembly[]? loadedAssemblies = null)
        {
            loadedAssemblies ??= AppDomain.CurrentDomain.GetAssemblies();
            lock (TypeLookupLock)
            {
                if (_shortTypeNameIndex is not null && _shortTypeNameIndexAssemblyCount == loadedAssemblies.Length)
                {
                    return _shortTypeNameIndex;
                }
            }

            Dictionary<string, List<Type>> built = BuildShortTypeNameIndex(loadedAssemblies);
            lock (TypeLookupLock)
            {
                if (_shortTypeNameIndex is null || _shortTypeNameIndexAssemblyCount != loadedAssemblies.Length)
                {
                    _shortTypeNameIndex = built;
                    _shortTypeNameIndexAssemblyCount = loadedAssemblies.Length;
                }

                return _shortTypeNameIndex;
            }
        }

        private static Dictionary<string, List<Type>> BuildShortTypeNameIndex(Assembly[] assemblies)
        {
            var index = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
            foreach (Assembly assembly in assemblies)
            {
                if (assembly.IsDynamic || IsNonGameAssembly(assembly))
                {
                    continue;
                }

                Type?[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch
                {
                    continue;
                }

                foreach (Type? type in types)
                {
                    if (type?.FullName is null)
                    {
                        continue;
                    }

                    string key = GetShortTypeKey(type.FullName);
                    if (!index.TryGetValue(key, out List<Type>? list))
                    {
                        list = new List<Type>(1);
                        index[key] = list;
                    }

                    list.Add(type);
                }
            }

            return index;
        }

        private static bool IsNonGameAssembly(Assembly assembly)
        {
            string name = assembly.GetName().Name ?? string.Empty;
            foreach (string prefix in NonGameAssemblyPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
