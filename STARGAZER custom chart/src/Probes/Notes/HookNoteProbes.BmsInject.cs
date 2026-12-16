using System;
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

                object? templateLength = UnwrapAliveIl2Cpp(TryGetMemberByType(templateArea, "BeatInfo", AreaLengthCandidateNames));
                object? templateBeatInfo = UnwrapAliveIl2Cpp(TryGetMemberByType(templateNote, "BeatInfo", NoteBeatInfoCandidateNames));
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

                object? templateProp = UnwrapAliveIl2Cpp(TryGetMemberByType(
                    templateNote,
                    "NoteProperty",
                    NotePropertyMemberCandidateNames));
                Type? propType = templateProp?.GetType();
                NotePropertyInjectorMetadata? propMeta = propType is null ? null : GetOrBuildNotePropertyMeta(propType);
                object? templateExprHolder = templateProp is null
                    ? null
                    : UnwrapAliveIl2Cpp(TryGetMemberValue(templateProp, ExprHolderMemberCandidateNames));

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

                    object? notesValue = UnwrapAliveIl2Cpp(areaMeta.FastNotesGetter is not null
                        ? areaMeta.FastNotesGetter(newArea)
                        : TryGetMemberByType(newArea, "List<Note>", AreaNotesCandidateNames));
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
    }
}
