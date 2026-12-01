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

            public static Action<object, int>? BuildIntSetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    if (field is not null && !field.IsInitOnly && field.FieldType == typeof(int) && field.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(int), "val");
                        MemberExpression member = Expression.Field(Expression.Convert(inst, field.DeclaringType), field);
                        return Expression.Lambda<Action<object, int>>(Expression.Assign(member, val), inst, val).Compile();
                    }

                    if (prop is not null && prop.CanWrite && prop.PropertyType == typeof(int) && prop.SetMethod is { } setter && prop.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(int), "val");
                        MethodCallExpression call = Expression.Call(Expression.Convert(inst, prop.DeclaringType), setter, val);
                        return Expression.Lambda<Action<object, int>>(call, inst, val).Compile();
                    }
                }
                catch
                {
                }

                return null;
            }

            public static Action<object, object?>? BuildObjectSetter(PropertyInfo? prop, FieldInfo? field)
            {
                try
                {
                    if (prop is not null && prop.CanWrite && prop.SetMethod is { } setter && prop.DeclaringType is not null)
                    {
                        ParameterExpression inst = Expression.Parameter(typeof(object), "inst");
                        ParameterExpression val = Expression.Parameter(typeof(object), "val");
                        MethodCallExpression call = Expression.Call(
                            Expression.Convert(inst, prop.DeclaringType),
                            setter,
                            Expression.Convert(val, prop.PropertyType));
                        return Expression.Lambda<Action<object, object?>>(call, inst, val).Compile();
                    }

                    if (field is not null && !field.IsInitOnly && field.DeclaringType is not null)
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
        }

        private sealed class AreaInjectorMetadata
        {
            public ConstructorInfo? LayerCtor { get; init; }
            public Func<object, object?>? FastLayerCtor { get; init; }
            public MethodInfo? NotesAddMethod { get; set; }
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
                ((BeatSplitField is not null && !BeatSplitField.IsInitOnly) || (BeatSplitProp is not null && BeatSplitProp.CanWrite))
                && ((BeatIndexField is not null && !BeatIndexField.IsInitOnly) || (BeatIndexProp is not null && BeatIndexProp.CanWrite));

            public void WriteDirect(object beatInfo, int split, int index)
            {
                if (FastSplitSetter is not null) FastSplitSetter(beatInfo, split);
                else if (BeatSplitField is not null && !BeatSplitField.IsInitOnly) BeatSplitField.SetValue(beatInfo, split);
                else BeatSplitProp!.SetValue(beatInfo, split);

                if (FastIndexSetter is not null) FastIndexSetter(beatInfo, index);
                else if (BeatIndexField is not null && !BeatIndexField.IsInitOnly) BeatIndexField.SetValue(beatInfo, index);
                else BeatIndexProp!.SetValue(beatInfo, index);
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
                || (PropertyField is not null && !PropertyField.IsInitOnly);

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
                    else if (ExprField is not null && !ExprField.IsInitOnly) ExprField.SetValue(propObj, templateExprHolder);
                }

                if (FastLinkedSetter is not null) FastLinkedSetter(propObj, linkedEnumVal);
                else if (LinkedProp is not null && LinkedProp.CanWrite) LinkedProp.SetValue(propObj, linkedEnumVal);
                else if (LinkedField is not null && !LinkedField.IsInitOnly) LinkedField.SetValue(propObj, linkedEnumVal);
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
