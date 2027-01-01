using System;
using System.Collections.Generic;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 메인 스레드 전용: 마지막으로 처리한 Pattern의 IL2CPP 포인터. PlayerBase.Play마다 비운다(UpdateCustomChartPlayState).
        private static IntPtr LastProbedPatternPtr;

        // BMS를 주입할 때 본으로 삼는 공식 레이어·구역·노트와, 비워야 할 나머지 레이어의 구역 목록.
        private sealed class NoteTemplate
        {
            public object? Layer;
            public object? Areas;
            public object? Area;
            public object? Note;
            public readonly List<object> AllLayerAreas = new List<object>();

            public bool IsComplete => Layer is not null && Areas is not null && Area is not null && Note is not null;
        }

        private static void ProbeNoteArrayMembers(object? instance, string source)
        {
            try
            {
                object? pattern = UnwrapAliveIl2Cpp(instance);
                if (pattern is null || !IsCustomChartPlayActive || CurrentPlayAlbum is null)
                {
                    return;
                }

                // 1차(람다 Postfix)와 2차(onCompleted 래퍼)가 둘 다 살아 있으면 같은 Pattern이 두 번 들어온다.
                // 관리 래퍼 객체는 호출마다 새로 만들어질 수 있어 ReferenceEquals가 아니라 IL2CPP 네이티브 포인터로 비교한다.
                IntPtr patternPtr = source.StartsWith("PatternLoader.", StringComparison.Ordinal)
                    ? TryGetIl2CppPointer(pattern)
                    : IntPtr.Zero;
                if (patternPtr != IntPtr.Zero && patternPtr == LastProbedPatternPtr)
                {
                    MelonLogger.Msg($"[NoteProbe] 이미 처리한 패턴 인스턴스({source})이므로 중복 BMS 주입을 건너뜁니다.");
                    return;
                }

                object? layersValue = UnwrapAliveIl2Cpp(TryGetMemberByType(pattern, "List<Layer>", "Layers", "layers"));
                if (layersValue is null)
                {
                    MelonLogger.Warning($"[NoteProbe] {source} Pattern.Layers를 찾지 못했습니다.");
                    return;
                }

                NoteTemplate template = FindNoteTemplate(layersValue);
                if (!template.IsComplete)
                {
                    MelonLogger.Warning($"[NoteProbe] {source} 템플릿 Layer/Area/Note를 찾지 못해 BMS 주입을 건너뜁니다.");
                    return;
                }

                List<object> extraLayerAreas = CollectExtraLayerAreas(template.AllLayerAreas, template.Areas!);
                if (TryInjectBmsChart(template.Layer!, template.Areas!, template.Area!, template.Note!, extraLayerAreas)
                    && patternPtr != IntPtr.Zero)
                {
                    LastProbedPatternPtr = patternPtr;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[NoteProbe] {source} failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        // 모든 레이어의 구역 목록을 모으면서, 노트가 하나라도 있는 첫 구역을 본으로 고른다.
        private static NoteTemplate FindNoteTemplate(object layersValue)
        {
            var template = new NoteTemplate();
            foreach (object? rawLayer in EnumerateCollectionItems(layersValue, 12))
            {
                object? layer = UnwrapAliveIl2Cpp(rawLayer);
                if (layer is null)
                {
                    continue;
                }

                object? areasValue = UnwrapAliveIl2Cpp(TryGetMemberByType(layer, "List<Area>", LayerAreasCandidateNames));
                if (areasValue is null)
                {
                    continue;
                }

                template.AllLayerAreas.Add(areasValue);
                if (template.Note is null && TryFindFirstNote(areasValue, out object? area, out object? note))
                {
                    template.Layer = layer;
                    template.Areas = areasValue;
                    template.Area = area;
                    template.Note = note;
                }
            }

            return template;
        }

        private static bool TryFindFirstNote(object areasValue, out object? foundArea, out object? foundNote)
        {
            foreach (object? rawArea in EnumerateCollectionItems(areasValue, 128))
            {
                object? area = UnwrapAliveIl2Cpp(rawArea);
                object? notesValue = area is null
                    ? null
                    : UnwrapAliveIl2Cpp(TryGetMemberByType(area, "List<Note>", AreaNotesCandidateNames));
                if (notesValue is null)
                {
                    continue;
                }

                foreach (object? rawNote in EnumerateCollectionItems(notesValue, 8))
                {
                    object? note = UnwrapAliveIl2Cpp(rawNote);
                    if (note is not null)
                    {
                        foundArea = area;
                        foundNote = note;
                        return true;
                    }
                }
            }

            foundArea = null;
            foundNote = null;
            return false;
        }

        // 본으로 고른 레이어를 뺀 나머지 구역 목록. 같은 목록이 다른 래퍼로 잡혀도 네이티브 포인터로 걸러 낸다.
        private static List<object> CollectExtraLayerAreas(List<object> allLayerAreas, object templateAreas)
        {
            IntPtr templatePtr = TryGetIl2CppPointer(templateAreas);
            var extraLayerAreas = new List<object>(Math.Max(0, allLayerAreas.Count - 1));
            for (int i = 0; i < allLayerAreas.Count; i++)
            {
                object candidate = allLayerAreas[i];
                bool isTemplate = ReferenceEquals(candidate, templateAreas)
                    || (templatePtr != IntPtr.Zero && TryGetIl2CppPointer(candidate) == templatePtr);
                if (!isTemplate)
                {
                    extraLayerAreas.Add(candidate);
                }
            }

            return extraLayerAreas;
        }
    }
}
