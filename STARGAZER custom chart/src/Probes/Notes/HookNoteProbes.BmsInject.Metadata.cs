using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static AreaInjectorMetadata GetOrBuildAreaMeta(Type areaType, Type layerType)
        {
            return AreaMetaCache.GetOrAdd((areaType, layerType), key =>
            {
                ConstructorInfo? layerCtor = null;
                foreach (ConstructorInfo ctor in PatchResolutionLogic.SafeGetConstructors(key.AreaType, InstanceMemberFlags))
                {
                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(ctor);
                    if (parameters is null || parameters.Length != 1)
                    {
                        continue;
                    }

                    Type paramType = parameters[0].ParameterType;
                    if (paramType.IsAssignableFrom(key.LayerType) || MatchesShortTypeName(paramType, "Layer", false))
                    {
                        layerCtor = ctor;
                        break;
                    }
                }

                MemberSetter areaBpmSetter = ResolveMemberSetter(key.AreaType, AreaBpmNames);
                MemberSetter lengthSetter = ResolveMemberSetter(key.AreaType, LengthNames);
                MemberSetter targetLayerSetter = ResolveMemberSetter(key.AreaType, TargetLayerNames);
                MemberAccessor notesAccessor = GetOrResolveMemberAccessor(key.AreaType, "notes");
                if (notesAccessor.IsEmpty)
                {
                    notesAccessor = GetOrResolveMemberAccessor(key.AreaType, "Notes");
                }

                return new AreaInjectorMetadata
                {
                    LayerCtor = layerCtor,
                    FastLayerCtor = CompiledMemberHelper.BuildSingleArgCtor(layerCtor),
                    FastAreaBpmSetter = CompiledMemberHelper.BuildDoubleSetter(areaBpmSetter.Property, areaBpmSetter.Field),
                    FastLengthSetter = CompiledMemberHelper.BuildObjectSetter(lengthSetter.Property, lengthSetter.Field),
                    FastTargetLayerSetter = CompiledMemberHelper.BuildObjectSetter(targetLayerSetter.Property, targetLayerSetter.Field),
                    FastNotesGetter = notesAccessor.IsEmpty ? null : CompiledMemberHelper.BuildObjectGetter(notesAccessor.Property, notesAccessor.Field),
                };
            });
        }

        private static BeatInfoInjectorMetadata GetOrBuildBeatInfoMeta(Type beatInfoType)
        {
            return BeatInfoMetaCache.GetOrAdd(beatInfoType, type =>
            {
                ConstructorInfo? defaultCtor = SafeGetDefaultConstructor(type);
                FieldInfo? splitField = ResolveFieldWithHierarchy(type, "BeatSplit") ?? ResolveFieldWithHierarchy(type, "beatSplit");
                PropertyInfo? splitProp = ResolveWritableProperty(type, "BeatSplit") ?? ResolveWritableProperty(type, "beatSplit");
                FieldInfo? indexField = ResolveFieldWithHierarchy(type, "BeatIndex") ?? ResolveFieldWithHierarchy(type, "beatIndex");
                PropertyInfo? indexProp = ResolveWritableProperty(type, "BeatIndex") ?? ResolveWritableProperty(type, "beatIndex");

                return new BeatInfoInjectorMetadata
                {
                    DefaultCtor = defaultCtor,
                    FastDefaultCtor = CompiledMemberHelper.BuildDefaultCtor(defaultCtor),
                    BeatSplitField = splitField,
                    BeatSplitProp = splitProp,
                    BeatIndexField = indexField,
                    BeatIndexProp = indexProp,
                    FastSplitSetter = CompiledMemberHelper.BuildIntSetter(splitProp, splitField),
                    FastIndexSetter = CompiledMemberHelper.BuildIntSetter(indexProp, indexField),
                };
            });
        }

        private static NoteInjectorMetadata GetOrBuildNoteMeta(Type noteType)
        {
            return NoteMetaCache.GetOrAdd(noteType, type =>
            {
                ConstructorInfo? ctor3 = null;
                foreach (ConstructorInfo ctor in PatchResolutionLogic.SafeGetConstructors(type, InstanceMemberFlags))
                {
                    ParameterInfo[]? parameters = PatchResolutionLogic.SafeGetParameters(ctor);
                    if (parameters is { Length: 3 }
                        && parameters[0].ParameterType.Name.Contains("Area", StringComparison.Ordinal)
                        && parameters[1].ParameterType == typeof(string)
                        && parameters[2].ParameterType.Name.Contains("BeatInfo", StringComparison.Ordinal))
                    {
                        ctor3 = ctor;
                        break;
                    }
                }

                PropertyInfo? propProp = ResolveWritableProperty(type, "property")
                    ?? ResolveWritableProperty(type, "Property")
                    ?? ResolveWritableProperty(type, "noteProperty")
                    ?? ResolveWritableProperty(type, "NoteProperty");
                FieldInfo? propField = propProp is null
                    ? (ResolveFieldWithHierarchy(type, "property")
                        ?? ResolveFieldWithHierarchy(type, "_property")
                        ?? ResolveFieldWithHierarchy(type, "noteProperty"))
                    : null;

                // 업데이트로 Note.property 이름이 바뀐 경우 NoteProperty 타입의 유일 쓰기 가능 멤버로 폴백한다.
                if (propProp is null && propField is null)
                {
                    TryFindUniqueWritableMember(
                        type,
                        t => MatchesShortTypeName(t, "NoteProperty", matchGenericArgs: false),
                        "property",
                        "NoteProp",
                        out propProp,
                        out propField);
                }

                return new NoteInjectorMetadata
                {
                    Ctor3 = ctor3,
                    FastCtor3 = CompiledMemberHelper.BuildNoteCtor3(ctor3),
                    PropertyProp = propProp,
                    PropertyField = propField,
                    FastPropertySetter = CompiledMemberHelper.BuildObjectSetter(propProp, propField),
                };
            });
        }

        // 폴백 경로는 노트마다 불려 예전엔 노트 수천 개 × Enum.Parse(+실패 시 예외)를 반복했다. (enum 타입, 상태 이름)별 결과를
        // 1회만 계산해 캐시하고(실패도 null로 캐시), 실패는 타입별로 한 번만 경고한다.
        private static readonly ConcurrentDictionary<(Type EnumType, string State), object?> LinkedStateParseCache =
            new ConcurrentDictionary<(Type, string), object?>();

        private static bool TryParseLinkedStateCached(Type enumType, string linkedState, out object? parsed)
        {
            parsed = LinkedStateParseCache.GetOrAdd((enumType, linkedState), static key =>
            {
                try
                {
                    return Enum.Parse(key.EnumType, key.State);
                }
                catch (Exception ex)
                {
                    if (LogOnce($"BmsInject.LinkedFallback.{key.EnumType.FullName}.{key.State}"))
                    {
                        MelonLogger.Warning($"[BmsInject] 홀드 속성({key.State})을 {key.EnumType.FullName} 에서 해석하지 못했습니다: {FormatExceptionMessage(ex)}");
                    }

                    return null;
                }
            });

            return parsed is not null;
        }

        private static bool IsLinkedStateEnum(Type type)
        {
            return type.IsEnum
                && Enum.IsDefined(type, "None")
                && Enum.IsDefined(type, "StartPoint")
                && Enum.IsDefined(type, "EndPoint");
        }

        private static void TryFindUniqueWritableMember(
            Type ownerType,
            Func<Type, bool> memberTypePredicate,
            string expectedMemberName,
            string logKeySuffix,
            out PropertyInfo? resolvedProp,
            out FieldInfo? resolvedField)
        {
            resolvedProp = null;
            resolvedField = null;

            // 후보가 둘 이상이면 어느 것인지 알 수 없으므로 연결하지 않는다(프로퍼티가 모호하면 필드까지 본다).
            resolvedProp = OnlyMatch(CollectWritableProperties(ownerType), p => !p.IsBacking && memberTypePredicate(p.Member.PropertyType)).Member;
            if (resolvedProp is null)
            {
                resolvedField = OnlyMatch(CollectWritableFields(ownerType), f => !f.IsBacking && memberTypePredicate(f.Member.FieldType)).Member;
            }

            MemberInfo? resolved = (MemberInfo?)resolvedProp ?? resolvedField;
            if (resolved is not null && LogOnce($"BmsInject.resolve.{logKeySuffix}.{ownerType.FullName}"))
            {
                MelonLogger.Warning($"[HookPatch][resolve] {ownerType.FullName}.{expectedMemberName} 대신 타입 일치 {(resolvedProp is not null ? "프로퍼티" : "필드")} '{resolved.Name}' 로 연결합니다.");
            }
        }

        /// <summary>조건에 맞는 항목이 정확히 하나일 때만 돌려준다. 없거나 둘 이상이면 기본값.</summary>
        private static T? OnlyMatch<T>(List<T> items, Func<T, bool> predicate)
        {
            T? match = default;
            bool found = false;
            foreach (T item in items)
            {
                if (!predicate(item))
                {
                    continue;
                }

                if (found)
                {
                    return default;
                }

                match = item;
                found = true;
            }

            return match;
        }

        private static ConstructorInfo? SafeGetDefaultConstructor(Type type)
        {
            try
            {
                return type.GetConstructor(InstanceMemberFlags, null, Type.EmptyTypes, null);
            }
            catch
            {
                return null;
            }
        }

        private static NotePropertyInjectorMetadata GetOrBuildNotePropertyMeta(Type propType)
        {
            return NotePropertyMetaCache.GetOrAdd(propType, type =>
            {
                ConstructorInfo? defaultCtor = SafeGetDefaultConstructor(type);
                (PropertyInfo? exprProp, FieldInfo? exprField) = ResolveWritableMember(type, "expressionHolder", "ExpressionHolder");
                (PropertyInfo? linkedProp, FieldInfo? linkedField) = ResolveWritableMember(type, "linked", "Linked");

                // 업데이트로 linked 이름이 바뀐 경우 None/StartPoint/EndPoint를 가진 유일 enum 멤버로 폴백한다.
                if (linkedProp is null && linkedField is null)
                {
                    TryFindUniqueWritableMember(
                        type,
                        IsLinkedStateEnum,
                        "linked",
                        "Linked",
                        out linkedProp,
                        out linkedField);
                }

                (object? linkedNone, object? linkedStart, object? linkedEnd) =
                    ReadLinkedStates(linkedProp?.PropertyType ?? linkedField?.FieldType);

                return new NotePropertyInjectorMetadata
                {
                    DefaultCtor = defaultCtor,
                    FastDefaultCtor = CompiledMemberHelper.BuildDefaultCtor(defaultCtor),
                    ExprProp = exprProp,
                    ExprField = exprField,
                    LinkedProp = linkedProp,
                    LinkedField = linkedField,
                    FastExprSetter = CompiledMemberHelper.BuildObjectSetter(exprProp, exprField),
                    FastLinkedSetter = CompiledMemberHelper.BuildObjectSetter(linkedProp, linkedField),
                    LinkedNone = linkedNone,
                    LinkedStart = linkedStart,
                    LinkedEnd = linkedEnd,
                };
            });
        }

        /// <summary>쓸 수 있는 속성을 먼저 찾고, 어느 이름으로도 없을 때만 필드를 찾는다.</summary>
        private static (PropertyInfo? Property, FieldInfo? Field) ResolveWritableMember(Type type, string name, string alternateName)
        {
            PropertyInfo? property = ResolveWritableProperty(type, name) ?? ResolveWritableProperty(type, alternateName);
            return property is not null
                ? (property, null)
                : (null, ResolveFieldWithHierarchy(type, name) ?? ResolveFieldWithHierarchy(type, alternateName));
        }

        private static (object? None, object? Start, object? End) ReadLinkedStates(Type? enumType)
        {
            object? none = null;
            object? start = null;
            if (enumType is null || !enumType.IsEnum)
            {
                return (null, null, null);
            }

            try
            {
                none = Enum.Parse(enumType, "None");
                start = Enum.Parse(enumType, "StartPoint");
                return (none, start, Enum.Parse(enumType, "EndPoint"));
            }
            catch (Exception ex)
            {
                if (LogOnce($"BmsInject.LinkedEnum.{enumType.FullName}"))
                {
                    MelonLogger.Warning($"[BmsInject] Linked enum 파싱 실패({enumType.FullName}): {ex.Message}");
                }

                return (none, start, null);
            }
        }
    }
}
