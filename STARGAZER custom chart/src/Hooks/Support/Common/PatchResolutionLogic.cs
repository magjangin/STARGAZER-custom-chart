using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// MelonLoader/Harmony 의존성 없이 타깃 타입·메서드·람다 해석 규칙만 담당하는 순수 리플렉션 유틸리티.
    /// </summary>
    internal static partial class PatchResolutionLogic
    {
        private const BindingFlags AllDeclaredMethods =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>
        /// 실행 중에 찾은 게임 열거형이 빌드할 때 쓴 것과 같은지 본다. 훅이 ref로 값을 직접 쓰므로, 짧은 이름 폴백으로 다른 타입을
        /// 골랐거나 이름이 가리키는 값이 바뀌었으면 Harmony 예외(또는 엉뚱한 값 쓰기)를 기다리지 않고 미리 그 훅을 빼야 한다.
        /// </summary>
        /// <param name="expectedValue">빌드에 굳은 값(컴파일 때의 값)</param>
        /// <returns>같으면 null, 다르면 로그에 쓸 이유</returns>
        internal static string? DescribeEnumMismatch(Type runtimeEnum, Type compiledEnum, string memberName, int expectedValue)
        {
            if (runtimeEnum != compiledEnum)
            {
                return $"런타임 열거형({runtimeEnum.FullName})이 컴파일 시 인터롭 타입({compiledEnum.FullName})과 다릅니다.";
            }

            if (!Enum.TryParse(runtimeEnum, memberName, out object? parsed) || parsed is null)
            {
                return $"{runtimeEnum.Name}.{memberName} 이(가) 없습니다.";
            }

            int runtimeValue = Convert.ToInt32(parsed);
            return runtimeValue == expectedValue
                ? null
                : $"{runtimeEnum.Name}.{memberName} 값이 바뀌었습니다({expectedValue} -> {runtimeValue}).";
        }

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
            if (string.IsNullOrEmpty(expectedFullName) || candidateFullNames is null || candidateFullNames.Count == 0)
            {
                return -1;
            }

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

        internal static bool MatchesTypeShortName(Type type, string expectedShortName, bool expectByRef)
        {
            if (type.IsByRef != expectByRef)
            {
                return false;
            }

            Type unwrapped = type.IsByRef ? (type.GetElementType() ?? type) : type;
            return string.Equals(StripGenericArity(unwrapped.Name), expectedShortName, StringComparison.OrdinalIgnoreCase);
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
    }
}
