using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private sealed class CollectionAccessor
        {
            public CollectionAccessor(
                PropertyInfo? countProp,
                MethodInfo? getItemMethod,
                MethodInfo? addMethod,
                Type? addItemType,
                MethodInfo? clearMethod,
                Func<object, int>? fastCount,
                Func<object, int, object?>? fastGetItem,
                Action<object, object?>? fastAdd,
                Action<object>? fastClear)
            {
                CountProp = countProp;
                GetItemMethod = getItemMethod;
                AddMethod = addMethod;
                AddItemType = addItemType;
                ClearMethod = clearMethod;
                FastCount = fastCount;
                FastGetItem = fastGetItem;
                FastAdd = fastAdd;
                FastClear = fastClear;
            }

            public PropertyInfo? CountProp { get; }
            public MethodInfo? GetItemMethod { get; }
            public MethodInfo? AddMethod { get; }
            public Type? AddItemType { get; }
            public MethodInfo? ClearMethod { get; }
            public Func<object, int>? FastCount { get; }
            public Func<object, int, object?>? FastGetItem { get; }
            public Action<object, object?>? FastAdd { get; }
            public Action<object>? FastClear { get; }
        }

        private static readonly Type[] SingleIntParamTypes = { typeof(int) };

        private static readonly ConcurrentDictionary<Type, CollectionAccessor> CollectionAccessorCache =
            new ConcurrentDictionary<Type, CollectionAccessor>();

        private static CollectionAccessor GetCollectionAccessor(Type type)
        {
            if (CollectionAccessorCache.TryGetValue(type, out CollectionAccessor? cached))
            {
                return cached;
            }

            PropertyInfo? countProp = null;
            try
            {
                countProp = type.GetProperty("Count", InstanceMemberFlags)
                    ?? type.GetProperty("Length", InstanceMemberFlags);
            }
            catch
            {
                PropertyInfo[] props = PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags);
                for (int i = 0; i < props.Length; i++)
                {
                    PropertyInfo p = props[i];
                    if (p.CanRead && PatchResolutionLogic.SafeGetIndexParameters(p) is { Length: 0 }
                        && (string.Equals(p.Name, "Count", StringComparison.Ordinal) || string.Equals(p.Name, "Length", StringComparison.Ordinal)))
                    {
                        countProp = p;
                        break;
                    }
                }
            }

            MethodInfo[] methods = PatchResolutionLogic.SafeGetMethods(type, InstanceMemberFlags);

            MethodInfo? getItemMethod = null;
            try
            {
                getItemMethod = type.GetMethod("get_Item", InstanceMemberFlags, null, SingleIntParamTypes, null);
            }
            catch
            {
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (string.Equals(m.Name, "get_Item", StringComparison.Ordinal)
                        && PatchResolutionLogic.SafeGetParameters(m) is { Length: 1 } p
                        && p[0].ParameterType == typeof(int))
                    {
                        getItemMethod = m;
                        break;
                    }
                }
            }

            MethodInfo? addMethod = null;
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (string.Equals(m.Name, "Add", StringComparison.Ordinal)
                    && PatchResolutionLogic.SafeGetParameterCount(m) == 1)
                {
                    addMethod = m;
                    break;
                }
            }
            Type? addItemType = addMethod is not null && PatchResolutionLogic.SafeGetParameters(addMethod) is { Length: 1 } addParams
                ? addParams[0].ParameterType
                : null;

            MethodInfo? clearMethod = null;
            try
            {
                clearMethod = type.GetMethod("Clear", InstanceMemberFlags, null, Type.EmptyTypes, null);
            }
            catch
            {
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (string.Equals(m.Name, "Clear", StringComparison.Ordinal)
                        && PatchResolutionLogic.SafeGetParameterCount(m) == 0)
                    {
                        clearMethod = m;
                        break;
                    }
                }
            }

            var resolved = new CollectionAccessor(
                countProp,
                getItemMethod,
                addMethod,
                addItemType,
                clearMethod,
                CompiledMemberHelper.BuildIntGetter(countProp),
                CompiledMemberHelper.BuildIntIndexerGetter(getItemMethod),
                CompiledMemberHelper.BuildCollectionAdd(addMethod),
                CompiledMemberHelper.BuildCollectionClear(clearMethod));
            CollectionAccessorCache.TryAdd(type, resolved);
            return resolved;
        }

        private static IEnumerable<object?> EnumerateCollectionItems(object collectionValue, int maxCount)
        {
            object? aliveCollection = UnwrapAliveIl2Cpp(collectionValue);
            if (aliveCollection is null || maxCount <= 0)
            {
                yield break;
            }
            collectionValue = aliveCollection;

            if (collectionValue is System.Collections.IEnumerable enumerable)
            {
                int count = 0;
                System.Collections.IEnumerator? enumerator = null;
                try
                {
                    enumerator = enumerable.GetEnumerator();
                }
                catch
                {
                    enumerator = null;
                }

                if (enumerator is not null)
                {
                    try
                    {
                        while (count < maxCount)
                        {
                            bool moved;
                            try
                            {
                                moved = enumerator.MoveNext();
                            }
                            catch
                            {
                                break;
                            }

                            if (!moved)
                            {
                                break;
                            }

                            object? current;
                            try
                            {
                                current = enumerator.Current;
                            }
                            catch
                            {
                                break;
                            }

                            count++;
                            yield return current;
                        }
                    }
                    finally
                    {
                        (enumerator as IDisposable)?.Dispose();
                    }

                    yield break;
                }
            }

            CollectionAccessor accessor = GetCollectionAccessor(collectionValue.GetType());
            if (accessor.CountProp is null || accessor.GetItemMethod is null)
            {
                yield break;
            }

            int reflectedCount;
            if (accessor.FastCount is not null)
            {
                try
                {
                    reflectedCount = accessor.FastCount(collectionValue);
                }
                catch
                {
                    yield break;
                }
            }
            else
            {
                object? countObj;
                try
                {
                    countObj = accessor.CountProp.GetValue(collectionValue);
                }
                catch
                {
                    yield break;
                }

                if (countObj is null)
                {
                    yield break;
                }

                try
                {
                    reflectedCount = Convert.ToInt32(countObj);
                }
                catch
                {
                    yield break;
                }
            }

            int limit = Math.Min(maxCount, reflectedCount);
            if (limit <= 0)
            {
                yield break;
            }

            Func<object, int, object?>? fastGetItem = accessor.FastGetItem;
            object[]? indexArgs = fastGetItem is null ? new object[1] : null;
            for (int i = 0; i < limit; i++)
            {
                object? item;
                try
                {
                    if (fastGetItem is not null)
                    {
                        item = fastGetItem(collectionValue, i);
                    }
                    else
                    {
                        indexArgs![0] = i;
                        item = accessor.GetItemMethod.Invoke(collectionValue, indexArgs);
                    }
                }
                catch
                {
                    continue;
                }

                yield return item;
            }
        }

        private static int? TryGetCollectionCount(object? value)
        {
            value = UnwrapAliveIl2Cpp(value);
            if (value is null)
            {
                return null;
            }

            if (value is Array array)
            {
                return array.Length;
            }

            if (value is System.Collections.ICollection collection)
            {
                return collection.Count;
            }

            CollectionAccessor accessor = GetCollectionAccessor(value.GetType());
            if (accessor.FastCount is not null)
            {
                try
                {
                    return accessor.FastCount(value);
                }
                catch
                {
                }
            }

            if (accessor.CountProp is null)
            {
                return null;
            }

            try
            {
                object? countValue = accessor.CountProp.GetValue(value);
                if (countValue is not null)
                {
                    return Convert.ToInt32(countValue);
                }
            }
            catch
            {
            }

            return null;
        }
    }
}
