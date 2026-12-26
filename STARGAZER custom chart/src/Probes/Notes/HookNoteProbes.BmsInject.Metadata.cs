using System;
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

            PropertyInfo[] props = PatchResolutionLogic.SafeGetProperties(ownerType, InstanceMemberFlags);
            PropertyInfo? singleProp = null;
            bool multipleProps = false;
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo p = props[i];
                if (!p.CanWrite || PatchResolutionLogic.SafeGetIndexParameters(p) is not { Length: 0 }
                    || IsCompilerBackingMember(p.Name) || !memberTypePredicate(p.PropertyType))
                {
                    continue;
                }

                if (singleProp is not null)
                {
                    multipleProps = true;
                    break;
                }

                singleProp = p;
            }

            if (!multipleProps && singleProp is not null)
            {
                resolvedProp = singleProp;
                if (LogOnce($"BmsInject.resolve.{logKeySuffix}.{ownerType.FullName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {ownerType.FullName}.{expectedMemberName} 대신 타입 일치 프로퍼티 '{resolvedProp.Name}' 로 연결합니다.");
                }
                return;
            }

            FieldInfo[] fields = PatchResolutionLogic.SafeGetFields(ownerType, InstanceMemberFlags);
            FieldInfo? singleField = null;
            bool multipleFields = false;
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.IsInitOnly || f.IsLiteral || IsCompilerBackingMember(f.Name) || !memberTypePredicate(f.FieldType))
                {
                    continue;
                }

                if (singleField is not null)
                {
                    multipleFields = true;
                    break;
                }

                singleField = f;
            }

            if (!multipleFields && singleField is not null)
            {
                resolvedField = singleField;
                if (LogOnce($"BmsInject.resolve.{logKeySuffix}.{ownerType.FullName}"))
                {
                    MelonLogger.Warning($"[HookPatch][resolve] {ownerType.FullName}.{expectedMemberName} 대신 타입 일치 필드 '{resolvedField.Name}' 로 연결합니다.");
                }
            }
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
                PropertyInfo? exprProp = ResolveWritableProperty(type, "expressionHolder")
                    ?? ResolveWritableProperty(type, "ExpressionHolder");
                FieldInfo? exprField = exprProp is null
                    ? (ResolveFieldWithHierarchy(type, "expressionHolder") ?? ResolveFieldWithHierarchy(type, "ExpressionHolder"))
                    : null;

                PropertyInfo? linkedProp = ResolveWritableProperty(type, "linked")
                    ?? ResolveWritableProperty(type, "Linked");
                FieldInfo? linkedField = linkedProp is null
                    ? (ResolveFieldWithHierarchy(type, "linked") ?? ResolveFieldWithHierarchy(type, "Linked"))
                    : null;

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

                Type? linkedEnumType = linkedProp?.PropertyType ?? linkedField?.FieldType;
                object? linkedNone = null;
                object? linkedStart = null;
                object? linkedEnd = null;
                if (linkedEnumType is not null && linkedEnumType.IsEnum)
                {
                    try
                    {
                        linkedNone = Enum.Parse(linkedEnumType, "None");
                        linkedStart = Enum.Parse(linkedEnumType, "StartPoint");
                        linkedEnd = Enum.Parse(linkedEnumType, "EndPoint");
                    }
                    catch (Exception ex)
                    {
                        if (LogOnce($"BmsInject.LinkedEnum.{linkedEnumType.FullName}"))
                        {
                            MelonLogger.Warning($"[BmsInject] Linked enum 파싱 실패({linkedEnumType.FullName}): {ex.Message}");
                        }
                    }
                }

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
    }
}
