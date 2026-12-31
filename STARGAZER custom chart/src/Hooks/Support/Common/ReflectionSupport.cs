using System;
using System.Collections.Concurrent;
using System.Reflection;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private const BindingFlags InstanceMemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static string FormatExceptionMessage(Exception ex)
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

            if (value is UnityEngine.Object unityObj && unityObj == null)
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

        private static PropertyInfo? ResolveReadableProperty(Type type, string memberName) =>
            ResolveIndexlessProperty(type, memberName, requireWritable: false);

        private static PropertyInfo? ResolveWritableProperty(Type type, string memberName) =>
            ResolveIndexlessProperty(type, memberName, requireWritable: true);

        private static PropertyInfo? ResolveIndexlessProperty(Type type, string memberName, bool requireWritable)
        {
            for (Type? cur = type; cur is not null; cur = cur.BaseType)
            {
                try
                {
                    PropertyInfo? found = cur.GetProperty(memberName, InstanceMemberFlags | BindingFlags.DeclaredOnly);
                    if (found is not null
                        && (requireWritable ? found.CanWrite : found.CanRead)
                        && PatchResolutionLogic.SafeGetIndexParameters(found) is { Length: 0 })
                    {
                        return found;
                    }
                }
                catch (AmbiguousMatchException)
                {
                    foreach (PropertyInfo candidate in PatchResolutionLogic.SafeGetProperties(cur, InstanceMemberFlags | BindingFlags.DeclaredOnly))
                    {
                        if (string.Equals(candidate.Name, memberName, StringComparison.Ordinal)
                            && (requireWritable ? candidate.CanWrite : candidate.CanRead)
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
            object? aliveInstance = UnwrapAliveIl2Cpp(instance);
            if (aliveInstance is null || memberNames.Length == 0)
            {
                return null;
            }
            instance = aliveInstance;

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
    }
}
