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

            PropertyInfo? countProp = FindCountProperty(type);
            MethodInfo[] methods = PatchResolutionLogic.SafeGetMethods(type, InstanceMemberFlags);
            MethodInfo? getItemMethod = FindExactCollectionMethod(type, methods, "get_Item", SingleIntParamTypes);
            MethodInfo? clearMethod = FindExactCollectionMethod(type, methods, "Clear", Type.EmptyTypes);
            MethodInfo? addMethod = FindCollectionMethod(methods, "Add", 1, firstParamType: null);
            Type? addItemType = addMethod is not null && PatchResolutionLogic.SafeGetParameters(addMethod) is { Length: 1 } addParams
                ? addParams[0].ParameterType
                : null;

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

        private static PropertyInfo? FindCountProperty(Type type)
        {
            try
            {
                return type.GetProperty("Count", InstanceMemberFlags)
                    ?? type.GetProperty("Length", InstanceMemberFlags);
            }
            catch
            {
                // 같은 이름이 여럿이거나 못 읽는 형식이 섞여 있으면 하나씩 확인한다.
                return Array.Find(PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags), static p =>
                    p.CanRead && PatchResolutionLogic.SafeGetIndexParameters(p) is { Length: 0 } && p.Name is "Count" or "Length");
            }
        }

        private static MethodInfo? FindExactCollectionMethod(Type type, MethodInfo[] methods, string name, Type[] parameters)
        {
            try
            {
                return type.GetMethod(name, InstanceMemberFlags, null, parameters, null);
            }
            catch
            {
                return FindCollectionMethod(methods, name, parameters.Length, parameters.Length > 0 ? parameters[0] : null);
            }
        }

        private static MethodInfo? FindCollectionMethod(MethodInfo[] methods, string name, int paramCount, Type? firstParamType)
        {
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (!string.Equals(method.Name, name, StringComparison.Ordinal))
                {
                    continue;
                }

                if (firstParamType is not null)
                {
                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(method);
                    if (parameters is { Length: 1 } && parameters[0].ParameterType == firstParamType)
                    {
                        return method;
                    }
                }
                else if (PatchResolutionLogic.SafeGetParameterCount(method) == paramCount)
                {
                    return method;
                }
            }

            return null;
        }

        // 관리 열거자를 먼저 쓰고, 열거자를 얻지 못하는 IL2CPP 컬렉션은 Count·get_Item으로 읽는다.
        private static IEnumerable<object?> EnumerateCollectionItems(object collectionValue, int maxCount)
        {
            object? collection = UnwrapAliveIl2Cpp(collectionValue);
            if (collection is null || maxCount <= 0)
            {
                return Array.Empty<object?>();
            }

            return TryGetEnumerator(collection) is { } enumerator
                ? EnumerateWithEnumerator(enumerator, maxCount)
                : EnumerateByIndex(collection, maxCount);
        }

        private static System.Collections.IEnumerator? TryGetEnumerator(object collection)
        {
            try
            {
                return (collection as System.Collections.IEnumerable)?.GetEnumerator();
            }
            catch
            {
                return null;
            }
        }

        // 도중에 예외가 나면 그때까지 읽은 항목만 돌려주고 끝낸다.
        private static IEnumerable<object?> EnumerateWithEnumerator(System.Collections.IEnumerator enumerator, int maxCount)
        {
            try
            {
                for (int count = 0; count < maxCount && TryMoveNext(enumerator, out object? current); count++)
                {
                    yield return current;
                }
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }
        }

        private static bool TryMoveNext(System.Collections.IEnumerator enumerator, out object? current)
        {
            current = null;
            try
            {
                if (!enumerator.MoveNext())
                {
                    return false;
                }

                current = enumerator.Current;
                return true;
            }
            catch
            {
                return false;
            }
        }

        // 읽지 못한 항목은 건너뛰고 다음 번호로 넘어간다.
        private static IEnumerable<object?> EnumerateByIndex(object collection, int maxCount)
        {
            CollectionAccessor accessor = GetCollectionAccessor(collection.GetType());
            if (accessor.CountProp is null || accessor.GetItemMethod is null)
            {
                yield break;
            }

            int limit = Math.Min(maxCount, ReadCount(collection, accessor) ?? 0);
            object[]? indexArgs = accessor.FastGetItem is null ? new object[1] : null;
            for (int i = 0; i < limit; i++)
            {
                if (TryReadItem(collection, accessor, i, indexArgs, out object? item))
                {
                    yield return item;
                }
            }
        }

        private static bool TryReadItem(object collection, CollectionAccessor accessor, int index, object[]? indexArgs, out object? item)
        {
            item = null;
            try
            {
                if (accessor.FastGetItem is not null)
                {
                    item = accessor.FastGetItem(collection, index);
                    return true;
                }

                indexArgs![0] = index;
                item = accessor.GetItemMethod!.Invoke(collection, indexArgs);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // 컴파일한 접근자를 먼저 쓰고, 실패하면 리플렉션으로 다시 읽는다.
        private static int? ReadCount(object collection, CollectionAccessor accessor)
        {
            if (accessor.FastCount is not null)
            {
                try
                {
                    return accessor.FastCount(collection);
                }
                catch
                {
                }
            }

            try
            {
                object? count = accessor.CountProp?.GetValue(collection);
                return count is null ? null : Convert.ToInt32(count, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        private static int? TryGetCollectionCount(object? value)
        {
            return UnwrapAliveIl2Cpp(value) switch
            {
                null => null,
                Array array => array.Length,
                System.Collections.ICollection collection => collection.Count,
                var alive => ReadCount(alive, GetCollectionAccessor(alive.GetType())),
            };
        }
    }
}
