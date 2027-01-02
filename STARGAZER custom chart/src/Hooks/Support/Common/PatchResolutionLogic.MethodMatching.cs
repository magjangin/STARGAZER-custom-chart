using System;
using System.Collections.Generic;
using System.Reflection;

namespace STARGAZER_custom_chart
{
    internal static partial class PatchResolutionLogic
    {
        // 인자 하나짜리 생성자 중 argType 값을 받을 수 있는 것을 고른다(INNER_TrackData(metaData) 복제용).
        // 예전에는 "받을 수 있는 첫 번째"를 골라, 업데이트로 Il2CppSystem.Object 같은 더 넓은 타입을 받는 생성자가
        // 앞에 생기면 메타데이터가 아닌 다른 의미의 생성자를 부를 수 있었다. 정확히 같은 타입을 먼저 보고,
        // 없으면 받을 수 있는 것 중 가장 구체적인(다른 후보 모두에 대입 가능한) 매개변수 타입 하나를 고른다.
        // 가장 구체적인 후보가 여럿(서로 대입 불가)이면 모호하므로 null을 돌려준다.
        internal static ConstructorInfo? PickSingleArgumentConstructor(IEnumerable<ConstructorInfo> constructors, Type argType)
        {
            List<(ConstructorInfo Ctor, Type ParamType)>? assignable = null;
            foreach (ConstructorInfo candidate in constructors)
            {
                ParameterInfo[]? parameters = SafeGetParameters(candidate);
                if (parameters is not { Length: 1 })
                {
                    continue;
                }

                Type paramType = parameters[0].ParameterType;
                if (paramType == argType)
                {
                    return candidate;
                }

                if (paramType.IsAssignableFrom(argType))
                {
                    (assignable ??= new List<(ConstructorInfo, Type)>(2)).Add((candidate, paramType));
                }
            }

            if (assignable is null)
            {
                return null;
            }

            ConstructorInfo? best = null;
            foreach ((ConstructorInfo ctor, Type paramType) in assignable)
            {
                bool mostSpecific = true;
                foreach ((ConstructorInfo other, Type otherType) in assignable)
                {
                    if (!ReferenceEquals(other, ctor) && !otherType.IsAssignableFrom(paramType))
                    {
                        mostSpecific = false;
                        break;
                    }
                }

                if (mostSpecific)
                {
                    if (best is not null)
                    {
                        return null;
                    }

                    best = ctor;
                }
            }

            return best;
        }

        // -1 = 불일치. 파라미터마다 타입 이름이 정확히 같으면(제네릭 arity `1 제외) 2점, 포함만 하면 1점.
        // exactTypeNames면 포함 일치를 허용하지 않는다("Pattern"이 "PatternLoader"에 걸리지 않게).
        internal static int ScoreSignature(MethodInfo method, int expectedParamCount, string[] expectedTypeNames, bool exactTypeNames)
        {
            if (expectedTypeNames.Length > expectedParamCount)
            {
                return -1;
            }

            ParameterInfo[]? parameters = SafeGetParameters(method);
            if (parameters is null || parameters.Length != expectedParamCount)
            {
                return -1;
            }

            int score = 0;
            for (int i = 0; i < expectedTypeNames.Length && i < parameters.Length; i++)
            {
                string required = expectedTypeNames[i];
                Type paramType = parameters[i].ParameterType;
                if (paramType.IsByRef)
                {
                    paramType = paramType.GetElementType() ?? paramType;
                }
                string actual = StripGenericArity(paramType.Name);
                if (string.Equals(actual, required, StringComparison.OrdinalIgnoreCase))
                {
                    score += 2;
                }
                else if (!exactTypeNames && actual.IndexOf(required, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 1;
                }
                else
                {
                    return -1;
                }
            }

            return score;
        }

        internal static MethodInfo? PickBestBySignature(
            IEnumerable<MethodInfo> candidates,
            int expectedParamCount,
            string[] expectedTypeNames,
            bool exactTypeNames,
            Type? declaringType = null)
        {
            MethodInfo? best = null;
            int bestScore = -1;
            bool bestIsDeclared = false;
            foreach (MethodInfo method in candidates)
            {
                int score = ScoreSignature(method, expectedParamCount, expectedTypeNames, exactTypeNames);
                if (score < 0)
                {
                    continue;
                }

                bool isDeclared = declaringType is not null && method.DeclaringType == declaringType;
                if (score > bestScore || (score == bestScore && isDeclared && !bestIsDeclared))
                {
                    best = method;
                    bestScore = score;
                    bestIsDeclared = isDeclared;
                }
            }

            return best;
        }

        internal static (MethodInfo? Method, string? FallbackReason, bool WasAmbiguous, int CandidateCount) ResolveUnlockMethodCandidate(
            Type targetType,
            string methodName,
            Type expectedReturnType,
            int? preferredParamCount,
            string? expectedFirstParamShortName,
            params string[] alternateMethodNames)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo[] allMethods = SafeGetMethods(targetType, Flags);

            string? usedAlternate = null;
            List<MethodInfo> matches = FilterMethodsByNameAndReturn(allMethods, methodName, expectedReturnType);
            if (matches.Count == 0 && alternateMethodNames.Length > 0)
            {
                foreach (string altName in alternateMethodNames)
                {
                    matches = FilterMethodsByNameAndReturn(allMethods, altName, expectedReturnType);
                    if (matches.Count > 0)
                    {
                        usedAlternate = altName;
                        break;
                    }
                }
            }

            if (matches.Count == 0)
            {
                return (null, null, false, 0);
            }

            string? reason = usedAlternate is null ? null : $"대체 이름 '{usedAlternate}'";
            if (matches.Count == 1)
            {
                return (matches[0], reason, false, 1);
            }

            List<MethodInfo> pool = matches;
            if (preferredParamCount.HasValue)
            {
                int targetCount = preferredParamCount.Value;
                if (NarrowPool(ref pool, m => SafeGetParameterCount(m) == targetCount, out MethodInfo? single))
                {
                    return (single, reason, false, 1);
                }
            }

            if (NarrowPool(ref pool, m => m.DeclaringType == targetType, out MethodInfo? singleDeclared))
            {
                return (singleDeclared, reason, false, 1);
            }

            if (!string.IsNullOrEmpty(expectedFirstParamShortName))
            {
                if (NarrowPool(
                    ref pool,
                    m => SafeGetParameters(m) is { Length: > 0 } p
                        && MatchesTypeShortName(p[0].ParameterType, expectedFirstParamShortName, expectByRef: false),
                    out MethodInfo? singleTyped))
                {
                    return (singleTyped, reason, false, 1);
                }
            }

            return (null, reason, true, pool.Count);
        }

        private static bool NarrowPool(ref List<MethodInfo> pool, Func<MethodInfo, bool> predicate, out MethodInfo? single)
        {
            var filtered = new List<MethodInfo>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                if (predicate(pool[i]))
                {
                    filtered.Add(pool[i]);
                }
            }

            if (filtered.Count == 1)
            {
                single = filtered[0];
                return true;
            }

            if (filtered.Count > 1)
            {
                pool = filtered;
            }

            single = null;
            return false;
        }

        private static List<MethodInfo> FilterMethodsByNameAndReturn(MethodInfo[] allMethods, string methodName, Type expectedReturnType)
        {
            var matches = new List<MethodInfo>();
            for (int i = 0; i < allMethods.Length; i++)
            {
                MethodInfo candidate = allMethods[i];
                try
                {
                    if (!candidate.IsAbstract
                        && !candidate.IsGenericMethod
                        && string.Equals(candidate.Name, methodName, StringComparison.Ordinal)
                        && candidate.ReturnType == expectedReturnType)
                    {
                        matches.Add(candidate);
                    }
                }
                catch
                {
                    // 업데이트로 반환 형식이 깨진 인터롭 메서드 하나가 다른 정상 후보 탐색을 중단하지 않도록 건너뛴다.
                }
            }

            return matches;
        }

        /// <summary>
        /// 타입 이름이 통째로 바뀌어 FullName·짧은 이름 해석이 모두 실패했을 때 쓰는 마지막 폴백.
        /// 주어진 타입들에서 이름이 <paramref name="methodNames"/> 중 하나이고 파라미터 타입명이 정확히 같은
        /// "구체" 메서드를 모은다. 후보가 정확히 하나일 때만 Chosen을 돌려준다(모호하면 걸지 않음).
        /// <paramref name="isEligibleType"/>은 시그니처가 맞는 타입에만 호출된다(IL2CPP 인터페이스/추상 클래스 제외용 —
        /// Il2CppInterop은 IL2CPP 인터페이스를 일반 클래스로 생성하므로 Type.IsInterface로는 거를 수 없다).
        /// </summary>
        internal static (MethodInfo? Chosen, List<MethodInfo> Candidates) FindUniqueMethodAcrossTypes(
            IEnumerable<Type> types,
            IReadOnlyCollection<string> methodNames,
            int expectedParamCount,
            string[] expectedTypeNames,
            Func<Type, bool> isEligibleType)
        {
            var candidates = new List<MethodInfo>();
            foreach (Type type in types)
            {
                if (type.IsInterface || type.IsAbstract || type.IsGenericTypeDefinition)
                {
                    continue;
                }

                List<MethodInfo>? matches = CollectExactMatches(type, methodNames, expectedParamCount, expectedTypeNames);
                if (matches is not null && IsEligible(type, isEligibleType))
                {
                    candidates.AddRange(matches);
                }
            }

            return (candidates.Count == 1 ? candidates[0] : null, candidates);
        }

        private static List<MethodInfo>? CollectExactMatches(
            Type type, IReadOnlyCollection<string> methodNames, int expectedParamCount, string[] expectedTypeNames)
        {
            List<MethodInfo>? matches = null;
            foreach (MethodInfo method in SafeGetMethods(type, AllDeclaredMethods))
            {
                if (!method.IsAbstract && !method.IsGenericMethod && !method.IsGenericMethodDefinition && !method.ContainsGenericParameters
                    && ContainsOrdinal(methodNames, method.Name)
                    && ScoreSignature(method, expectedParamCount, expectedTypeNames, exactTypeNames: true) >= 0)
                {
                    (matches ??= new List<MethodInfo>()).Add(method);
                }
            }

            return matches;
        }

        // 확인하다 예외가 나는 타입은 걸 수 없는 타입으로 본다.
        private static bool IsEligible(Type type, Func<Type, bool> isEligibleType)
        {
            try
            {
                return isEligibleType(type);
            }
            catch
            {
                return false;
            }
        }

        private static bool ContainsOrdinal(IReadOnlyCollection<string> values, string target)
        {
            if (values is HashSet<string> set && ReferenceEquals(set.Comparer, StringComparer.Ordinal))
            {
                return set.Contains(target);
            }

            foreach (string value in values)
            {
                if (string.Equals(value, target, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        internal static (MethodInfo? Method, string? FallbackReason) ResolveMethodByShortSignature(
            Type targetType,
            BindingFlags flags,
            string[] exactNames,
            string preferredNameFragment,
            string expectedReturnTypeName,
            (string TypeName, bool IsByRef)[] expectedParams)
        {
            MethodInfo? bestExact = null;
            int bestExactIndex = int.MaxValue;
            var signatureMatches = new List<MethodInfo>();
            var fragmentMatches = new List<MethodInfo>();

            foreach (MethodInfo method in SafeGetMethods(targetType, flags))
            {
                if (!HasShortSignature(method, targetType, expectedReturnTypeName, expectedParams))
                {
                    continue;
                }

                int exactIndex = IndexOfName(exactNames, method.Name);
                if (exactIndex >= 0)
                {
                    if (exactIndex < bestExactIndex)
                    {
                        bestExact = method;
                        bestExactIndex = exactIndex;
                    }
                    continue;
                }

                signatureMatches.Add(method);
                if (!string.IsNullOrEmpty(preferredNameFragment)
                    && method.Name.IndexOf(preferredNameFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    fragmentMatches.Add(method);
                }
            }

            if (bestExact is not null)
            {
                string? reason = bestExactIndex > 0 ? $"대체 이름({bestExact.Name})" : null;
                return (bestExact, reason);
            }

            if (fragmentMatches.Count == 1)
            {
                return (fragmentMatches[0], "이름 조각+시그니처 유일");
            }

            if (signatureMatches.Count == 1)
            {
                return (signatureMatches[0], "시그니처 유일");
            }

            return (null, null);
        }

        private static bool HasShortSignature(
            MethodInfo method,
            Type targetType,
            string expectedReturnTypeName,
            (string TypeName, bool IsByRef)[] expectedParams)
        {
            try
            {
                if (method.DeclaringType != targetType || method.IsGenericMethod || method.IsAbstract
                    || !MatchesTypeShortName(method.ReturnType, expectedReturnTypeName, expectByRef: false))
                {
                    return false;
                }
            }
            catch
            {
                // 형식을 읽어 오지 못하는 메서드(깨진 참조)는 후보에서 뺀다.
                return false;
            }

            ParameterInfo[]? parameters = SafeGetParameters(method);
            if (parameters is null || parameters.Length != expectedParams.Length)
            {
                return false;
            }

            for (int i = 0; i < parameters.Length; i++)
            {
                if (!MatchesTypeShortName(parameters[i].ParameterType, expectedParams[i].TypeName, expectedParams[i].IsByRef))
                {
                    return false;
                }
            }

            return true;
        }

        private static int IndexOfName(string[] names, string name)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(name, names[i], StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
