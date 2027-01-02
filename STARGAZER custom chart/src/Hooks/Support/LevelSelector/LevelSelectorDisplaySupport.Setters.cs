using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static readonly string[] LevelUnitSetterCandidates = { "Set", "SetLevel", "FetchLevelText", "SetText" };
        private static readonly string[] LevelItemSetterCandidates = { "FetchLevelText", "SetLevelText", "Set", "SetText" };
        private static readonly string[] TextProviderSetterCandidates = { "DoTextSetter", "SetText", "Set" };

        private static readonly ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, string>? FastInvoke)> LevelUnitSetterCache = new();
        private static readonly ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, string>? FastInvoke)> LevelItemSetterCache = new();
        private static readonly ConcurrentDictionary<Type, (MethodInfo? Setter, Action<object, string>? FastSetter, PropertyInfo? TextProp, Action<object, object?>? FastTextPropSetter)> TextProviderSetterCache = new();

        [ThreadStatic]
        private static object?[]? _singleStringArgBuffer;

        private static void InvokeSingleStringSetter(MethodInfo? method, Action<object, string>? fastInvoke, object target, string value)
        {
            if (fastInvoke is not null)
            {
                fastInvoke(target, value);
                return;
            }

            object?[] buffer = _singleStringArgBuffer ??= new object?[1];
            buffer[0] = value;
            try
            {
                method!.Invoke(target, buffer);
            }
            finally
            {
                buffer[0] = null;
            }
        }

        private static MethodInfo? ResolveSingleStringSetterMethod(Type type, IReadOnlyList<string> candidates)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            for (int i = 0; i < candidates.Count; i++)
            {
                string candidate = candidates[i];
                MethodInfo? found;
                try
                {
                    found = type.GetMethod(candidate, flags, null, SingleStringParamTypes, null);
                }
                catch (AmbiguousMatchException)
                {
                    try
                    {
                        found = type.GetMethod(candidate, flags | BindingFlags.DeclaredOnly, null, SingleStringParamTypes, null);
                    }
                    catch
                    {
                        found = null;
                    }
                }
                catch
                {
                    found = null;
                }

                if (found is not null)
                {
                    if (i > 0 && LogOnce($"setter.resolve.{type.FullName}.{candidates[0]}"))
                    {
                        MelonLogger.Warning($"[HookPatch][resolve] {type.FullName}.{candidates[0]}(string) 대신 대체 세터 '{found.Name}(string)' 으로 연결합니다.");
                    }

                    return found;
                }
            }

            return null;
        }

        private static bool TryInvokeCachedStringSetter(
            object target,
            string value,
            ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, string>? FastInvoke)> cache,
            string[] candidates,
            string failLogKeyPrefix,
            string failLabel)
        {
            Type type = target.GetType();
            try
            {
                (MethodInfo? setter, Action<object, string>? fastInvoke) = cache.GetOrAdd(
                    type,
                    t =>
                    {
                        MethodInfo? method = ResolveSingleStringSetterMethod(t, candidates);
                        return (method, CompiledMemberHelper.BuildSingleStringMethod(method));
                    });

                if (setter is null && fastInvoke is null)
                {
                    return false;
                }

                InvokeSingleStringSetter(setter, fastInvoke, target, value);
                return true;
            }
            catch (Exception ex)
            {
                // 곡 선택 커서 이동마다 불리는 경로라 같은 실패를 반복해 찍지 않는다.
                if (LogOnce($"{failLogKeyPrefix}.{type.FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel] {failLabel} 호출 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
                return false;
            }
        }

        private static bool TryInvokeLevelUnitSet(object levelUnit, string levelValue) =>
            TryInvokeCachedStringSetter(
                levelUnit,
                levelValue,
                LevelUnitSetterCache,
                LevelUnitSetterCandidates,
                "CustomLevel.LevelUnitSetFail",
                "LevelUnit.Set");

        private static bool TryInvokeFetchLevelText(object levelItem, string levelValue) =>
            TryInvokeCachedStringSetter(
                levelItem,
                levelValue,
                LevelItemSetterCache,
                LevelItemSetterCandidates,
                "CustomLevel.FetchLevelTextFail",
                "FetchLevelText");

        private static bool TrySetTextProviderText(object textProvider, string value)
        {
            Type type = textProvider.GetType();
            (MethodInfo? setter, Action<object, string>? fastSetter, PropertyInfo? textProp, Action<object, object?>? fastTextPropSetter) =
                TextProviderSetterCache.GetOrAdd(
                    type,
                    static t =>
                    {
                        MethodInfo? resolvedSetter = ResolveSingleStringSetterMethod(t, TextProviderSetterCandidates);
                        PropertyInfo? resolvedProp = ResolveWritableProperty(t, "Text") ?? ResolveWritableProperty(t, "text");
                        return (
                            resolvedSetter,
                            CompiledMemberHelper.BuildSingleStringMethod(resolvedSetter),
                            resolvedProp,
                            CompiledMemberHelper.BuildObjectSetter(resolvedProp, null));
                    });

            // textChain까지 전파하는 게임 자체 세터를 우선 사용한다.
            try
            {
                if (setter is not null || fastSetter is not null)
                {
                    InvokeSingleStringSetter(setter, fastSetter, textProvider, value);
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (LogOnce($"CustomLevel.DoTextSetterFail.{type.FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel][Play] DoTextSetter 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
            }

            try
            {
                if (fastTextPropSetter is not null)
                {
                    fastTextPropSetter(textProvider, value);
                    return true;
                }

                if (textProp is not null && textProp.CanWrite)
                {
                    textProp.SetValue(textProvider, value);
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (LogOnce($"CustomLevel.TextPropFail.{type.FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel][Play] Text 프로퍼티 쓰기 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
            }

            return false;
        }
    }
}
