using System;
using System.Reflection;
using System.Text;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static void LogInstantiateStrategyOnce(Type type, string strategy)
        {
            if (LogOnce($"Instantiate.{type.FullName}.{strategy}"))
            {
                MelonLogger.Msg($"[Instantiate] Created {type.Name} using {strategy} (이 조합은 처음 1회만 기록합니다)");
            }
        }

        // IL2CPP 래퍼 타입의 빈 인스턴스 생성을 타입별로 캐시해 반복 생성 비용을 줄인다.
        // 순서: ScriptableObject.CreateInstance(IL2CPP 타입 → 관리 타입) → 빈 생성자 → Activator. 처음 성공한 방법을 기억한다.
        private static object? InstantiateIl2CppObject(Type type)
        {
            if (InstantiatorCache.TryGetValue(type, out Func<object?>? cachedFactory))
            {
                return InvokeCachedFactory(type, cachedFactory);
            }

            if (typeof(ScriptableObject).IsAssignableFrom(type) && TryCreateScriptableObject(type, out object? created))
            {
                return created;
            }

            if (TryInstantiate(type, "empty constructor", "Empty constructor", () => CreateEmptyConstructorFactory(type), out created)
                || TryInstantiate(type, "Activator.CreateInstance", "Activator.CreateInstance", () => () => Activator.CreateInstance(type), out created))
            {
                return created;
            }

            LogAvailableConstructors(type);
            InstantiatorCache.TryAdd(type, null);
            return null;
        }

        private static object? InvokeCachedFactory(Type type, Func<object?>? factory)
        {
            if (factory is null)
            {
                return null;
            }

            try
            {
                return factory();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Instantiate] Cached factory failed for {type.Name}: {ex.Message}");
                return null;
            }
        }

        private static bool TryCreateScriptableObject(Type type, out object? created)
        {
            const string Il2CppStrategy = "ScriptableObject.CreateInstance(Il2CppSystem.Type)";
            const string ManagedStrategy = "ScriptableObject.CreateInstance(System.Type)";
            return TryInstantiate(type, Il2CppStrategy, Il2CppStrategy, () => CreateIl2CppScriptableObjectFactory(type), out created)
                || TryInstantiate(type, ManagedStrategy, ManagedStrategy, () => CreateManagedScriptableObjectFactory(type), out created);
        }

        private static Func<object?>? CreateIl2CppScriptableObjectFactory(Type type)
        {
            MethodInfo? method = ScriptableObjectCreateInstanceIl2CppMethod;
            if (method is null)
            {
                return null;
            }

            Il2CppSystem.Type? il2CppType = Il2CppInterop.Runtime.Il2CppType.From(type, throwOnFailure: false);
            if (il2CppType is null)
            {
                return null;
            }

            object[] args = { il2CppType };
            return () => method.Invoke(null, args);
        }

        private static Func<object?>? CreateManagedScriptableObjectFactory(Type type)
        {
            MethodInfo? method = ScriptableObjectCreateInstanceManagedMethod;
            if (method is null)
            {
                return null;
            }

            object[] args = { type };
            return () => method.Invoke(null, args);
        }

        private static Func<object?>? CreateEmptyConstructorFactory(Type type)
        {
            ConstructorInfo? constructor = type.GetConstructor(InstanceMemberFlags, null, Type.EmptyTypes, null);
            return constructor is null ? null : () => constructor.Invoke(null);
        }

        // 한 가지 생성 방법을 시도한다. 성공하면 그 방법을 기억하고, 쓸 수 없거나(null) 실패하면 false로 다음 방법에 넘긴다.
        private static bool TryInstantiate(Type type, string strategy, string failureLabel, Func<Func<object?>?> createFactory, out object? created)
        {
            created = null;
            try
            {
                Func<object?>? factory = createFactory();
                created = factory?.Invoke();
                if (factory is null || created is null)
                {
                    return false;
                }

                LogInstantiateStrategyOnce(type, strategy);
                InstantiatorCache.TryAdd(type, factory);
                return true;
            }
            catch (Exception ex)
            {
                created = null;
                MelonLogger.Warning($"[Instantiate] {failureLabel} failed for {type.Name}: {FormatExceptionMessage(ex)}");
                return false;
            }
        }

        // 어떤 방법으로도 만들지 못했을 때 진단용으로 생성자 목록을 남긴다.
        private static void LogAvailableConstructors(Type type)
        {
            try
            {
                ConstructorInfo[] ctors = PatchResolutionLogic.SafeGetConstructors(type, InstanceMemberFlags);
                MelonLogger.Msg($"[Instantiate] Available constructors for {type.FullName}: {ctors.Length}");
                foreach (ConstructorInfo ctor in ctors)
                {
                    MelonLogger.Msg($"  Ctor: {type.Name}({DescribeParameters(PatchResolutionLogic.SafeGetParameters(ctor))})");
                }
            }
            catch
            {
            }
        }

        private static string DescribeParameters(ParameterInfo[]? parameters)
        {
            if (parameters is null)
            {
                return "?";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(parameters[i].ParameterType.FullName);
                sb.Append(' ');
                sb.Append(parameters[i].Name);
            }

            return sb.ToString();
        }

        private static bool TryInvokeSingleArgCallback(object? callback, object? arg, string logTag)
        {
            object? aliveCallback = UnwrapAliveIl2Cpp(callback);
            if (aliveCallback is null)
            {
                return false;
            }
            callback = aliveCallback;

            try
            {
                Type callbackType = callback.GetType();
                (MethodInfo? invoke, Action<object, object?>? fastInvoke) = CallbackInvokeCache.GetOrAdd(callbackType, static type =>
                {
                    foreach (MethodInfo candidate in PatchResolutionLogic.SafeGetMethods(type, BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (string.Equals(candidate.Name, "Invoke", StringComparison.Ordinal)
                            && PatchResolutionLogic.SafeGetParameterCount(candidate) == 1)
                        {
                            return (candidate, CompiledMemberHelper.BuildSingleObjectArgMethod(candidate));
                        }
                    }
                    return (null, null);
                });

                if (invoke is null)
                {
                    MelonLogger.Warning($"[{logTag}] 콜백 객체에서 Invoke 메서드를 찾지 못했습니다.");
                    return false;
                }

                if (fastInvoke is not null)
                {
                    fastInvoke(callback, arg);
                }
                else
                {
                    invoke.Invoke(callback, new[] { arg });
                }
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[{logTag}] Failed to invoke callback: {FormatExceptionMessage(ex)}");
                return false;
            }
        }
    }
}
