using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // ─────────────────────────────────────────────────────────────────────────────
        // 메서드 해석
        //
        // 1단계: 이름 정확히 일치 + 파라미터 시그니처 점수 최고.
        // 2단계: 컴파일러 생성 람다(_Owner_b__N_M / <Owner>b__N_M)면 ResolveLambdaMethod.
        // 3단계: 이름 일치 + 파라미터 개수만 맞는 후보가 "유일"할 때만 경고와 함께 사용.
        //
        // 예전 구현은 람다 이름이 없으면 "b__ 또는 Load를 포함한 아무 메서드"로 넓힌 뒤, 그래도 시그니처가
        // 안 맞으면 파라미터 개수만 같은 첫 후보를 돌려줬다. INNER_PatternLoader에서는 그 첫 후보가
        // Load(TravelArgs)라, 람다 이름만 바뀌어도 Load가 람다 자리에 이중으로 걸릴 수 있었다.
        // ─────────────────────────────────────────────────────────────────────────────

        private static MethodInfo? ResolveTargetMethod(PatchSpec spec)
        {
            MethodInfo? resolved = ResolveTargetMethodInType(spec);
            if (resolved is null && spec.AllowTypeScanFallback)
            {
                resolved = ResolveTargetMethodByTypeScan(spec);
            }

            return resolved;
        }

        // 4단계(옵트인, PatchSpec.WithTypeScanFallback): 대상 타입 이름이 통째로 바뀐 경우.
        // 게임 어셈블리 전체에서 이름(대체 이름 포함) + 파라미터 타입명 정확 일치 + IL2CPP 구체 클래스인 메서드가
        // 유일할 때만 쓴다. 타입 전체를 훑으므로 해석 실패 시 한 번만 도는 경로이며, 핵심 기능에만 켠다.
        private static MethodInfo? ResolveTargetMethodByTypeScan(PatchSpec spec)
        {
            var names = new HashSet<string>(StringComparer.Ordinal) { spec.MethodName };
            names.UnionWith(spec.AlternateMethodNames);

            var (chosen, candidates) = PatchResolutionLogic.FindUniqueMethodAcrossTypes(
                EnumerateAllGameTypes(),
                names,
                spec.ParameterCount,
                spec.ParameterTypeNameContains,
                IsConcreteIl2CppClass);

            if (chosen is not null)
            {
                MelonLogger.Warning($"[HookPatch][resolve] {spec.LogicalName} 의 타입을 찾지 못해 게임 전체 시그니처 탐색으로 유일 후보 {DescribeMethod(chosen)} 에 연결합니다(타입 개명 의심 — dump로 확인 권장).");
            }
            else if (candidates.Count > 1)
            {
                MelonLogger.Warning($"[HookPatch][resolve] {spec.LogicalName} 시그니처 탐색 후보가 {candidates.Count}개라 모호해서 걸지 않습니다: {JoinMethodDescriptions(candidates)}");
            }

            return chosen;
        }

        private static IEnumerable<Type> EnumerateAllGameTypes()
        {
            foreach (List<Type> list in GetGameTypeIndex().Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    yield return list[i];
                }
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> ConcreteIl2CppClassCache =
            new System.Collections.Concurrent.ConcurrentDictionary<Type, bool>();

        // Il2CppInterop은 IL2CPP 인터페이스를 일반 클래스로 생성하므로(Type.IsInterface=false) 네이티브 클래스 플래그로 거른다.
        // 인터페이스/추상 메서드는 네이티브 구현이 없어 패치해도 아무 일도 하지 않거나 실패한다.
        // 클래스 포인터를 아직 못 얻었거나 예외가 난 답은 기억하지 않는다. 로딩 중 한 번의 실패가 실행 내내 굳어
        // 그 타입의 훅·트랙 복제가 끝까지 막히지 않게 하려는 것이다.
        private static bool IsConcreteIl2CppClass(Type type)
        {
            if (ConcreteIl2CppClassCache.TryGetValue(type, out bool cached))
            {
                return cached;
            }

            bool isFinal = TryDetermineConcreteIl2CppClass(type, out bool isConcrete);
            if (isFinal)
            {
                ConcreteIl2CppClassCache[type] = isConcrete;
            }

            return isConcrete;
        }

        // 반환값: 답이 확정이면 true(기억해도 됨), 일시적인 실패면 false.
        private static bool TryDetermineConcreteIl2CppClass(Type type, out bool isConcrete)
        {
            isConcrete = false;
            if (type.ContainsGenericParameters || type.IsGenericTypeDefinition || type.IsByRef || type.IsPointer
                || !typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).IsAssignableFrom(type))
            {
                return true;
            }

            try
            {
                Type store = typeof(Il2CppInterop.Runtime.Il2CppClassPointerStore<>).MakeGenericType(type);
                object? raw = store.GetField("NativeClassPtr", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
                    ?? store.GetProperty("NativeClassPtr", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                if (raw is not IntPtr classPtr || classPtr == IntPtr.Zero)
                {
                    return false;
                }

                isConcrete = !Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_interface(classPtr)
                    && !Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_abstract(classPtr);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static MethodInfo? ResolveTargetMethodInType(PatchSpec spec)
        {
            Type? type = ResolveGameType(spec.TypeName);
            if (type is null)
            {
                return null;
            }

            MethodInfo[] allMethods = GetAllMethods(type);

            MethodInfo? exact = PickBestByNameAndSignature(allMethods, spec.MethodName, spec, type);
            if (exact is not null)
            {
                return exact;
            }

            foreach (string alternateName in spec.AlternateMethodNames)
            {
                MethodInfo? alternate = PickBestByNameAndSignature(allMethods, alternateName, spec, type);
                if (alternate is not null)
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {spec.TypeName}.{spec.MethodName} 대신 대체 이름 {DescribeMethod(alternate)} 로 연결합니다.");
                    return alternate;
                }
            }

            if (PatchResolutionLogic.TryParseLambdaName(spec.MethodName, out string lambdaOwner))
            {
                return ResolveLambdaMethod(type, spec, lambdaOwner);
            }

            MethodInfo? sameNameSameArity = FindSingleMethodByNameAndArity(allMethods, spec.MethodName, spec.ParameterCount);
            if (sameNameSameArity is not null)
            {
                MelonLogger.Warning($"[HookPatch][resolve] {spec.TypeName}.{spec.MethodName} 파라미터 타입이 기대와 달라 개수만 맞는 유일 후보로 대체합니다: {DescribeMethod(sameNameSameArity)}");
                return sameNameSameArity;
            }

            foreach (string alternateName in spec.AlternateMethodNames)
            {
                MethodInfo? altSameArity = FindSingleMethodByNameAndArity(allMethods, alternateName, spec.ParameterCount);
                if (altSameArity is not null)
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {spec.TypeName}.{spec.MethodName} 대체 이름({alternateName}) 개수 일치 유일 후보로 연결합니다: {DescribeMethod(altSameArity)}");
                    return altSameArity;
                }
            }

            return null;
        }

        private static MethodInfo? PickBestByNameAndSignature(MethodInfo[] methods, string methodName, PatchSpec spec, Type declaringType)
        {
            List<MethodInfo>? matched = null;
            for (int i = 0; i < methods.Length; i++)
            {
                if (string.Equals(methods[i].Name, methodName, StringComparison.Ordinal))
                {
                    (matched ??= new List<MethodInfo>(2)).Add(methods[i]);
                }
            }

            if (matched is null)
            {
                return null;
            }

            return PatchResolutionLogic.PickBestBySignature(
                matched,
                spec.ParameterCount,
                spec.ParameterTypeNameContains,
                exactTypeNames: false,
                declaringType: declaringType);
        }

        private static MethodInfo? FindSingleMethodByNameAndArity(MethodInfo[] methods, string methodName, int parameterCount)
        {
            MethodInfo? single = null;
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (!string.Equals(m.Name, methodName, StringComparison.Ordinal) || SafeGetParameterCount(m) != parameterCount)
                {
                    continue;
                }

                if (single is not null)
                {
                    return null;
                }

                single = m;
            }

            return single;
        }

        private static int SafeGetParameterCount(MethodInfo method) => PatchResolutionLogic.SafeGetParameterCount(method);

        private static MethodInfo[] GetAllMethods(Type type)
        {
            MethodInfo[] raw = PatchResolutionLogic.SafeGetMethods(
                type,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var filtered = new List<MethodInfo>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                MethodInfo m = raw[i];
                if (!m.IsAbstract && !m.IsGenericMethod && !m.IsGenericMethodDefinition && !m.ContainsGenericParameters)
                {
                    filtered.Add(m);
                }
            }

            return filtered.ToArray();
        }

        private static MethodInfo? ResolveLambdaMethod(Type ownerType, PatchSpec spec, string lambdaOwner)
        {
            var (chosen, ambiguous) = PatchResolutionLogic.ResolveLambdaMethod(
                ownerType,
                lambdaOwner,
                spec.ParameterCount,
                spec.ParameterTypeNameContains);

            if (chosen is not null)
            {
                MelonLogger.Warning($"[HookPatch][resolve] 람다 {spec.TypeName}.{spec.MethodName} 이름이 바뀐 것으로 보고 {DescribeMethod(chosen)} 로 대체합니다.");
                return chosen;
            }

            if (ambiguous.Count > 1)
            {
                MelonLogger.Warning($"[HookPatch][resolve] 람다 {spec.TypeName}.{spec.MethodName} 후보가 {ambiguous.Count}개라 모호해서 걸지 않습니다(2차 Dual-Wrapper 경로가 대신 받습니다): {JoinMethodDescriptions(ambiguous)}");
            }

            return null;
        }

        private static string JoinTypeFullNames(IReadOnlyList<Type> types)
            => JoinWithSeparator(types, ", ", static t => t.FullName ?? t.Name);

        private static string JoinMethodDescriptions(IReadOnlyList<MethodInfo> methods)
            => JoinWithSeparator(methods, " | ", DescribeMethod);

        private static string JoinWithSeparator<T>(IReadOnlyList<T> items, string separator, Func<T, string> formatter)
        {
            if (items.Count == 0)
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(separator);
                }

                sb.Append(formatter(items[i]));
            }

            return sb.ToString();
        }

        private static string DescribeMethod(MethodInfo method) => PatchResolutionLogic.DescribeMethod(method);
    }
}
