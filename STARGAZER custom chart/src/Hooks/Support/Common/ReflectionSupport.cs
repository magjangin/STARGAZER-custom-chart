using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private const BindingFlags InstanceMemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static string FormatExceptionMessage(Exception ex)
        {
            if (ex is TargetInvocationException tie && tie.InnerException is not null)
            {
                return $"{tie.InnerException.GetType().Name}: {tie.InnerException.Message}";
            }

            return $"{ex.GetType().Name}: {ex.Message}";
        }

        private sealed class MemberAccessor
        {
            public static readonly MemberAccessor Empty = new MemberAccessor(null, null, null, null);

            public MemberAccessor(string? name, PropertyInfo? property, FieldInfo? field, MethodInfo? getter)
            {
                Name = name;
                Property = property;
                Field = field;
                Getter = getter;
            }

            public string? Name { get; }
            public PropertyInfo? Property { get; }
            public FieldInfo? Field { get; }
            public MethodInfo? Getter { get; }
            public bool IsEmpty => Property is null && Field is null && Getter is null;

            public object? GetValue(object instance)
            {
                if (Property is not null)
                {
                    try
                    {
                        return Property.GetValue(instance);
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.GetProp.{Name}.{instance.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 프로퍼티 읽기 실패({instance.GetType().Name}.{Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                if (Field is not null)
                {
                    try
                    {
                        return Field.GetValue(instance);
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.GetField.{Name}.{instance.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 필드 읽기 실패({instance.GetType().Name}.{Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                if (Getter is not null)
                {
                    try
                    {
                        return Getter.Invoke(instance, Array.Empty<object>());
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.GetMethod.{Name}.{instance.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 게터 호출 실패({instance.GetType().Name}.{Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                return null;
            }
        }

        private sealed class MemberSetter
        {
            public static readonly MemberSetter Empty = new MemberSetter(null, null, null);

            public MemberSetter(PropertyInfo? property, FieldInfo? field, MethodInfo? method)
            {
                Property = property;
                Field = field;
                Method = method;
            }

            public PropertyInfo? Property { get; }
            public FieldInfo? Field { get; }
            public MethodInfo? Method { get; }
            public bool IsEmpty => Property is null && Field is null && Method is null;

            public bool TrySetValue(object owner, object? value)
            {
                if (Property is not null)
                {
                    try
                    {
                        Property.SetValue(owner, value);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.SetProp.{Property.Name}.{owner.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 프로퍼티 쓰기 실패({owner.GetType().Name}.{Property.Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                if (Field is not null)
                {
                    try
                    {
                        Field.SetValue(owner, value);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.SetField.{Field.Name}.{owner.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 필드 쓰기 실패({owner.GetType().Name}.{Field.Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                if (Method is not null)
                {
                    try
                    {
                        Method.Invoke(owner, new[] { value });
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"Reflection.SetMethod.{Method.Name}.{owner.GetType().FullName}"))
                        {
                            MelonLogger.Warning($"[Reflection] 세터 호출 실패({owner.GetType().Name}.{Method.Name}): {FormatExceptionMessage(ex)}");
                        }
                    }
                }

                return false;
            }
        }

        private static readonly ConcurrentDictionary<(Type Type, string Name), MemberAccessor> MemberAccessorCache =
            new ConcurrentDictionary<(Type Type, string Name), MemberAccessor>();

        private static readonly ConcurrentDictionary<(Type Type, string ExpectedType), MemberAccessor> TypeFallbackAccessorCache =
            new ConcurrentDictionary<(Type Type, string ExpectedType), MemberAccessor>();

        private static readonly ConcurrentDictionary<(Type Type, string CandidatesKey), MemberSetter> MemberSetterCache =
            new ConcurrentDictionary<(Type Type, string CandidatesKey), MemberSetter>();

        private static readonly ConcurrentDictionary<Type, Func<object?>?> InstantiatorCache =
            new ConcurrentDictionary<Type, Func<object?>?>();

        private static object? UnwrapAliveIl2Cpp(object? value)
        {
            if (value is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase il2cpp && il2cpp.Pointer == IntPtr.Zero)
            {
                return null;
            }

            return value;
        }

        private static readonly ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, object?>? FastInvoke)> CallbackInvokeCache =
            new ConcurrentDictionary<Type, (MethodInfo?, Action<object, object?>?)>();

        private static readonly MethodInfo? ScriptableObjectCreateInstanceIl2CppMethod =
            typeof(ScriptableObject).GetMethod(
                "CreateInstance",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(Il2CppSystem.Type) },
                null);

        private static readonly MethodInfo? ScriptableObjectCreateInstanceManagedMethod =
            typeof(ScriptableObject).GetMethod(
                "CreateInstance",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(Type) },
                null);

        private static MemberAccessor GetOrResolveMemberAccessor(Type type, string memberName)
        {
            var key = (type, memberName);
            if (MemberAccessorCache.TryGetValue(key, out MemberAccessor? cached))
            {
                return cached;
            }

            PropertyInfo? property = ResolveReadableProperty(type, memberName);
            FieldInfo? field = ResolveFieldWithHierarchy(type, memberName);
            // 프로퍼티가 해석됐으면 동일 get_<Name> 메서드를 중복 저장하지 않아 GetValue 실패 시 2중 호출을 막는다.
            MethodInfo? getter = property is null ? ResolveParameterlessGetter(type, memberName) : null;

            MemberAccessor resolved = property is null && field is null && getter is null
                ? MemberAccessor.Empty
                : new MemberAccessor(memberName, property, field, getter);

            MemberAccessorCache.TryAdd(key, resolved);
            return resolved;
        }

        private static PropertyInfo? ResolveReadableProperty(Type type, string memberName)
        {
            for (Type? cur = type; cur is not null; cur = cur.BaseType)
            {
                try
                {
                    PropertyInfo? found = cur.GetProperty(memberName, InstanceMemberFlags | BindingFlags.DeclaredOnly);
                    if (found is not null && found.CanRead && PatchResolutionLogic.SafeGetIndexParameters(found) is { Length: 0 })
                    {
                        return found;
                    }
                }
                catch (AmbiguousMatchException)
                {
                    foreach (PropertyInfo candidate in PatchResolutionLogic.SafeGetProperties(cur, InstanceMemberFlags | BindingFlags.DeclaredOnly))
                    {
                        if (string.Equals(candidate.Name, memberName, StringComparison.Ordinal)
                            && candidate.CanRead
                            && PatchResolutionLogic.SafeGetIndexParameters(candidate) is { Length: 0 })
                        {
                            return candidate;
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static PropertyInfo? ResolveWritableProperty(Type type, string memberName)
        {
            for (Type? cur = type; cur is not null; cur = cur.BaseType)
            {
                try
                {
                    PropertyInfo? found = cur.GetProperty(memberName, InstanceMemberFlags | BindingFlags.DeclaredOnly);
                    if (found is not null && found.CanWrite && PatchResolutionLogic.SafeGetIndexParameters(found) is { Length: 0 })
                    {
                        return found;
                    }
                }
                catch (AmbiguousMatchException)
                {
                    foreach (PropertyInfo candidate in PatchResolutionLogic.SafeGetProperties(cur, InstanceMemberFlags | BindingFlags.DeclaredOnly))
                    {
                        if (string.Equals(candidate.Name, memberName, StringComparison.Ordinal)
                            && candidate.CanWrite
                            && PatchResolutionLogic.SafeGetIndexParameters(candidate) is { Length: 0 })
                        {
                            return candidate;
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static FieldInfo? ResolveFieldWithHierarchy(Type type, string memberName)
        {
            for (Type? cur = type; cur is not null; cur = cur.BaseType)
            {
                try
                {
                    FieldInfo? found = cur.GetField(memberName, InstanceMemberFlags | BindingFlags.DeclaredOnly);
                    if (found is not null)
                    {
                        return found;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static MethodInfo? ResolveParameterlessGetter(Type type, string memberName)
        {
            string getterName = $"get_{memberName}";
            for (Type? cur = type; cur is not null; cur = cur.BaseType)
            {
                try
                {
                    MethodInfo? found = cur.GetMethod(getterName, InstanceMemberFlags | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (found is not null)
                    {
                        return found;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static object? TryGetMemberValue(object instance, Type type, string memberName)
        {
            MemberAccessor accessor = GetOrResolveMemberAccessor(type, memberName);
            return accessor.IsEmpty ? null : accessor.GetValue(instance);
        }

        private static object? TryGetMemberValue(object? instance, params string[] memberNames)
        {
            if (instance is null || memberNames.Length == 0)
            {
                return null;
            }

            Type type = instance.GetType();
            for (int i = 0; i < memberNames.Length; i++)
            {
                MemberAccessor accessor = GetOrResolveMemberAccessor(type, memberNames[i]);
                if (accessor.IsEmpty)
                {
                    continue;
                }

                object? value = accessor.GetValue(instance);
                if (value is not null)
                {
                    return value;
                }
            }

            return null;
        }

        // 업데이트 내성용 타입 기반 멤버 조회:
        // 1) preferredNames 중 하나라도 타입에 존재하면 이름 기반 조회 결과만 돌려준다(런타임 값이 null이어도 타입 스캔 금지).
        // 2) preferredNames가 모두 타입에서 사라졌을 때만(이름 변경 업데이트) expectedTypeShortName에 해당하는
        //    유일한 읽기 가능 프로퍼티/필드를 찾아 캐시하고 [HookPatch][resolve] 경고를 1회 남긴다.
        private static object? TryGetMemberByType(object? instance, string expectedTypeShortName, params string[] preferredNames)
        {
            if (instance is null)
            {
                return null;
            }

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
            if (owner is null || names.Count == 0)
            {
                return false;
            }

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
            PropertyInfo[] properties = PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags);
            FieldInfo[] fields = PatchResolutionLogic.SafeGetFields(type, InstanceMemberFlags);

            MemberSetter? exactMatch = FindSetterInMembers(properties, fields, names, exact: true);
            if (exactMatch is not null)
            {
                return exactMatch;
            }

            MemberSetter? partialMatch = FindSetterInMembers(properties, fields, names, exact: false);
            if (partialMatch is not null)
            {
                return partialMatch;
            }

            MethodInfo[] methods = PatchResolutionLogic.SafeGetMethods(type, InstanceMemberFlags);
            foreach (MethodInfo method in methods)
            {
                if (!method.IsGenericMethod
                    && method.Name.StartsWith("set_", StringComparison.Ordinal)
                    && PatchResolutionLogic.SafeGetParameterCount(method) == 1
                    && NameMatchesAny(method.Name, names))
                {
                    return new MemberSetter(null, null, method);
                }
            }

            // 마지막 폴백은 "Set"으로 시작하는 1인자 메서드(SetBeatInfo 등)만 본다. 예전엔 이름에 후보를 "포함"하는
            // 아무 1인자 메서드나 골라, 업데이트로 멤버가 사라지면 "notes"가 RemoveNotes(x)에, "owner"가 AddOwner(x)에
            // 걸려 세터 대신 부작용 있는 메서드를 호출할 수 있었다.
            foreach (MethodInfo method in methods)
            {
                if (!method.IsGenericMethod
                    && method.Name.StartsWith("Set", StringComparison.OrdinalIgnoreCase)
                    && !method.Name.StartsWith("set_", StringComparison.Ordinal)
                    && PatchResolutionLogic.SafeGetParameterCount(method) == 1
                    && NameMatchesAny(method.Name, names))
                {
                    if (LogOnce($"setter.method.{type.FullName}.{GetCandidatesKey(names)}"))
                    {
                        MelonLogger.Warning($"[HookPatch][resolve] {type.FullName} 에서 쓰기 가능한 멤버({GetCandidatesKey(names)})를 못 찾아 메서드 {method.Name}(1인자)로 값을 넣습니다.");
                    }

                    return new MemberSetter(null, null, method);
                }
            }

            return MemberSetter.Empty;
        }

        private static MemberSetter? FindSetterInMembers(
            PropertyInfo[] properties,
            FieldInfo[] fields,
            IReadOnlyList<string> names,
            bool exact)
        {
            // 멤버 이름 정규화(밑줄 제거 + 소문자)는 후보 수와 무관하게 멤버당 1회만 한다.
            var writableProperties = new List<(PropertyInfo Member, string Normalized)>(properties.Length);
            foreach (PropertyInfo property in properties)
            {
                if (property.CanWrite
                    && PatchResolutionLogic.SafeGetIndexParameters(property) is { Length: 0 }
                    && (exact || !IsCompilerBackingMember(property.Name)))
                {
                    writableProperties.Add((property, NormalizeMemberName(property.Name)));
                }
            }

            for (int i = 0; i < names.Count; i++)
            {
                foreach ((PropertyInfo property, string normalized) in writableProperties)
                {
                    if (NormalizedNameMatches(normalized, names[i], exact))
                    {
                        return new MemberSetter(property, null, null);
                    }
                }
            }

            var writableFields = new List<(FieldInfo Member, string Normalized)>(fields.Length);
            foreach (FieldInfo field in fields)
            {
                if (!field.IsInitOnly && (exact || !IsCompilerBackingMember(field.Name)))
                {
                    writableFields.Add((field, NormalizeMemberName(field.Name)));
                }
            }

            for (int i = 0; i < names.Count; i++)
            {
                foreach ((FieldInfo field, string normalized) in writableFields)
                {
                    if (NormalizedNameMatches(normalized, names[i], exact))
                    {
                        return new MemberSetter(null, field, null);
                    }
                }
            }

            return null;
        }
    }
}
