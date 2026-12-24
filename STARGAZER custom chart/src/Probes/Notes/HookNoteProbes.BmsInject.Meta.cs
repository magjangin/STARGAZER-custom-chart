using System;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static class CompiledMemberHelper
        {
            public static Func<object?>? BuildDefaultCtor(ConstructorInfo? ctor)
            {
                if (ctor is null)
                {
                    return null;
                }

                try
                {
                    NewExpression newExpr = Expression.New(ctor);
                    Expression boxed = Expression.Convert(newExpr, typeof(object));
                    return Expression.Lambda<Func<object?>>(boxed).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Func<object, object?>? BuildSingleArgCtor(ConstructorInfo? ctor)
            {
                if (ctor is null)
                {
                    return null;
                }

                try
                {
                    ParameterInfo[]? p = PatchResolutionLogic.SafeGetParameters(ctor);
                    if (p is not { Length: 1 })
                    {
                        return null;
                    }

                    ParameterExpression arg = Expression.Parameter(typeof(object), "arg");
                    NewExpression newExpr = Expression.New(ctor, Expression.Convert(arg, p[0].ParameterType));
                    return Expression.Lambda<Func<object, object?>>(Expression.Convert(newExpr, typeof(object)), arg).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Func<object, string, object, object?>? BuildNoteCtor3(ConstructorInfo? ctor)
            {
                if (ctor is null)
                {
                    return null;
                }

                try
                {
                    ParameterInfo[]? p = PatchResolutionLogic.SafeGetParameters(ctor);
                    if (p is not { Length: 3 })
                    {
                        return null;
                    }

                    ParameterExpression p0 = Expression.Parameter(typeof(object), "area");
                    ParameterExpression p1 = Expression.Parameter(typeof(string), "laneUid");
                    ParameterExpression p2 = Expression.Parameter(typeof(object), "beatInfo");
                    NewExpression newExpr = Expression.New(
                        ctor,
                        Expression.Convert(p0, p[0].ParameterType),
                        Expression.Convert(p1, p[1].ParameterType),
                        Expression.Convert(p2, p[2].ParameterType));
                    return Expression.Lambda<Func<object, string, object, object?>>(
                        Expression.Convert(newExpr, typeof(object)), p0, p1, p2).Compile();
                }
                catch
                {
                    return null;
                }
            }

            // BeatInfo.BeatSplit/BeatIndex 같은 정수 멤버는 이름으로만 찾는다. 업데이트로 멤버 타입이 int에서 short/long/float 등
            // 다른 숫자형으로 바뀌면 예전에는 빠른 세터가 만들어지지 않고 리플렉션 SetValue(int)도 축소 변환에서 실패해
            // 마디 박자 정보가 통째로 빠졌다. 숫자 기본형이면 Expression.Convert로 맞춰 쓴다(IsNumericPrimitive).
            public static Action<object, int>? BuildIntSetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    // 값 타입(struct BeatInfo 등)은 Expression.Convert로 언박싱하면 임시 복사본만 수정되어
                    // 원본 boxed object 값이 0으로 남는다. FieldInfo/PropertyInfo.SetValue 폴백을 쓰도록 null을 반환한다.
                    if (field is not null && !field.IsInitOnly && !field.IsLiteral && !field.IsStatic && IsNumericPrimitive(field.FieldType) && field.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(int), "val");
                        MemberExpression member = Expression.Field(Expression.Convert(inst, field.DeclaringType), field);
                        return Expression.Lambda<Action<object, int>>(Expression.Assign(member, CoerceInt(val, field.FieldType)), inst, val).Compile();
                    }

                    if (prop is not null && prop.CanWrite && IsNumericPrimitive(prop.PropertyType) && prop.SetMethod is { IsStatic: false } setter && prop.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(int), "val");
                        MethodCallExpression call = Expression.Call(Expression.Convert(inst, prop.DeclaringType), setter, CoerceInt(val, prop.PropertyType));
                        return Expression.Lambda<Action<object, int>>(call, inst, val).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            internal static bool IsNumericPrimitive(Type type) =>
                type.IsPrimitive && type != typeof(bool) && type != typeof(char) && type != typeof(IntPtr) && type != typeof(UIntPtr);

            private static Expression CoerceInt(ParameterExpression intValue, Type target) =>
                target == typeof(int) ? intValue : Expression.Convert(intValue, target);

            // 리플렉션 폴백용: 멤버 타입이 int가 아닌 숫자형이면 값을 그 타입으로 바꿔 SetValue의 축소 변환 실패를 피한다.
            internal static object CoerceIntForMember(int value, Type memberType) =>
                memberType == typeof(int) || !IsNumericPrimitive(memberType)
                    ? value
                    : Convert.ChangeType(value, memberType, System.Globalization.CultureInfo.InvariantCulture);

            public static Action<object, object?>? BuildObjectSetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    if (prop is not null && prop.CanWrite && prop.SetMethod is { IsStatic: false } setter && prop.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(object), "val");
                        MethodCallExpression call = Expression.Call(
                            Expression.Convert(inst, prop.DeclaringType),
                            setter,
                            Expression.Convert(val, prop.PropertyType));
                        return Expression.Lambda<Action<object, object?>>(call, inst, val).Compile();
                    }

                    if (field is not null && !field.IsInitOnly && !field.IsLiteral && !field.IsStatic && field.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(object), "val");
                        MemberExpression member = Expression.Field(Expression.Convert(inst, field.DeclaringType), field);
                        BinaryExpression assign = Expression.Assign(member, Expression.Convert(val, field.FieldType));
                        return Expression.Lambda<Action<object, object?>>(assign, inst, val).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            public static Action<object, double>? BuildDoubleSetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    if (prop is not null && prop.CanWrite && prop.SetMethod is { IsStatic: false } setter && prop.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(double), "val");
                        Expression arg = prop.PropertyType == typeof(double) ? val : Expression.Convert(val, prop.PropertyType);
                        MethodCallExpression call = Expression.Call(Expression.Convert(inst, prop.DeclaringType), setter, arg);
                        return Expression.Lambda<Action<object, double>>(call, inst, val).Compile();
                    }

                    if (field is not null && !field.IsInitOnly && !field.IsLiteral && !field.IsStatic && field.DeclaringType is { IsValueType: false })
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(double), "val");
                        Expression rhs = field.FieldType == typeof(double) ? val : Expression.Convert(val, field.FieldType);
                        MemberExpression member = Expression.Field(Expression.Convert(inst, field.DeclaringType), field);
                        return Expression.Lambda<Action<object, double>>(Expression.Assign(member, rhs), inst, val).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            public static Func<object, object?>? BuildObjectGetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    if (prop is not null && prop.CanRead && prop.GetMethod is { IsStatic: false } getter && prop.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        MethodCallExpression call = Expression.Call(Expression.Convert(inst, prop.DeclaringType), getter);
                        return Expression.Lambda<Func<object, object?>>(Expression.Convert(call, typeof(object)), inst).Compile();
                    }

                    if (field is not null && !field.IsStatic && field.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        MemberExpression member = Expression.Field(Expression.Convert(inst, field.DeclaringType), field);
                        return Expression.Lambda<Func<object, object?>>(Expression.Convert(member, typeof(object)), inst).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            public static Func<object, int>? BuildIntGetter(PropertyInfo? prop)
            {
                try
                {
                    if (prop is not null && prop.CanRead && prop.PropertyType == typeof(int) && prop.GetMethod is { IsStatic: false } getter && prop.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        MethodCallExpression call = Expression.Call(Expression.Convert(inst, prop.DeclaringType), getter);
                        return Expression.Lambda<Func<object, int>>(call, inst).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            public static Func<object, int, object?>? BuildIntIndexerGetter(MethodInfo? getItemMethod)
            {
                try
                {
                    if (getItemMethod is null || getItemMethod.IsStatic || getItemMethod.DeclaringType is null)
                    {
                        return null;
                    }

                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(getItemMethod);
                    if (parameters is not { Length: 1 } || parameters[0].ParameterType != typeof(int))
                    {
                        return null;
                    }

                    ParameterExpression col = Expression.Parameter(typeof(object), "col");
                    ParameterExpression idx = Expression.Parameter(typeof(int), "idx");
                    MethodCallExpression call = Expression.Call(Expression.Convert(col, getItemMethod.DeclaringType), getItemMethod, idx);
                    return Expression.Lambda<Func<object, int, object?>>(Expression.Convert(call, typeof(object)), col, idx).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Action<object, object?>? BuildCollectionAdd(MethodInfo? addMethod)
            {
                try
                {
                    if (addMethod is null || addMethod.IsStatic || addMethod.DeclaringType is null)
                    {
                        return null;
                    }

                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(addMethod);
                    if (parameters is not { Length: 1 })
                    {
                        return null;
                    }

                    ParameterExpression col = Expression.Parameter(typeof(object), "col");
                    ParameterExpression item = Expression.Parameter(typeof(object), "item");
                    MethodCallExpression call = Expression.Call(
                        Expression.Convert(col, addMethod.DeclaringType),
                        addMethod,
                        Expression.Convert(item, parameters[0].ParameterType));
                    return Expression.Lambda<Action<object, object?>>(Expression.Block(typeof(void), call), col, item).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Action<object>? BuildCollectionClear(MethodInfo? clearMethod)
            {
                try
                {
                    if (clearMethod is null || clearMethod.IsStatic || clearMethod.DeclaringType is null)
                    {
                        return null;
                    }

                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(clearMethod);
                    if (parameters is not { Length: 0 })
                    {
                        return null;
                    }

                    ParameterExpression col = Expression.Parameter(typeof(object), "col");
                    MethodCallExpression call = Expression.Call(Expression.Convert(col, clearMethod.DeclaringType), clearMethod);
                    return Expression.Lambda<Action<object>>(Expression.Block(typeof(void), call), col).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Action<object, string>? BuildSingleStringMethod(MethodInfo? method)
            {
                try
                {
                    if (method is null || method.IsStatic || method.DeclaringType is null)
                    {
                        return null;
                    }

                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(method);
                    if (parameters is not { Length: 1 } || parameters[0].ParameterType != typeof(string))
                    {
                        return null;
                    }

                    ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                    ParameterExpression val = Expression.Parameter(typeof(string), "val");
                    MethodCallExpression call = Expression.Call(Expression.Convert(inst, method.DeclaringType), method, val);
                    return Expression.Lambda<Action<object, string>>(Expression.Block(typeof(void), call), inst, val).Compile();
                }
                catch
                {
                    return null;
                }
            }

            public static Action<object, object?>? BuildSingleObjectArgMethod(MethodInfo? method)
            {
                try
                {
                    if (method is null || method.IsStatic || method.DeclaringType is null)
                    {
                        return null;
                    }

                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(method);
                    if (parameters is not { Length: 1 })
                    {
                        return null;
                    }

                    Type paramType = parameters[0].ParameterType;
                    if (paramType.IsByRef || paramType.IsValueType)
                    {
                        return null;
                    }

                    ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                    ParameterExpression arg = Expression.Parameter(typeof(object), "arg");
                    MethodCallExpression call = Expression.Call(
                        Expression.Convert(inst, method.DeclaringType),
                        method,
                        Expression.Convert(arg, paramType));
                    return Expression.Lambda<Action<object, object?>>(Expression.Block(typeof(void), call), inst, arg).Compile();
                }
                catch
                {
                    return null;
                }
            }
        }

        private sealed class AreaInjectorMetadata
        {
            public ConstructorInfo? LayerCtor { get; init; }
            public Func<object, object?>? FastLayerCtor { get; init; }
            public Action<object, double>? FastAreaBpmSetter { get; init; }
            public Action<object, object?>? FastLengthSetter { get; init; }
            public Action<object, object?>? FastTargetLayerSetter { get; init; }
            public Func<object, object?>? FastNotesGetter { get; init; }
            public MethodInfo? NotesAddMethod { get; set; }
            public Action<object, object?>? NotesFastAdd { get; set; }
        }

        private sealed class BeatInfoInjectorMetadata
        {
            public ConstructorInfo? DefaultCtor { get; init; }
            public Func<object?>? FastDefaultCtor { get; init; }
            public FieldInfo? BeatSplitField { get; init; }
            public PropertyInfo? BeatSplitProp { get; init; }
            public FieldInfo? BeatIndexField { get; init; }
            public PropertyInfo? BeatIndexProp { get; init; }
            public Action<object, int>? FastSplitSetter { get; init; }
            public Action<object, int>? FastIndexSetter { get; init; }

            public bool CanWriteDirect =>
                ((BeatSplitField is not null && !BeatSplitField.IsInitOnly && !BeatSplitField.IsLiteral) || (BeatSplitProp is not null && BeatSplitProp.CanWrite))
                && ((BeatIndexField is not null && !BeatIndexField.IsInitOnly && !BeatIndexField.IsLiteral) || (BeatIndexProp is not null && BeatIndexProp.CanWrite));

            public void WriteDirect(object beatInfo, int split, int index)
            {
                if (FastSplitSetter is not null) FastSplitSetter(beatInfo, split);
                else if (BeatSplitField is not null && !BeatSplitField.IsInitOnly && !BeatSplitField.IsLiteral) BeatSplitField.SetValue(beatInfo, CompiledMemberHelper.CoerceIntForMember(split, BeatSplitField.FieldType));
                else BeatSplitProp!.SetValue(beatInfo, CompiledMemberHelper.CoerceIntForMember(split, BeatSplitProp.PropertyType));

                if (FastIndexSetter is not null) FastIndexSetter(beatInfo, index);
                else if (BeatIndexField is not null && !BeatIndexField.IsInitOnly && !BeatIndexField.IsLiteral) BeatIndexField.SetValue(beatInfo, CompiledMemberHelper.CoerceIntForMember(index, BeatIndexField.FieldType));
                else BeatIndexProp!.SetValue(beatInfo, CompiledMemberHelper.CoerceIntForMember(index, BeatIndexProp.PropertyType));
            }
        }

        private sealed class NoteInjectorMetadata
        {
            public ConstructorInfo? Ctor3 { get; init; }
            public Func<object, string, object, object?>? FastCtor3 { get; init; }
            public PropertyInfo? PropertyProp { get; init; }
            public FieldInfo? PropertyField { get; init; }
            public Action<object, object?>? FastPropertySetter { get; init; }

            public bool CanSetProperty =>
                (PropertyProp is not null && PropertyProp.CanWrite)
                || (PropertyField is not null && !PropertyField.IsInitOnly && !PropertyField.IsLiteral);

            public void SetProperty(object note, object propValue)
            {
                if (FastPropertySetter is not null) FastPropertySetter(note, propValue);
                else if (PropertyProp is not null && PropertyProp.CanWrite) PropertyProp.SetValue(note, propValue);
                else PropertyField?.SetValue(note, propValue);
            }
        }

        private sealed class NotePropertyInjectorMetadata
        {
            public ConstructorInfo? DefaultCtor { get; init; }
            public Func<object?>? FastDefaultCtor { get; init; }
            public PropertyInfo? ExprProp { get; init; }
            public FieldInfo? ExprField { get; init; }
            public PropertyInfo? LinkedProp { get; init; }
            public FieldInfo? LinkedField { get; init; }
            public Action<object, object?>? FastExprSetter { get; init; }
            public Action<object, object?>? FastLinkedSetter { get; init; }
            public object? LinkedNone { get; init; }
            public object? LinkedStart { get; init; }
            public object? LinkedEnd { get; init; }

            public void Apply(object propObj, object? templateExprHolder, object linkedEnumVal)
            {
                if (templateExprHolder is not null)
                {
                    if (FastExprSetter is not null) FastExprSetter(propObj, templateExprHolder);
                    else if (ExprProp is not null && ExprProp.CanWrite) ExprProp.SetValue(propObj, templateExprHolder);
                    else if (ExprField is not null && !ExprField.IsInitOnly && !ExprField.IsLiteral) ExprField.SetValue(propObj, templateExprHolder);
                }

                if (FastLinkedSetter is not null) FastLinkedSetter(propObj, linkedEnumVal);
                else if (LinkedProp is not null && LinkedProp.CanWrite) LinkedProp.SetValue(propObj, linkedEnumVal);
                else if (LinkedField is not null && !LinkedField.IsInitOnly && !LinkedField.IsLiteral) LinkedField.SetValue(propObj, linkedEnumVal);
            }
        }

        private static readonly ConcurrentDictionary<(Type AreaType, Type LayerType), AreaInjectorMetadata> AreaMetaCache =
            new ConcurrentDictionary<(Type, Type), AreaInjectorMetadata>();

        private static readonly ConcurrentDictionary<Type, BeatInfoInjectorMetadata> BeatInfoMetaCache =
            new ConcurrentDictionary<Type, BeatInfoInjectorMetadata>();

        private static readonly ConcurrentDictionary<Type, NoteInjectorMetadata> NoteMetaCache =
            new ConcurrentDictionary<Type, NoteInjectorMetadata>();

        private static readonly ConcurrentDictionary<Type, NotePropertyInjectorMetadata> NotePropertyMetaCache =
            new ConcurrentDictionary<Type, NotePropertyInjectorMetadata>();
    }
}
