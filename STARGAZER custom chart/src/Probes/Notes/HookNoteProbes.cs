using System;
using System.Collections.Generic;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 메인 스레드 전용: 마지막으로 처리한 Pattern의 IL2CPP 포인터. PlayerBase.Play마다 비운다(UpdateCustomChartPlayState).
        private static IntPtr LastProbedPatternPtr;

        private static void ProbeNoteArrayMembers(object? instance, string source)
        {
            try
            {
                object? aliveInstance = UnwrapAliveIl2Cpp(instance);
                if (aliveInstance is null || !IsCustomChartPlayActive || CurrentPlayAlbum is null)
                {
                    return;
                }
                instance = aliveInstance;

                // 1차(람다 Postfix)와 2차(onCompleted 래퍼)가 둘 다 살아 있으면 같은 Pattern이 두 번 들어온다.
                // 관리 래퍼 객체는 호출마다 새로 만들어질 수 있어 ReferenceEquals가 아니라 IL2CPP 네이티브 포인터로 비교한다.
                IntPtr patternPtr = IntPtr.Zero;
                bool trackPatternDedupe = source.StartsWith("PatternLoader.", StringComparison.Ordinal);
                if (trackPatternDedupe)
                {
                    patternPtr = TryGetIl2CppPointer(instance);
                    if (patternPtr != IntPtr.Zero && patternPtr == LastProbedPatternPtr)
                    {
                        MelonLogger.Msg($"[NoteProbe] 이미 처리한 패턴 인스턴스({source})이므로 중복 BMS 주입을 건너뜁니다.");
                        return;
                    }
                }

                object? layersValue = UnwrapAliveIl2Cpp(TryGetMemberByType(instance, "List<Layer>", "Layers", "layers"));
                if (layersValue is null)
                {
                    MelonLogger.Warning($"[NoteProbe] {source} Pattern.Layers를 찾지 못했습니다.");
                    return;
                }

                object? firstLayer = null;
                object? firstAreasValue = null;
                object? templateArea = null;
                object? templateNote = null;
                var allLayerAreas = new List<object>();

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

                    allLayerAreas.Add(areasValue);
                    if (templateNote is not null)
                    {
                        continue;
                    }

                    foreach (object? rawArea in EnumerateCollectionItems(areasValue, 128))
                    {
                        object? area = UnwrapAliveIl2Cpp(rawArea);
                        if (area is null)
                        {
                            continue;
                        }

                        object? notesValue = UnwrapAliveIl2Cpp(TryGetMemberByType(area, "List<Note>", AreaNotesCandidateNames));
                        if (notesValue is null)
                        {
                            continue;
                        }

                        foreach (object? rawNote in EnumerateCollectionItems(notesValue, 8))
                        {
                            object? note = UnwrapAliveIl2Cpp(rawNote);
                            if (note is not null)
                            {
                                firstLayer = layer;
                                firstAreasValue = areasValue;
                                templateArea = area;
                                templateNote = note;
                                break;
                            }
                        }

                        if (templateNote is not null)
                        {
                            break;
                        }
                    }
                }

                if (firstLayer is null || firstAreasValue is null || templateArea is null || templateNote is null)
                {
                    MelonLogger.Warning($"[NoteProbe] {source} 템플릿 Layer/Area/Note를 찾지 못해 BMS 주입을 건너뜁니다.");
                    return;
                }

                IntPtr firstAreasPtr = TryGetIl2CppPointer(firstAreasValue);
                var extraLayerAreas = new List<object>(Math.Max(0, allLayerAreas.Count - 1));
                for (int i = 0; i < allLayerAreas.Count; i++)
                {
                    object candidateAreas = allLayerAreas[i];
                    if (ReferenceEquals(candidateAreas, firstAreasValue))
                    {
                        continue;
                    }

                    if (firstAreasPtr != IntPtr.Zero && TryGetIl2CppPointer(candidateAreas) == firstAreasPtr)
                    {
                        continue;
                    }

                    extraLayerAreas.Add(candidateAreas);
                }

                if (TryInjectBmsChart(firstLayer, firstAreasValue, templateArea, templateNote, extraLayerAreas)
                    && trackPatternDedupe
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
    }
}
