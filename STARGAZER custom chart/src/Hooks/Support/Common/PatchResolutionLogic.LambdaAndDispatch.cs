using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;

namespace STARGAZER_custom_chart
{
    internal static partial class PatchResolutionLogic
    {
        // Il2CppInterop은 <Load>b__5_0 을 _Load_b__5_0 으로, <>c 를 __c 로 바꿔 노출한다. 람다(b__)와 로컬 함수(g__) 모두 받는다.
        private static readonly Regex LambdaNamePattern = new Regex(
            @"^(?:<|_)(?<owner>[A-Za-z0-9_]+?)(?:>|_)(?:b__(?<ordinal>\d+)(?:_(?<index>\d+))?|g__[A-Za-z0-9_]+(?:\||_)(?<ordinal>\d+)_(?<index>\d+))$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        internal static bool TryParseLambdaName(string methodName, out string owner)
        {
            owner = string.Empty;
            if (string.IsNullOrEmpty(methodName))
            {
                return false;
            }

            try
            {
                Match match = LambdaNamePattern.Match(methodName);
                if (!match.Success)
                {
                    return false;
                }

                owner = match.Groups["owner"].Value;
                return true;
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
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
