using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // BMS 채널 -> 레인 순번 매핑. Layer.Lanes[0..3]는 실측으로 확인된 (위, 아래, 왼쪽, 오른쪽) 물리 배치다.
        // 16=위(고정), 나머지는 16 기준 시계방향(위->오른쪽->아래->왼쪽)으로 11,12,13을 오름차순 배정한다.
        // 실제 LaneUID 문자열은 곡마다 다를 수 있어 하드코딩하지 않고, 런타임에 Layer.Lanes에서 순서대로 뽑는다.
        private static readonly int[] BmsChannelLaneOrder = { 16, 12, 13, 11 };

        // TrySetValueByNameCandidates 후보 목록. 마디/노트마다 배열을 새로 만들지 않도록 정적으로 둔다.
        private static readonly string[] AreaBpmNames = { "areabpm" };
        private static readonly string[] BeatIndexNames = { "beatindex" };
        private static readonly string[] BeatInfoNames = { "beatinfo" };
        private static readonly string[] BeatSplitNames = { "beatsplit" };
        private static readonly string[] ExpressionHolderNames = { "expressionholder" };
        private static readonly string[] LengthNames = { "length" };
        private static readonly string[] LinkedNames = { "linked" };
        private static readonly string[] OwnerNames = { "owner" };
        private static readonly string[] NotePropertyNames = { "property", "noteproperty" };
        private static readonly string[] TargetLaneUidNames = { "targetlaneuid" };
        private static readonly string[] TargetLayerNames = { "targetlayer" };
        private static readonly string[] LayerAreasCandidateNames = { "Areas", "_Areas_k__BackingField", "areas" };
        private static readonly string[] AreaNotesCandidateNames = { "notes", "Notes" };
        private static readonly string[] AreaLengthCandidateNames = { "length", "Length" };
        private static readonly string[] NoteBeatInfoCandidateNames = { "beatInfo", "BeatInfo", "beat" };
        private static readonly string[] NotePropertyMemberCandidateNames = { "property", "Property", "noteProperty", "NoteProperty" };
        private static readonly string[] ExprHolderMemberCandidateNames = { "expressionHolder", "expressionholder", "ExpressionHolder" };
        private static readonly string[] LayerLanesCandidateNames = { "Lanes", "lanes" };
        private static readonly string[] LaneUidCandidateNames = { "UID", "uid", "laneUid", "LaneUid", "id", "Id" };
        private static readonly string[] FallbackPropertyCandidateNames = { "property", "Property" };
        private static readonly string[] LinkedReadCandidateNames = { "linked", "Linked" };

        // templateArea/templateNote는 위치 정보용이 아니라, Area/Note/BeatInfo/NoteProperty의 실제 IL2CPP 타입과
        // NoteProperty.expressionHolder 샘플 값을 얻기 위한 템플릿으로만 쓰인다.
        private static bool TryInjectBmsChart(
            object layer,
            object areasValue,
            object templateArea,
            object templateNote,
            List<object>? extraLayerAreas = null)
        {
            try
            {
                // 노트 수천 개를 만드는 구간이라, 곡 로딩 지연이 어디서 나는지 로그로 바로 볼 수 있게 시간을 잰다.
                long injectStartTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();

                // 방어적 재확인: Layer.Areas를 통째로 지우는 파괴적 작업이라, 호출부 가드가 뚫려도
                // 여기서 한 번 더 커스텀 트랙 여부를 확인하고 공식곡이면 절대 실행하지 않는다.
                CustomAlbum? album = CurrentPlayAlbum;
                if (!IsCustomChartPlayActive || album is null)
                {
                    return false;
                }

                string[] laneUids = ResolveLaneUidsInOrder(layer, BmsChannelLaneOrder.Length);
                if (laneUids.Length == 0)
                {
                    MelonLogger.Warning("[BmsInject] Layer에서 레인 UID를 하나도 못 찾았습니다.");
                    return false;
                }

                if (laneUids.Length < BmsChannelLaneOrder.Length && LogOnce($"BmsInject.FewLanes.{laneUids.Length}"))
                {
                    // 레인이 4개 미만이면 남는 채널(채널 순서상 뒤쪽 레인)의 노트는 skippedByChannel로 빠진다. 원인을 바로 알 수 있게 남긴다.
                    MelonLogger.Warning($"[BmsInject] Layer 레인 UID를 {laneUids.Length}개만 찾았습니다(기대 {BmsChannelLaneOrder.Length}개). 일부 채널 노트가 빠질 수 있습니다.");
                }

                string? bmsPath = album.GetBmsPath(CustomChartPlayLevelKey);
                if (bmsPath is null)
                {
                    MelonLogger.Msg($"[BmsInject] .bms 파일이 없어 건너뜁니다: {album.Name} (level={CustomChartPlayLevelKey ?? "<none>"})");
                    return false;
                }

                BmsChart? chart = BmsChart.TryGetOrParse(bmsPath);
                if (chart is null || chart.Measures.Count == 0)
                {
                    MelonLogger.Warning($"[BmsInject] BMS 파싱 실패 또는 노트 없음: {bmsPath}");
                    return false;
                }

                foreach (string warning in chart.Warnings)
                {
                    if (LogOnce($"Bms.Warn.{bmsPath}.{warning}"))
                    {
                        MelonLogger.Warning($"[Bms] ({Path.GetFileName(bmsPath)}) {warning}");
                    }
                }

                object? templateLength = TryGetMemberByType(templateArea, "BeatInfo", AreaLengthCandidateNames);
                object? templateBeatInfo = TryGetMemberByType(templateNote, "BeatInfo", NoteBeatInfoCandidateNames);
                Type noteType = templateNote.GetType();
                Type? beatInfoType = templateBeatInfo?.GetType();
                if (templateLength is null || beatInfoType is null)
                {
                    MelonLogger.Warning("[BmsInject] 템플릿의 length/BeatInfo 타입을 찾지 못했습니다.");
                    return false;
                }

                CollectionAccessor areasAccessor = GetCollectionAccessor(areasValue.GetType());
                MethodInfo? areasAddMethod = areasAccessor.AddMethod;
                if (areasAccessor.ClearMethod is null || areasAddMethod is null)
                {
                    MelonLogger.Warning("[BmsInject] Layer.Areas의 Clear/Add 메서드를 찾지 못해 원본 차트를 유지합니다.");
                    return false;
                }

                int notesCreated = 0, notesSkippedChannel = 0, notesFailed = 0;
                int holdStarts = 0, holdEnds = 0;
                var skippedChannels = new HashSet<int>();

                if (EnableRuntimeProbeLogging)
                {
                    MelonLogger.Msg($"[BmsInject] 사운드 ID 분류: {FormatSoundKinds(chart.SoundKinds)}");
                }
                else
                {
                    int holdKindCount = 0;
                    foreach (BmsNoteKind k in chart.SoundKinds.Values)
                    {
                        if (k != BmsNoteKind.Normal)
                        {
                            holdKindCount++;
                        }
                    }

                    MelonLogger.Msg($"[BmsInject] 사운드 ID 분류: 총 {chart.SoundKinds.Count}개 (홀드 마커 {holdKindCount}개)");
                }

                // 루프 진입 전 타입별 리플렉션 메타·컴파일 델리게이트를 캐시해 노트 수천 개 생성 시 병목을 제거한다.
                Type areaType = templateArea.GetType();
                Type layerType = layer.GetType();
                AreaInjectorMetadata areaMeta = GetOrBuildAreaMeta(areaType, layerType);
                BeatInfoInjectorMetadata beatInfoMeta = GetOrBuildBeatInfoMeta(beatInfoType);
                NoteInjectorMetadata noteMeta = GetOrBuildNoteMeta(noteType);

                object? templateProp = TryGetMemberByType(
                    templateNote,
                    "NoteProperty",
                    NotePropertyMemberCandidateNames);
                Type? propType = templateProp?.GetType();
                NotePropertyInjectorMetadata? propMeta = propType is null ? null : GetOrBuildNotePropertyMeta(propType);
                object? templateExprHolder = templateProp is null
                    ? null
                    : TryGetMemberValue(templateProp, ExprHolderMemberCandidateNames);

                MethodInfo? notesAddMethod = areaMeta.NotesAddMethod;
                Action<object, object?>? notesFastAdd = areaMeta.NotesFastAdd;

                // 먼저 임시 리스트에 새 Area를 모두 조립한다. 1개라도 마디가 빠지면 뒤 마디 싱크가 밀리므로 원본을 보존한다.
                var builtAreas = new List<object>(chart.Measures.Count);
                // Retry 시 Pattern 인스턴스가 재사용되면 이전 주입 차트의 0번 마디가 templateArea가 될 수 있다.
                // 0번 마디가 비-4/4(#00002:0.5)였더라도 마디 길이 기준은 항상 표준 4/4(4/1)를 쓴다.
                const int BaseMeasureBeats = 4;
                const int BaseMeasureSplit = 1;

                foreach (BmsMeasure measure in chart.Measures)
                {
                    object? newArea = TryInstantiateArea(areaType, layer, areaMeta);
                    if (newArea is null)
                    {
                        MelonLogger.Warning($"[BmsInject] 마디 {measure.Index} Area 생성 실패, 원본 차트를 보존합니다.");
                        return false;
                    }

                    object areaLength = templateLength;
                    (int lengthNum, int lengthDenom) = BmsInjectionMath.ComputeMeasureLengthFraction(
                        measure.LengthRatio,
                        BaseMeasureBeats,
                        BaseMeasureSplit);

                    object? customLength = CreateBeatInfo(beatInfoType, beatInfoMeta);
                    if (customLength is not null && TryWriteBeatInfoPosition(customLength, beatInfoMeta, lengthNum, lengthDenom))
                    {
                        areaLength = customLength;
                    }
                    else if (LogOnce($"BmsInject.AreaLengthFallback.{areaType.FullName}"))
                    {
                        MelonLogger.Warning($"[BmsInject] 마디 {measure.Index} 전용 length BeatInfo 생성/기록에 실패해 템플릿 길이를 사용합니다.");
                    }

                    if (areaMeta.FastAreaBpmSetter is not null)
                    {
                        areaMeta.FastAreaBpmSetter(newArea, measure.Bpm);
                    }
                    else
                    {
                        TrySetValueByNameCandidates(newArea, AreaBpmNames, measure.Bpm);
                    }

                    if (areaMeta.FastLengthSetter is not null)
                    {
                        areaMeta.FastLengthSetter(newArea, areaLength);
                    }
                    else
                    {
                        TrySetValueByNameCandidates(newArea, LengthNames, areaLength);
                    }

                    if (areaMeta.FastTargetLayerSetter is not null)
                    {
                        areaMeta.FastTargetLayerSetter(newArea, layer);
                    }
                    else
                    {
                        TrySetValueByNameCandidates(newArea, TargetLayerNames, layer);
                    }

                    object? notesValue = areaMeta.FastNotesGetter is not null
                        ? areaMeta.FastNotesGetter(newArea)
                        : TryGetMemberByType(newArea, "List<Note>", AreaNotesCandidateNames);
                    if (notesValue is null)
                    {
                        MelonLogger.Warning($"[BmsInject] 마디 {measure.Index} 새 Area의 notes 컬렉션을 찾지 못해 원본 차트를 보존합니다.");
                        return false;
                    }

                    if (notesAddMethod is null)
                    {
                        CollectionAccessor notesAccessor = GetCollectionAccessor(notesValue.GetType());
                        notesAddMethod = notesAccessor.AddMethod;
                        notesFastAdd = notesAccessor.FastAdd;
                        areaMeta.NotesAddMethod ??= notesAddMethod;
                        areaMeta.NotesFastAdd ??= notesFastAdd;
                    }

                    foreach (BmsNoteEvent noteEvent in measure.Notes)
                    {
                        int laneIndex = BmsInjectionMath.GetLaneIndex(noteEvent.Channel);
                        if (laneIndex < 0 || laneIndex >= laneUids.Length)
                        {
                            notesSkippedChannel++;
                            skippedChannels.Add(noteEvent.Channel);
                            continue;
                        }

                        // 생성 단계 어디서든 실패한 노트는 notesFailed로 센다. 예전엔 조용히 건너뛰어
                        // "완료" 로그만 보고는 일부 노트가 빠진 차트인지 알 수 없었다.
                        object? beatInfo = CreateBeatInfo(beatInfoType, beatInfoMeta);
                        if (beatInfo is null
                            || !TryWriteBeatInfoPosition(beatInfo, beatInfoMeta, noteEvent.BeatNumerator, noteEvent.BeatDenominator)
                            || !TryCreateNoteAtPosition(noteType, noteMeta, newArea, laneUids[laneIndex], beatInfo, out object? newNote)
                            || newNote is null)
                        {
                            notesFailed++;
                            continue;
                        }

                        // 롱노트는 시작/끝 노트에 각각 StartPoint/EndPoint를 걸어 한 쌍으로 만든다.
                        // 홀드가 마디를 넘어가면 시작과 끝이 서로 다른 Area에 들어가는데,
                        // 게임 원본 차트도 인접 Area에 짝이 나뉘어 있어 같은 방식으로 둔다.
                        ApplyNotePropertyLinkedState(noteMeta, propMeta, templateNote, templateExprHolder, newNote, noteEvent.Kind);

                        if (InvokeAdd(notesFastAdd, notesAddMethod, notesValue, newNote))
                        {
                            notesCreated++;
                            if (noteEvent.Kind == BmsNoteKind.HoldStart) holdStarts++;
                            else if (noteEvent.Kind == BmsNoteKind.HoldEnd) holdEnds++;
                        }
                        else
                        {
                            notesFailed++;
                        }
                    }

                    builtAreas.Add(newArea);
                }

                bool chartHasNotes = false;
                for (int i = 0; i < chart.Measures.Count; i++)
                {
                    if (chart.Measures[i].Notes.Count > 0)
                    {
                        chartHasNotes = true;
                        break;
                    }
                }
                if (builtAreas.Count == 0 || (chartHasNotes && notesCreated == 0))
                {
                    MelonLogger.Warning($"[BmsInject] 생성된 Area({builtAreas.Count}) 또는 노트({notesCreated})가 비어 있어 원본 차트를 보존합니다: {Path.GetFileName(bmsPath)}");
                    return false;
                }

                // 기존 Areas를 비우기 전에 Add 호환성을 검증해, 비운 뒤 Add 실패로 0노트가 되는 사고를 막는다.
                if (areasAccessor.AddItemType is not null && !areasAccessor.AddItemType.IsInstanceOfType(builtAreas[0]))
                {
                    MelonLogger.Warning($"[BmsInject] Areas.Add 타입({areasAccessor.AddItemType.FullName})이 생성된 Area({builtAreas[0].GetType().FullName})와 호환되지 않아 원본 차트를 보존합니다.");
                    return false;
                }

                if (!TryClearCollection(areasValue, areasAccessor))
                {
                    MelonLogger.Warning("[BmsInject] 기존 Areas를 비우지 못했습니다.");
                    return false;
                }

                if (extraLayerAreas is { Count: > 0 })
                {
                    for (int i = 0; i < extraLayerAreas.Count; i++)
                    {
                        object extraAreas = extraLayerAreas[i];
                        TryClearCollection(extraAreas, GetCollectionAccessor(extraAreas.GetType()));
                    }
                }

                int areasCreated = 0;
                for (int i = 0; i < builtAreas.Count; i++)
                {
                    if (InvokeAdd(areasAccessor.FastAdd, areasAddMethod, areasValue, builtAreas[i]))
                    {
                        areasCreated++;
                    }
                }

                string skippedChannelsText = "<none>";
                if (skippedChannels.Count > 0)
                {
                    var sortedSkipped = new List<int>(skippedChannels);
                    sortedSkipped.Sort();
                    skippedChannelsText = string.Join(",", sortedSkipped);
                }
                MelonLogger.Msg($"[BmsInject] 완료: file={Path.GetFileName(bmsPath)} level={CustomChartPlayLevelKey ?? "<default>"} bpm={chart.Bpm} areasCreated={areasCreated} "
                    + $"notesCreated={notesCreated}(hold {holdStarts}시작/{holdEnds}끝) notesFailed={notesFailed} skippedByChannel={notesSkippedChannel}(channels={skippedChannelsText}) "
                    + $"elapsed={(System.Diagnostics.Stopwatch.GetTimestamp() - injectStartTimestamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.#}ms");

                if (notesFailed > 0)
                {
                    MelonLogger.Warning($"[BmsInject] 노트 {notesFailed}개를 만들지 못해 빠졌습니다(BeatInfo/Note 생성·기록 또는 notes.Add 실패). [HookPatch][resolve] 경고와 함께 확인하세요.");
                }

                if (areasCreated != builtAreas.Count)
                {
                    // 기존 Areas는 이미 비웠으므로 되돌릴 수 없다. 빠진 마디만큼 뒤 마디가 당겨져 싱크가 어긋난다.
                    MelonLogger.Warning($"[BmsInject] Area {builtAreas.Count - areasCreated}개를 Layer.Areas에 넣지 못했습니다({areasCreated}/{builtAreas.Count}). 뒤 마디 싱크가 어긋날 수 있습니다.");
                }

                if (holdStarts != holdEnds)
                {
                    MelonLogger.Warning($"[BmsInject] 롱노트 시작/끝 개수가 맞지 않습니다: 시작={holdStarts} 끝={holdEnds}");
                }

                return areasCreated > 0;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BmsInject] 실패: {FormatExceptionMessage(ex)}");
                return false;
            }
        }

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

        private static object? CreateBeatInfo(Type beatInfoType, BeatInfoInjectorMetadata meta)
        {
            if (meta.FastDefaultCtor is not null)
            {
                try
                {
                    return meta.FastDefaultCtor();
                }
                catch
                {
                }
            }

            if (meta.DefaultCtor is not null)
            {
                try
                {
                    return meta.DefaultCtor.Invoke(null);
                }
                catch
                {
                }
            }

            return InstantiateIl2CppObject(beatInfoType);
        }

        private static BeatInfoInjectorMetadata GetOrBuildBeatInfoMeta(Type beatInfoType)
        {
            return BeatInfoMetaCache.GetOrAdd(beatInfoType, type =>
            {
                ConstructorInfo? defaultCtor = type.GetConstructor(InstanceMemberFlags, null, Type.EmptyTypes, null);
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
                if (f.IsInitOnly || IsCompilerBackingMember(f.Name) || !memberTypePredicate(f.FieldType))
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

        private static string FormatSoundKinds(IReadOnlyDictionary<string, BmsNoteKind> soundKinds)
        {
            if (soundKinds.Count == 0)
            {
                return "<none>";
            }

            var sb = new StringBuilder();
            bool first = true;
            foreach (KeyValuePair<string, BmsNoteKind> kvp in soundKinds)
            {
                if (!first)
                {
                    sb.Append(", ");
                }

                first = false;
                sb.Append(kvp.Key);
                sb.Append('=');
                sb.Append(kvp.Value);
            }

            return sb.ToString();
        }

        private static NotePropertyInjectorMetadata GetOrBuildNotePropertyMeta(Type propType)
        {
            return NotePropertyMetaCache.GetOrAdd(propType, type =>
            {
                ConstructorInfo? defaultCtor = type.GetConstructor(InstanceMemberFlags, null, Type.EmptyTypes, null);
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

        private static object? TryInstantiateArea(Type areaType, object layer, AreaInjectorMetadata areaMeta)
        {
            if (areaMeta.FastLayerCtor is not null)
            {
                try
                {
                    object? created = areaMeta.FastLayerCtor(layer);
                    if (created is not null)
                    {
                        return created;
                    }
                }
                catch
                {
                }
            }

            if (areaMeta.LayerCtor is not null)
            {
                try
                {
                    SingleArgBuffer[0] = layer;
                    object? created = areaMeta.LayerCtor.Invoke(SingleArgBuffer);
                    if (created is not null)
                    {
                        return created;
                    }
                }
                catch (Exception ex)
                {
                    if (LogOnce($"BmsInject.AreaCtor.{areaType.FullName}"))
                    {
                        MelonLogger.Warning($"[BmsInject] Area(Layer) 생성자 호출 실패, 폴백 생성으로 전환합니다: {FormatExceptionMessage(ex)}");
                    }
                }
                finally
                {
                    SingleArgBuffer[0] = null;
                }
            }

            return InstantiateIl2CppObject(areaType);
        }

        // Layer.Lanes를 순서대로 훑어 UID 문자열을 뽑는다. 곡마다 실제 UID 값이 달라질 수 있어
        // "L0/L1..." 같은 이름을 하드코딩하지 않고 항상 런타임에 조회한다.
        private static string[] ResolveLaneUidsInOrder(object layer, int maxCount)
        {
            object? lanesValue = UnwrapAliveIl2Cpp(TryGetMemberByType(layer, "List<Lane>", LayerLanesCandidateNames));
            if (lanesValue is null)
            {
                return Array.Empty<string>();
            }

            var result = new List<string>(maxCount);
            foreach (object? rawLane in EnumerateCollectionItems(lanesValue, maxCount))
            {
                object? lane = UnwrapAliveIl2Cpp(rawLane);
                if (lane is null)
                {
                    continue;
                }

                object? uid = TryGetMemberValue(lane, LaneUidCandidateNames);
                if (uid is string uidText && !string.IsNullOrEmpty(uidText))
                {
                    result.Add(uidText);
                }

                if (result.Count >= maxCount)
                {
                    break;
                }
            }

            return result.ToArray();
        }

        private static bool TryClearCollection(object collection, CollectionAccessor accessor)
        {
            if (accessor.FastClear is not null)
            {
                try
                {
                    accessor.FastClear(collection);
                    return true;
                }
                catch
                {
                }
            }

            if (accessor.ClearMethod is null)
            {
                return false;
            }

            try
            {
                accessor.ClearMethod.Invoke(collection, Array.Empty<object>());
                return true;
            }
            catch (Exception ex)
            {
                if (LogOnce($"BmsInject.ClearFail.{collection.GetType().FullName}"))
                {
                    MelonLogger.Warning($"[BmsInject] 컬렉션 Clear 실패: {FormatExceptionMessage(ex)}");
                }
                return false;
            }
        }

        // 노트 수천 개를 넣는 루프에서 호출마다 object[]를 만들지 않도록 인자 버퍼를 재사용한다.
        // 주입은 메인 스레드에서만 일어나고 Invoke는 동기 호출이라 공유해도 안전하다. 끝나면 참조를 비워
        // IL2CPP 래퍼가 버퍼에 붙잡혀 남지 않게 한다.
        private static readonly object?[] SingleArgBuffer = new object?[1];
        private static readonly object?[] NoteCtorArgBuffer = new object?[3];

        private static bool InvokeAdd(Action<object, object?>? fastAdd, MethodInfo? addMethod, object collection, object item)
        {
            if (fastAdd is not null)
            {
                try
                {
                    fastAdd(collection, item);
                    return true;
                }
                catch
                {
                }
            }

            if (addMethod is null)
            {
                return false;
            }

            try
            {
                SingleArgBuffer[0] = item;
                addMethod.Invoke(collection, SingleArgBuffer);
                return true;
            }
            catch (Exception ex)
            {
                if (LogOnce($"BmsInject.AddFail.{collection.GetType().FullName}"))
                {
                    MelonLogger.Warning($"[BmsInject] 컬렉션 Add 실패: {FormatExceptionMessage(ex)}");
                }
                return false;
            }
            finally
            {
                SingleArgBuffer[0] = null;
            }
        }

        private static bool TryWriteBeatInfoPosition(object beatInfo, BeatInfoInjectorMetadata meta, int beatNumerator, int beatDenominator)
        {
            if (meta.CanWriteDirect)
            {
                try
                {
                    meta.WriteDirect(beatInfo, beatDenominator, beatNumerator);
                    return true;
                }
                catch (Exception ex)
                {
                    if (LogOnce($"BmsInject.WriteBeatInfo.{beatInfo.GetType().FullName}"))
                    {
                        MelonLogger.Warning($"[BmsInject] BeatInfo 직접 쓰기 실패, 이름 기반 폴백으로 전환합니다: {FormatExceptionMessage(ex)}");
                    }
                }
            }

            bool splitSet = TrySetValueByNameCandidates(beatInfo, BeatSplitNames, beatDenominator);
            bool indexSet = TrySetValueByNameCandidates(beatInfo, BeatIndexNames, beatNumerator);
            return splitSet && indexSet;
        }

        private static bool TryCreateNoteAtPosition(
            Type noteType,
            NoteInjectorMetadata noteMeta,
            object area,
            string laneUid,
            object beatInfo,
            out object? newNote)
        {
            newNote = null;

            if (noteMeta.FastCtor3 is not null)
            {
                try
                {
                    newNote = noteMeta.FastCtor3(area, laneUid, beatInfo);
                    if (newNote is not null)
                    {
                        return true;
                    }
                }
                catch
                {
                }
            }

            if (noteMeta.Ctor3 is not null)
            {
                try
                {
                    NoteCtorArgBuffer[0] = area;
                    NoteCtorArgBuffer[1] = laneUid;
                    NoteCtorArgBuffer[2] = beatInfo;
                    newNote = noteMeta.Ctor3.Invoke(NoteCtorArgBuffer);
                    if (newNote is not null)
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    if (LogOnce($"BmsInject.Ctor3Fail.{noteType.FullName}"))
                    {
                        MelonLogger.Warning($"[BmsInject] Note(Area, string, BeatInfo) 생성자 호출 실패, 폴백 생성으로 전환합니다: {FormatExceptionMessage(ex)}");
                    }
                }
                finally
                {
                    Array.Clear(NoteCtorArgBuffer, 0, NoteCtorArgBuffer.Length);
                }
            }

            newNote = InstantiateIl2CppObject(noteType);
            if (newNote is null)
            {
                return false;
            }

            TrySetValueByNameCandidates(newNote, TargetLaneUidNames, laneUid);
            TrySetValueByNameCandidates(newNote, OwnerNames, area);
            TrySetValueByNameCandidates(newNote, BeatInfoNames, beatInfo);
            return true;
        }

        private static void ApplyNotePropertyLinkedState(
            NoteInjectorMetadata noteMeta,
            NotePropertyInjectorMetadata? propMeta,
            object templateNote,
            object? templateExprHolder,
            object newNote,
            BmsNoteKind kind)
        {
            object? linkedEnumVal = propMeta is null
                ? null
                : kind switch
                {
                    BmsNoteKind.HoldStart => propMeta.LinkedStart,
                    BmsNoteKind.HoldEnd => propMeta.LinkedEnd,
                    _ => propMeta.LinkedNone,
                };

            if (propMeta is not null && linkedEnumVal is not null && noteMeta.CanSetProperty
                && (propMeta.FastDefaultCtor is not null || propMeta.DefaultCtor is not null))
            {
                try
                {
                    object? propObj = propMeta.FastDefaultCtor is not null
                        ? propMeta.FastDefaultCtor()
                        : propMeta.DefaultCtor!.Invoke(null);
                    if (propObj is not null)
                    {
                        propMeta.Apply(propObj, templateExprHolder, linkedEnumVal);
                        noteMeta.SetProperty(newNote, propObj);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    if (LogOnce($"BmsInject.NoteProp.{newNote.GetType().FullName}"))
                    {
                        MelonLogger.Warning($"[BmsInject] NoteProperty 직접 생성 실패, 폴백으로 전환합니다: {FormatExceptionMessage(ex)}");
                    }
                }
            }

            // 폴백: Note 생성자가 property를 이미 할당했거나 별도 이름일 때 기존/새 NoteProperty의 linked만 갱신한다.
            string linkedState = kind switch
            {
                BmsNoteKind.HoldStart => "StartPoint",
                BmsNoteKind.HoldEnd => "EndPoint",
                _ => "None",
            };

            object? targetProp = TryGetMemberByType(newNote, "NoteProperty", NotePropertyMemberCandidateNames);
            if (targetProp is null && propMeta?.DefaultCtor is not null)
            {
                try
                {
                    targetProp = propMeta.DefaultCtor.Invoke(null);
                    if (targetProp is not null)
                    {
                        if (templateExprHolder is not null)
                        {
                            TrySetValueByNameCandidates(targetProp, ExpressionHolderNames, templateExprHolder);
                        }

                        TrySetValueByNameCandidates(newNote, NotePropertyNames, targetProp);
                    }
                }
                catch
                {
                    targetProp = null;
                }
            }

            if (targetProp is not null)
            {
                if (templateExprHolder is not null && TryGetMemberValue(targetProp, ExprHolderMemberCandidateNames) is null)
                {
                    TrySetValueByNameCandidates(targetProp, ExpressionHolderNames, templateExprHolder);
                }

                if (linkedEnumVal is not null)
                {
                    TrySetValueByNameCandidates(targetProp, LinkedNames, linkedEnumVal);
                    return;
                }

                object? linkedValue = TryGetMemberValue(targetProp, LinkedReadCandidateNames);
                if (linkedValue is Enum enumVal)
                {
                    if (TryParseLinkedStateCached(enumVal.GetType(), linkedState, out object? parsedLinked))
                    {
                        TrySetValueByNameCandidates(targetProp, LinkedNames, parsedLinked);
                    }
                }
                return;
            }

            // 마지막 방어: templateNote의 property 타입에서 enum 값을 직접 파싱해 설정 시도
            object? fallbackTemplateProp = TryGetMemberByType(templateNote, "NoteProperty", FallbackPropertyCandidateNames);
            if (fallbackTemplateProp is not null)
            {
                object? cloned = InstantiateIl2CppObject(fallbackTemplateProp.GetType());
                if (cloned is not null)
                {
                    if (templateExprHolder is not null)
                    {
                        TrySetValueByNameCandidates(cloned, ExpressionHolderNames, templateExprHolder);
                    }

                    object? linkedValue = TryGetMemberValue(cloned, LinkedReadCandidateNames);
                    if (linkedValue is Enum enumVal)
                    {
                        if (TryParseLinkedStateCached(enumVal.GetType(), linkedState, out object? parsedLinked))
                        {
                            TrySetValueByNameCandidates(cloned, LinkedNames, parsedLinked);
                        }
                    }

                    TrySetValueByNameCandidates(newNote, NotePropertyNames, cloned);
                }
            }
        }
    }
}
