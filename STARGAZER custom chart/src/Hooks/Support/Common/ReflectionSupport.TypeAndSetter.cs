using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 업데이트 내성용 타입 기반 멤버 조회:
        // 1) preferredNames 중 하나라도 타입에 존재하면 이름 기반 조회 결과만 돌려준다(런타임 값이 null이어도 타입 스캔 금지).
        // 2) preferredNames가 모두 타입에서 사라졌을 때만(이름 변경 업데이트) expectedTypeShortName에 해당하는
        //    유일한 읽기 가능 프로퍼티/필드를 찾아 캐시하고 [HookPatch][resolve] 경고를 1회 남긴다.
        private static object? TryGetMemberByType(object? instance, string expectedTypeShortName, params string[] preferredNames)
        {
            object? aliveInstance = UnwrapAliveIl2Cpp(instance);
            if (aliveInstance is null)
            {
                return null;
            }
            instance = aliveInstance;

            Type type = instance.GetType();
            bool anyPreferredMemberExists = false;

            for (int i = 0; i < preferredNames.Length; i++)
            {
                MemberAccessor accessor = GetOrResolveMemberAccessor(type, preferredNames[i]);
                if (accessor.IsEmpty)
                {
                    continue;
                }

                anyPreferredMemberExists = true;
                object? value = accessor.GetValue(instance);
                if (value is not null)
                {
                    return value;
                }
            }

            if (anyPreferredMemberExists)
            {
                return null;
            }

            MemberAccessor fallback = GetOrResolveUniqueMemberByType(type, expectedTypeShortName);
            return fallback.IsEmpty ? null : fallback.GetValue(instance);
        }

        private static MemberAccessor GetOrResolveUniqueMemberByType(Type type, string expectedTypeShortName)
        {
            var key = (type, expectedTypeShortName);
            if (TypeFallbackAccessorCache.TryGetValue(key, out MemberAccessor? cached))
            {
                return cached;
            }

            bool matchGenericArgs = expectedTypeShortName.IndexOf('<') >= 0;
            var nonBackingMatches = new List<(string Name, MemberAccessor Accessor)>();
            var backingMatches = new List<(string Name, MemberAccessor Accessor)>();

            CollectTypeMatches(type, pType => MatchesShortTypeName(pType, expectedTypeShortName, matchGenericArgs), nonBackingMatches, backingMatches);

            // List<T> 로 못 찾았지만 게임 업데이트로 T[] / Il2CppReferenceArray<T> / IList<T> 등
            // 다른 컬렉션 컨테이너로 바뀐 경우, 원소 타입 T가 같은 유일 컬렉션 멤버로 한 단계 더 폴백한다.
            if (nonBackingMatches.Count == 0
                && backingMatches.Count == 0
                && PatchResolutionLogic.TryExtractListElementShortName(expectedTypeShortName, out string elementShortName))
            {
                CollectTypeMatches(type, pType => PatchResolutionLogic.MatchesCollectionElementShortName(pType, elementShortName), nonBackingMatches, backingMatches);
            }

            List<(string Name, MemberAccessor Accessor)> candidates = nonBackingMatches.Count > 0 ? nonBackingMatches : backingMatches;
            MemberAccessor resolved = MemberAccessor.Empty;

            if (candidates.Count == 1)
            {
                resolved = candidates[0].Accessor;
                if (LogOnce($"member.resolve.{type.FullName}.{expectedTypeShortName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {type.FullName} 에서 기대 이름 멤버를 못 찾아 타입 '{expectedTypeShortName}' 유일 멤버 '{candidates[0].Name}' 로 대체 해석했습니다.");
                }
            }
            else if (candidates.Count > 1)
            {
                if (LogOnce($"member.ambiguous.{type.FullName}.{expectedTypeShortName}"))
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(", ");
                        }

                        sb.Append(candidates[i].Name);
                    }
                    MelonLogger.Warning($"[HookPatch][resolve] {type.FullName} 에서 타입 '{expectedTypeShortName}' 후보가 {candidates.Count}개라 모호하여 쓰지 않습니다: {sb}");
                }
            }

            TypeFallbackAccessorCache.TryAdd(key, resolved);
            return resolved;
        }

        private static void CollectTypeMatches(
            Type type,
            Func<Type, bool> predicate,
            List<(string Name, MemberAccessor Accessor)> nonBackingMatches,
            List<(string Name, MemberAccessor Accessor)> backingMatches)
        {
            var nonBackingProps = new List<(string Name, MemberAccessor Accessor)>();
            var nonBackingFields = new List<(string Name, MemberAccessor Accessor)>();

            foreach (PropertyInfo prop in PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags))
            {
                try
                {
                    if (!prop.CanRead || PatchResolutionLogic.SafeGetIndexParameters(prop) is not { Length: 0 })
                    {
                        continue;
                    }

                    if (!predicate(prop.PropertyType))
                    {
                        continue;
                    }

                    var targetList = IsCompilerBackingMember(prop.Name) ? backingMatches : nonBackingProps;
                    AddDistinctCaseInsensitiveMatch(targetList, prop.Name, new MemberAccessor(prop.Name, prop, null, null));
                }
                catch
                {
                }
            }

            foreach (FieldInfo field in PatchResolutionLogic.SafeGetFields(type, InstanceMemberFlags))
            {
                try
                {
                    if (!predicate(field.FieldType))
                    {
                        continue;
                    }

                    var targetList = IsCompilerBackingMember(field.Name) ? backingMatches : nonBackingFields;
                    AddDistinctCaseInsensitiveMatch(targetList, field.Name, new MemberAccessor(field.Name, null, field, null));
                }
                catch
                {
                }
            }

            // 프로퍼티에 유일 후보가 있으면 _foo/m_Foo backing 필드와 모호성 충돌을 일으키지 않고 프로퍼티를 우선한다.
            if (nonBackingProps.Count == 1)
            {
                nonBackingMatches.Add(nonBackingProps[0]);
                return;
            }

            nonBackingMatches.AddRange(nonBackingProps);
            nonBackingMatches.AddRange(nonBackingFields);
        }

        private static void AddDistinctCaseInsensitiveMatch(
            List<(string Name, MemberAccessor Accessor)> list,
            string name,
            MemberAccessor accessor)
        {
            string stem = PatchResolutionLogic.NormalizeMemberStem(name);
            bool incomingHasPrefix = PatchResolutionLogic.HasBackingPrefix(name);

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Il2CppInterop이 _foo / m_foo 와 Foo 프로퍼티를 함께 노출할 때 거짓 모호성으로 실패하지 않게
                // 비접두(Foo) 멤버를 우선하고 접두 백킹 쌍을 접는다.
                if (string.Equals(PatchResolutionLogic.NormalizeMemberStem(list[i].Name), stem, StringComparison.OrdinalIgnoreCase))
                {
                    if (!incomingHasPrefix && PatchResolutionLogic.HasBackingPrefix(list[i].Name))
                    {
                        list[i] = (name, accessor);
                    }
                    return;
                }
            }

            list.Add((name, accessor));
        }

        private static bool IsCompilerBackingMember(string name) => PatchResolutionLogic.IsCompilerBackingMember(name);

        private static bool MatchesShortTypeName(Type memberType, string expectedTypeShortName, bool matchGenericArgs) =>
            PatchResolutionLogic.MatchesShortTypeName(memberType, expectedTypeShortName, matchGenericArgs);

        private static string FormatShortTypeName(Type type) => PatchResolutionLogic.FormatShortTypeName(type);

        private static string StripGenericArity(string typeName) => PatchResolutionLogic.StripGenericArity(typeName);

        // candidates는 밑줄 없는 소문자(예: "displayname")로 넘긴다.
        // exact면 정규화한 이름이 후보와 완전히 같아야 하고, 아니면 포함만 해도 된다.
        private static string NormalizeMemberName(string sourceName) =>
            sourceName.Replace("_", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

        private static bool NormalizedNameMatches(string normalized, string candidate, bool exact) =>
            exact
                ? string.Equals(normalized, candidate, StringComparison.Ordinal)
                : normalized.Contains(candidate, StringComparison.Ordinal);

        private static bool NameMatchesAny(string sourceName, IReadOnlyList<string> candidates, bool exact = false)
        {
            string normalized = NormalizeMemberName(sourceName);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (NormalizedNameMatches(normalized, candidates[i], exact))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TrySetValueByNameCandidates(object owner, IReadOnlyList<string> names, object? value)
        {
            object? aliveOwner = UnwrapAliveIl2Cpp(owner);
            if (aliveOwner is null || names.Count == 0)
            {
                return false;
            }
            owner = aliveOwner;

            Type type = owner.GetType();
            var key = (type, GetCandidatesKey(names));

            if (!MemberSetterCache.TryGetValue(key, out MemberSetter? setter))
            {
                setter = ResolveMemberSetter(type, names);
                MemberSetterCache.TryAdd(key, setter);
            }

            return !setter.IsEmpty && setter.TrySetValue(owner, value);
        }

        // 후보 목록 -> 캐시 키 문자열. BMS 주입 루프는 노트마다 같은 정적 배열로 부르므로, 후보가 여럿이면
        // 매번 string.Join으로 키를 만들던 할당을 목록 인스턴스별 1회로 줄인다. ConditionalWeakTable이라
        // 호출부가 임시 배열을 넘겨도 배열이 수거될 때 항목도 같이 사라져 누수가 없다.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<string>, string> CandidatesKeyCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<string>, string>();

        private static string GetCandidatesKey(IReadOnlyList<string> names)
        {
            if (names.Count == 1)
            {
                return names[0];
            }

            return CandidatesKeyCache.GetValue(names, list => string.Join("|", list));
        }

        // 1차: 정규화 이름이 후보와 "완전히 같은" 프로퍼티/필드. 2차: 이름에 후보를 "포함"하는 것(예전 동작).
        // 포함 일치만 쓰면 "displayname"이 선언 순서에 따라 displayNameEN에 먼저 걸릴 수 있고,
        // "targetlayer"가 <TargetLayer>k__BackingField에 걸릴 수 있다. 정확 일치를 먼저 보면 그런 오접속이 없다.
        private static MemberSetter ResolveMemberSetter(Type type, IReadOnlyList<string> names)
        {
            // 멤버 이름 정규화(밑줄 제거 + 소문자)는 exact/partial 양쪽에서 재사용할 수 있도록 1회만 수행한다.
            var writableProperties = CollectWritableProperties(type);
            var writableFields = CollectWritableFields(type);
            MemberSetter? member = FindSetterInMembers(writableProperties, writableFields, names, exact: true)
                ?? FindSetterInMembers(writableProperties, writableFields, names, exact: false);
            if (member is not null)
            {
                return member;
            }

            MethodInfo[] methods = PatchResolutionLogic.SafeGetMethods(type, InstanceMemberFlags);
            MethodInfo? accessor = FindOneArgumentMethod(methods, names, static name => name.StartsWith("set_", StringComparison.Ordinal));
            if (accessor is not null)
            {
                return new MemberSetter(null, null, accessor);
            }

            // 마지막 폴백은 "Set"으로 시작하는 1인자 메서드(SetBeatInfo 등)만 본다. 예전엔 이름에 후보를 "포함"하는
            // 아무 1인자 메서드나 골라, 업데이트로 멤버가 사라지면 "notes"가 RemoveNotes(x)에, "owner"가 AddOwner(x)에
            // 걸려 세터 대신 부작용 있는 메서드를 호출할 수 있었다.
            MethodInfo? setMethod = FindOneArgumentMethod(methods, names, static name =>
                name.StartsWith("Set", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("set_", StringComparison.Ordinal));
            if (setMethod is null)
            {
                return MemberSetter.Empty;
            }

            if (LogOnce($"setter.method.{type.FullName}.{GetCandidatesKey(names)}"))
            {
                MelonLogger.Warning($"[HookPatch][resolve] {type.FullName} 에서 쓰기 가능한 멤버({GetCandidatesKey(names)})를 못 찾아 메서드 {setMethod.Name}(1인자)로 값을 넣습니다.");
            }

            return new MemberSetter(null, null, setMethod);
        }

        private static List<(PropertyInfo Member, string Normalized, bool IsBacking)> CollectWritableProperties(Type type)
        {
            PropertyInfo[] properties = PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags);
            var writable = new List<(PropertyInfo Member, string Normalized, bool IsBacking)>(properties.Length);
            foreach (PropertyInfo property in properties)
            {
                if (property.CanWrite && PatchResolutionLogic.SafeGetIndexParameters(property) is { Length: 0 })
                {
                    writable.Add((property, NormalizeMemberName(property.Name), IsCompilerBackingMember(property.Name)));
                }
            }

            return writable;
        }

        private static List<(FieldInfo Member, string Normalized, bool IsBacking)> CollectWritableFields(Type type)
        {
            FieldInfo[] fields = PatchResolutionLogic.SafeGetFields(type, InstanceMemberFlags);
            var writable = new List<(FieldInfo Member, string Normalized, bool IsBacking)>(fields.Length);
            foreach (FieldInfo field in fields)
            {
                if (!field.IsInitOnly && !field.IsLiteral)
                {
                    writable.Add((field, NormalizeMemberName(field.Name), IsCompilerBackingMember(field.Name)));
                }
            }

            return writable;
        }

        private static MethodInfo? FindOneArgumentMethod(MethodInfo[] methods, IReadOnlyList<string> names, Func<string, bool> hasPrefix)
        {
            foreach (MethodInfo method in methods)
            {
                if (!method.IsGenericMethod
                    && !method.IsGenericMethodDefinition
                    && hasPrefix(method.Name)
                    && PatchResolutionLogic.SafeGetParameterCount(method) == 1
                    && NameMatchesAny(method.Name, names))
                {
                    return method;
                }
            }

            return null;
        }

        private static MemberSetter? FindSetterInMembers(
            List<(PropertyInfo Member, string Normalized, bool IsBacking)> writableProperties,
            List<(FieldInfo Member, string Normalized, bool IsBacking)> writableFields,
            IReadOnlyList<string> names,
            bool exact)
        {
            PropertyInfo? prop = FindMatchingMember(writableProperties, names, exact);
            if (prop is not null)
            {
                return new MemberSetter(prop, null, null);
            }

            FieldInfo? field = FindMatchingMember(writableFields, names, exact);
            return field is not null ? new MemberSetter(null, field, null) : null;
        }

        private static TMember? FindMatchingMember<TMember>(
            List<(TMember Member, string Normalized, bool IsBacking)> members,
            IReadOnlyList<string> names,
            bool exact) where TMember : MemberInfo
        {
            for (int i = 0; i < names.Count; i++)
            {
                string candidate = names[i];
                for (int j = 0; j < members.Count; j++)
                {
                    var entry = members[j];
                    if ((exact || !entry.IsBacking) && NormalizedNameMatches(entry.Normalized, candidate, exact))
                    {
                        return entry.Member;
                    }
                }
            }

            return null;
        }
    }
}
