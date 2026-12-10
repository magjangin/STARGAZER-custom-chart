using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// MelonLoader/Harmony 의존성 없이 타깃 타입·메서드·람다 해석 규칙만 담당하는 순수 리플렉션 유틸리티.
    /// </summary>
    internal static class PatchResolutionLogic
    {
        private const BindingFlags AllDeclaredMethods =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // Il2CppInterop은 <Load>b__5_0 을 _Load_b__5_0 으로, <>c 를 __c 로 바꿔 노출한다. 람다(b__)와 로컬 함수(g__) 모두 받는다.
        private static readonly Regex LambdaNamePattern = new Regex(
            @"^(?:<|_)(?<owner>[A-Za-z0-9_]+?)(?:>|_)(?:b__(?<ordinal>\d+)(?:_(?<index>\d+))?|g__[A-Za-z0-9_]+(?:\||_)(?<ordinal>\d+)_(?<index>\d+))$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal static string StripGenericArity(string typeName)
        {
            int tick = typeName.IndexOf('`');
            return tick < 0 ? typeName : typeName.Substring(0, tick);
        }

        internal static string GetShortTypeKey(string fullName)
        {
            int nestedIndex = fullName.IndexOf('+');
            string outer = nestedIndex < 0 ? fullName : fullName.Substring(0, nestedIndex);
            string nested = nestedIndex < 0 ? string.Empty : fullName.Substring(nestedIndex);
            int lastDot = outer.LastIndexOf('.');
            return (lastDot < 0 ? outer : outer.Substring(lastDot + 1)) + nested;
        }

        // 짧은 이름 후보가 여럿일 때, 원래 FullName과 네임스페이스 꼬리(끝에서부터 같은 세그먼트 수)가 가장 많이 겹치는
        // 후보가 "유일"하면 그 인덱스를, 아니면 -1을 돌려준다. 세그먼트 앞의 "Il2Cpp" 접두사는 무시한다
        // (인터롭 재생성으로 "Il2CppStargazer.Play" ↔ "Stargazer.Play"가 바뀌어도 같은 네임스페이스로 본다).
        // 겹침이 0이면 근거가 없으므로 고르지 않는다.
        internal static int PickByNamespaceAffinity(string expectedFullName, IReadOnlyList<string> candidateFullNames)
        {
            string[] expected = SplitNamespace(expectedFullName);
            int bestIndex = -1;
            int bestScore = 0;
            bool tie = false;
            for (int i = 0; i < candidateFullNames.Count; i++)
            {
                string[] actual = SplitNamespace(candidateFullNames[i]);
                int score = 0;
                for (int e = expected.Length - 1, a = actual.Length - 1; e >= 0 && a >= 0; e--, a--)
                {
                    if (!string.Equals(expected[e], actual[a], StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    score++;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                    tie = false;
                }
                else if (score == bestScore && score > 0)
                {
                    tie = true;
                }
            }

            return tie ? -1 : bestIndex;
        }

        private static string[] SplitNamespace(string fullName)
        {
            int nestedIndex = fullName.IndexOf('+');
            string outer = nestedIndex < 0 ? fullName : fullName.Substring(0, nestedIndex);
            int lastDot = outer.LastIndexOf('.');
            if (lastDot < 0)
            {
                return Array.Empty<string>();
            }

            string[] segments = outer.Substring(0, lastDot).Split('.');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].StartsWith("Il2Cpp", StringComparison.Ordinal) && segments[i].Length > 6)
                {
                    segments[i] = segments[i].Substring(6);
                }
            }

            return segments;
        }

        internal static bool TryParseLambdaName(string methodName, out string owner)
        {
            Match match = LambdaNamePattern.Match(methodName);
            owner = match.Success ? match.Groups["owner"].Value : string.Empty;
            return match.Success;
        }

        internal static bool IsCompilerGeneratedClosureType(Type type)
        {
            string name = type.Name;
            return name.StartsWith("__c", StringComparison.Ordinal)
                || name.StartsWith("<>c", StringComparison.Ordinal)
                || name.IndexOf("DisplayClass", StringComparison.Ordinal) >= 0
                || ContainsStateMachineMarker(name);
        }

        // 상태 머신 클로저는 "<Load>d__5" / "_Load_d__5" 처럼 "d__" 뒤에 숫자가 온다. 숫자를 요구해
        // "Hold__Info" 같은 일반 중첩 타입이 람다 탐색 범위에 섞여 들어오지 않게 한다.
        private static bool ContainsStateMachineMarker(string name)
        {
            int index = name.IndexOf("d__", StringComparison.Ordinal);
            while (index >= 0)
            {
                int next = index + 3;
                if (next < name.Length && char.IsDigit(name[next]))
                {
                    return true;
                }

                index = name.IndexOf("d__", next, StringComparison.Ordinal);
            }

            return false;
        }

        internal static bool IsCompilerBackingMember(string name)
        {
            return name.EndsWith("k__BackingField", StringComparison.Ordinal)
                || name.StartsWith("<", StringComparison.Ordinal);
        }

        internal static bool HasBackingPrefix(string name)
        {
            return (name.Length > 1 && name[0] == '_')
                || (name.Length > 2 && name.StartsWith("m_", StringComparison.OrdinalIgnoreCase));
        }

        internal static string NormalizeMemberStem(string name)
        {
            if (name.Length > 2 && name.StartsWith("m_", StringComparison.OrdinalIgnoreCase))
            {
                return name.Substring(2);
            }

            if (name.Length > 1 && name[0] == '_')
            {
                return name.TrimStart('_');
            }

            return name;
        }

        internal static string FormatShortTypeName(Type type)
        {
            if (type.IsByRef || type.IsPointer)
            {
                Type? element = type.GetElementType();
                if (element is not null)
                {
                    return FormatShortTypeName(element);
                }
            }

            string baseName = StripGenericArity(type.Name);
            if (!type.IsGenericType)
            {
                return baseName;
            }

            Type[] args = type.GetGenericArguments();
            if (args.Length == 0)
            {
                return baseName;
            }

            var sb = new StringBuilder();
            sb.Append(baseName);
            sb.Append('<');
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                sb.Append(FormatShortTypeName(args[i]));
            }
            sb.Append('>');
            return sb.ToString();
        }

        internal static bool MatchesShortTypeName(Type memberType, string expectedTypeShortName, bool matchGenericArgs)
        {
            string actual = matchGenericArgs
                ? FormatShortTypeName(memberType)
                : StripGenericArity(memberType.Name);
            return string.Equals(actual, expectedTypeShortName, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryExtractListElementShortName(string expectedTypeShortName, out string elementShortName)
        {
            if (expectedTypeShortName.StartsWith("List<", StringComparison.OrdinalIgnoreCase)
                && expectedTypeShortName.EndsWith(">", StringComparison.Ordinal)
                && expectedTypeShortName.Length > 6)
            {
                elementShortName = expectedTypeShortName.Substring(5, expectedTypeShortName.Length - 6).Trim();
                return elementShortName.Length > 0;
            }

            elementShortName = string.Empty;
            return false;
        }

        internal static bool MatchesCollectionElementShortName(Type memberType, string elementShortName)
        {
            if (memberType.IsArray)
            {
                Type? elem = memberType.GetElementType();
                return elem is not null && MatchesShortTypeName(elem, elementShortName, matchGenericArgs: false);
            }

            if (!memberType.IsGenericType)
            {
                return false;
            }

            Type[] args = memberType.GetGenericArguments();
            if (args.Length != 1)
            {
                return false;
            }

            string containerName = StripGenericArity(memberType.Name);
            bool isCollectionContainer = containerName.IndexOf("List", StringComparison.OrdinalIgnoreCase) >= 0
                || containerName.IndexOf("Array", StringComparison.OrdinalIgnoreCase) >= 0
                || containerName.IndexOf("Collection", StringComparison.OrdinalIgnoreCase) >= 0
                || containerName.IndexOf("Enumerable", StringComparison.OrdinalIgnoreCase) >= 0;

            return isCollectionContainer && MatchesShortTypeName(args[0], elementShortName, matchGenericArgs: false);
        }

        // 깨진 IL2CPP 인터롭 메서드/생성자에서 GetParameters()가 예외를 던져 전체 탐색이 중단되는 것을 격리한다.
        internal static ParameterInfo[]? SafeGetParameters(MethodBase method)
        {
            try
            {
                return method.GetParameters();
            }
            catch
            {
                return null;
            }
        }

        internal static int SafeGetParameterCount(MethodBase method)
        {
            ParameterInfo[]? parameters = SafeGetParameters(method);
            return parameters?.Length ?? -1;
        }

        internal static PropertyInfo[] SafeGetProperties(Type type, BindingFlags flags)
        {
            try
            {
                return type.GetProperties(flags);
            }
            catch
            {
                return Array.Empty<PropertyInfo>();
            }
        }

        internal static FieldInfo[] SafeGetFields(Type type, BindingFlags flags)
        {
            try
            {
                return type.GetFields(flags);
            }
            catch
            {
                return Array.Empty<FieldInfo>();
            }
        }

        internal static MethodInfo[] SafeGetMethods(Type type, BindingFlags flags)
        {
            try
            {
                return type.GetMethods(flags);
            }
            catch
            {
                return Array.Empty<MethodInfo>();
            }
        }

        internal static ConstructorInfo[] SafeGetConstructors(Type type, BindingFlags flags)
        {
            try
            {
                return type.GetConstructors(flags);
            }
            catch
            {
                return Array.Empty<ConstructorInfo>();
            }
        }

        // 인자 하나짜리 생성자 중 argType 값을 받을 수 있는 것을 고른다(INNER_TrackData(metaData) 복제용).
        // 예전에는 "받을 수 있는 첫 번째"를 골라, 업데이트로 Il2CppSystem.Object 같은 더 넓은 타입을 받는 생성자가
        // 앞에 생기면 메타데이터가 아닌 다른 의미의 생성자를 부를 수 있었다. 정확히 같은 타입을 먼저 보고,
        // 없으면 받을 수 있는 것 중 가장 구체적인(다른 후보 모두에 대입 가능한) 매개변수 타입 하나를 고른다.
        // 가장 구체적인 후보가 여럿(서로 대입 불가)이면 모호하므로 null을 돌려준다.
        internal static ConstructorInfo? PickSingleArgumentConstructor(IEnumerable<ConstructorInfo> constructors, Type argType)
        {
            var assignable = new List<(ConstructorInfo Ctor, Type ParamType)>();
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
                    assignable.Add((candidate, paramType));
                }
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

        internal static ParameterInfo[]? SafeGetIndexParameters(PropertyInfo property)
        {
            try
            {
                return property.GetIndexParameters();
            }
            catch
            {
                return null;
            }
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

        // 여러 후보면 바깥 타입에 직접 선언된(=this 캡처, 현재 원본과 같은 형태) 쪽이 유일할 때 그것을 고른다.
        internal static MethodInfo? ChooseUniqueLambda(List<MethodInfo> candidates, Type ownerType)
        {
            if (candidates.Count == 1)
            {
                return candidates[0];
            }

            if (candidates.Count > 1)
            {
                MethodInfo? singleOnOwner = null;
                bool multipleOnOwner = false;
                for (int i = 0; i < candidates.Count; i++)
                {
                    MethodInfo m = candidates[i];
                    if (m.DeclaringType != ownerType)
                    {
                        continue;
                    }

                    if (singleOnOwner is not null)
                    {
                        multipleOnOwner = true;
                        break;
                    }

                    singleOnOwner = m;
                }

                if (!multipleOnOwner && singleOnOwner is not null)
                {
                    return singleOnOwner;
                }
            }

            return null;
        }

        internal static (MethodInfo? Chosen, List<MethodInfo> AmbiguousCandidates) ResolveLambdaMethod(
            Type ownerType,
            string lambdaOwner,
            int expectedParamCount,
            string[] expectedTypeNames)
        {
            var scopes = new List<Type> { ownerType };
            AppendNestedClosureScopes(ownerType, scopes, remainingDepth: 2);

            var sameOwner = new List<MethodInfo>();
            var anyOwner = new List<MethodInfo>();
            foreach (Type scope in scopes)
            {
                MethodInfo[] declared;
                try
                {
                    declared = scope.GetMethods(AllDeclaredMethods);
                }
                catch
                {
                    continue;
                }

                foreach (MethodInfo method in declared)
                {
                    if (!TryParseLambdaName(method.Name, out string owner)
                        || ScoreSignature(method, expectedParamCount, expectedTypeNames, exactTypeNames: true) < 0)
                    {
                        continue;
                    }

                    (string.Equals(owner, lambdaOwner, StringComparison.Ordinal) ? sameOwner : anyOwner).Add(method);
                }
            }

            MethodInfo? chosen = ChooseUniqueLambda(sameOwner, ownerType)
                ?? (sameOwner.Count == 0 ? ChooseUniqueLambda(anyOwner, ownerType) : null);

            List<MethodInfo> all = sameOwner.Count > 0 ? sameOwner : anyOwner;
            return (chosen, all);
        }

        private static void AppendNestedClosureScopes(Type type, List<Type> scopes, int remainingDepth)
        {
            if (remainingDepth <= 0)
            {
                return;
            }

            try
            {
                foreach (Type nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!IsCompilerGeneratedClosureType(nested))
                    {
                        continue;
                    }

                    scopes.Add(nested);
                    AppendNestedClosureScopes(nested, scopes, remainingDepth - 1);
                }
            }
            catch
            {
            }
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
                var arityMatches = new List<MethodInfo>(pool.Count);
                for (int i = 0; i < pool.Count; i++)
                {
                    if (SafeGetParameterCount(pool[i]) == preferredParamCount.Value)
                    {
                        arityMatches.Add(pool[i]);
                    }
                }
                if (arityMatches.Count == 1)
                {
                    return (arityMatches[0], reason, false, 1);
                }

                if (arityMatches.Count > 1)
                {
                    pool = arityMatches;
                }
            }

            var declaredMatches = new List<MethodInfo>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].DeclaringType == targetType)
                {
                    declaredMatches.Add(pool[i]);
                }
            }
            if (declaredMatches.Count == 1)
            {
                return (declaredMatches[0], reason, false, 1);
            }

            if (declaredMatches.Count > 1)
            {
                pool = declaredMatches;
            }

            if (!string.IsNullOrEmpty(expectedFirstParamShortName))
            {
                var typedMatches = new List<MethodInfo>(pool.Count);
                for (int i = 0; i < pool.Count; i++)
                {
                    ParameterInfo[]? parameters = SafeGetParameters(pool[i]);
                    if (parameters is { Length: > 0 }
                        && MatchesTypeShortName(parameters[0].ParameterType, expectedFirstParamShortName, expectByRef: false))
                    {
                        typedMatches.Add(pool[i]);
                    }
                }

                if (typedMatches.Count == 1)
                {
                    return (typedMatches[0], reason, false, 1);
                }

                if (typedMatches.Count > 1)
                {
                    pool = typedMatches;
                }
            }

            return (null, reason, true, pool.Count);
        }

        private static List<MethodInfo> FilterMethodsByNameAndReturn(MethodInfo[] allMethods, string methodName, Type expectedReturnType)
        {
            var matches = new List<MethodInfo>();
            for (int i = 0; i < allMethods.Length; i++)
            {
                MethodInfo candidate = allMethods[i];
                if (!candidate.IsAbstract
                    && !candidate.IsGenericMethod
                    && string.Equals(candidate.Name, methodName, StringComparison.Ordinal)
                    && candidate.ReturnType == expectedReturnType)
                {
                    matches.Add(candidate);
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

                MethodInfo[] declared;
                try
                {
                    declared = type.GetMethods(AllDeclaredMethods);
                }
                catch
                {
                    continue;
                }

                List<MethodInfo>? matches = null;
                foreach (MethodInfo method in declared)
                {
                    if (method.IsAbstract || method.IsGenericMethodDefinition || !ContainsOrdinal(methodNames, method.Name))
                    {
                        continue;
                    }

                    if (ScoreSignature(method, expectedParamCount, expectedTypeNames, exactTypeNames: true) < 0)
                    {
                        continue;
                    }

                    (matches ??= new List<MethodInfo>()).Add(method);
                }

                if (matches is null)
                {
                    continue;
                }

                bool eligible;
                try
                {
                    eligible = isEligibleType(type);
                }
                catch
                {
                    eligible = false;
                }

                if (eligible)
                {
                    candidates.AddRange(matches);
                }
            }

            return (candidates.Count == 1 ? candidates[0] : null, candidates);
        }

        private static bool ContainsOrdinal(IReadOnlyCollection<string> values, string target)
        {
            if (values is ICollection<string> collection)
            {
                return collection.Contains(target);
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

        internal static string DescribeMethod(MethodInfo method)
        {
            ParameterInfo[]? rawParams = SafeGetParameters(method);
            var sb = new StringBuilder();
            sb.Append(method.DeclaringType?.FullName);
            sb.Append('.');
            sb.Append(method.Name);
            sb.Append('(');
            if (rawParams is null)
            {
                sb.Append('?');
            }
            else
            {
                for (int i = 0; i < rawParams.Length; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }

                    sb.Append(rawParams[i].ParameterType.Name);
                    sb.Append(' ');
                    sb.Append(rawParams[i].Name);
                }
            }
            sb.Append(')');
            return sb.ToString();
        }

        internal static (Type? NestedType, bool UsedFallback) ResolveNestedType(
            Type outerType,
            string exactName,
            string fallbackFragment)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                Type? exact = outerType.GetNestedType(exactName, flags);
                if (exact is not null)
                {
                    return (exact, false);
                }
            }
            catch
            {
            }

            if (string.IsNullOrEmpty(fallbackFragment))
            {
                return (null, false);
            }

            var matches = new List<Type>();
            try
            {
                foreach (Type candidate in outerType.GetNestedTypes(flags))
                {
                    if (candidate.Name.IndexOf(fallbackFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matches.Add(candidate);
                    }
                }
            }
            catch
            {
                return (null, false);
            }

            return matches.Count == 1 ? (matches[0], true) : (null, false);
        }

        internal static bool MatchesTypeShortName(Type type, string expectedShortName, bool expectByRef)
        {
            if (type.IsByRef != expectByRef)
            {
                return false;
            }

            Type unwrapped = type.IsByRef ? (type.GetElementType() ?? type) : type;
            return string.Equals(StripGenericArity(unwrapped.Name), expectedShortName, StringComparison.OrdinalIgnoreCase);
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
                try
                {
                    if (method.DeclaringType != targetType || method.IsGenericMethod || method.IsAbstract)
                    {
                        continue;
                    }

                    if (!MatchesTypeShortName(method.ReturnType, expectedReturnTypeName, expectByRef: false))
                    {
                        continue;
                    }
                }
                catch
                {
                    continue;
                }

                ParameterInfo[]? parameters = SafeGetParameters(method);
                if (parameters is null || parameters.Length != expectedParams.Length)
                {
                    continue;
                }

                bool paramsMatch = true;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (!MatchesTypeShortName(parameters[i].ParameterType, expectedParams[i].TypeName, expectedParams[i].IsByRef))
                    {
                        paramsMatch = false;
                        break;
                    }
                }

                if (!paramsMatch)
                {
                    continue;
                }

                bool matchedExact = false;
                for (int i = 0; i < exactNames.Length; i++)
                {
                    if (string.Equals(method.Name, exactNames[i], StringComparison.Ordinal))
                    {
                        if (i < bestExactIndex)
                        {
                            bestExact = method;
                            bestExactIndex = i;
                        }
                        matchedExact = true;
                        break;
                    }
                }

                if (matchedExact)
                {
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

        /// <summary>
        /// 공용 디스패처 표 정합성 검사. PatchSpec(논리 이름, 단계)·HookKind 핸들러(논리 이름, 단계)·
        /// 포커스 로그 목록이 서로 어긋나면 사람이 읽을 문제 설명을 돌려준다(빈 목록 = 정상).
        /// 어긋나면 훅이 걸려도 switch에서 HookKind.None으로 떨어져 "조용히 아무 일도 안 하는" 상태가 된다.
        /// </summary>
        internal static List<string> FindDispatchTableMismatches(
            IEnumerable<(string LogicalName, bool IsPrefix)> specs,
            IReadOnlyDictionary<string, bool> handlerIsPrefixByLogicalName,
            IEnumerable<string> focusedLogicalNames)
        {
            var problems = new List<string>();
            var specNames = new HashSet<string>(StringComparer.Ordinal);

            foreach ((string name, bool isPrefix) in specs)
            {
                if (!specNames.Add(name))
                {
                    problems.Add($"PatchSpec 중복: {name}");
                    continue;
                }

                if (!handlerIsPrefixByLogicalName.TryGetValue(name, out bool handlerIsPrefix))
                {
                    problems.Add($"핸들러 없음(HookKind 매핑 누락): {name}");
                }
                else if (handlerIsPrefix != isPrefix)
                {
                    problems.Add($"단계 불일치: {name} 는 {(isPrefix ? "Prefix" : "Postfix")}로 걸리지만 핸들러는 {(handlerIsPrefix ? "Prefix" : "Postfix")} switch에 있음");
                }
            }

            foreach (string name in handlerIsPrefixByLogicalName.Keys)
            {
                if (!specNames.Contains(name))
                {
                    problems.Add($"PatchSpec 없는 핸들러: {name}");
                }
            }

            foreach (string name in focusedLogicalNames)
            {
                if (!specNames.Contains(name))
                {
                    problems.Add($"PatchSpec 없는 포커스 로그 항목: {name}");
                }
            }

            return problems;
        }
    }
}
