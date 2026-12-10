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
        private static object? InstantiateIl2CppObject(Type type)
        {
            if (InstantiatorCache.TryGetValue(type, out Func<object?>? cachedFactory))
            {
                if (cachedFactory is null)
                {
                    return null;
                }

                try
                {
                    return cachedFactory();
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[Instantiate] Cached factory failed for {type.Name}: {ex.Message}");
                    return null;
                }
            }

            // 시도 1: ScriptableObject.CreateInstance(Il2CppSystem.Type) / (System.Type)
            if (typeof(ScriptableObject).IsAssignableFrom(type))
            {
                if (ScriptableObjectCreateInstanceIl2CppMethod is not null)
                {
                    try
                    {
                        Il2CppSystem.Type? il2CppType = Il2CppInterop.Runtime.Il2CppType.From(type, throwOnFailure: false);
                        if (il2CppType is not null)
                        {
                            object? obj = ScriptableObjectCreateInstanceIl2CppMethod.Invoke(null, new object[] { il2CppType });
                            if (obj is not null)
                            {
                                LogInstantiateStrategyOnce(type, "ScriptableObject.CreateInstance(Il2CppSystem.Type)");
                                Il2CppSystem.Type capturedIl2CppType = il2CppType;
                                InstantiatorCache.TryAdd(type, () =>
                                    ScriptableObjectCreateInstanceIl2CppMethod.Invoke(null, new object[] { capturedIl2CppType }));
                                return obj;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[Instantiate] ScriptableObject.CreateInstance(Il2CppSystem.Type) failed for {type.Name}: {FormatExceptionMessage(ex)}");
                    }
                }

                if (ScriptableObjectCreateInstanceManagedMethod is not null)
                {
                    try
                    {
                        object? obj = ScriptableObjectCreateInstanceManagedMethod.Invoke(null, new object[] { type });
                        if (obj is not null)
                        {
                            LogInstantiateStrategyOnce(type, "ScriptableObject.CreateInstance(System.Type)");
                            InstantiatorCache.TryAdd(type, () => ScriptableObjectCreateInstanceManagedMethod.Invoke(null, new object[] { type }));
                            return obj;
                        }
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[Instantiate] ScriptableObject.CreateInstance(System.Type) failed for {type.Name}: {FormatExceptionMessage(ex)}");
                    }
                }
            }

            // 시도 2: 매개변수 없는 생성자 (public 또는 non-public)
            try
            {
                ConstructorInfo? paramCtor = type.GetConstructor(InstanceMemberFlags, null, Type.EmptyTypes, null);
                if (paramCtor is not null)
                {
                    object obj = paramCtor.Invoke(null);
                    LogInstantiateStrategyOnce(type, "empty constructor");
                    InstantiatorCache.TryAdd(type, () => paramCtor.Invoke(null));
                    return obj;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Instantiate] Empty constructor failed for {type.Name}: {ex.Message}");
            }

            // 시도 3: Activator.CreateInstance
            try
            {
                object? obj = Activator.CreateInstance(type);
                if (obj is not null)
                {
                    LogInstantiateStrategyOnce(type, "Activator.CreateInstance");
                    InstantiatorCache.TryAdd(type, () => Activator.CreateInstance(type));
                    return obj;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Instantiate] Activator.CreateInstance failed for {type.Name}: {ex.Message}");
            }

            // 시도 4: 디버깅용 생성자 출력
            try
            {
                ConstructorInfo[] ctors = PatchResolutionLogic.SafeGetConstructors(type, InstanceMemberFlags);
                MelonLogger.Msg($"[Instantiate] Available constructors for {type.FullName}: {ctors.Length}");
                foreach (ConstructorInfo ctor in ctors)
                {
                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(ctor);
                    string paramsText;
                    if (parameters is null)
                    {
                        paramsText = "?";
                    }
                    else
                    {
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
                        paramsText = sb.ToString();
                    }
                    MelonLogger.Msg($"  Ctor: {type.Name}({paramsText})");
                }
            }
            catch
            {
            }

            InstantiatorCache.TryAdd(type, null);
            return null;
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
