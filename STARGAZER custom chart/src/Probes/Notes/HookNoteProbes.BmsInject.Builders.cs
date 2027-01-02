using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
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

            bool laneSet = TrySetValueByNameCandidates(newNote, TargetLaneUidNames, laneUid);
            TrySetValueByNameCandidates(newNote, OwnerNames, area);
            bool beatSet = TrySetValueByNameCandidates(newNote, BeatInfoNames, beatInfo);
            return laneSet && beatSet;
        }

        // 롱노트 시작·끝 표시(NoteProperty.linked)를 새 노트에 넣는다. 빠른 길부터 차례로 세 가지를 시도한다.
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

            if (propMeta is not null && linkedEnumVal is not null
                && TryAttachNewNoteProperty(noteMeta, propMeta, templateExprHolder, newNote, linkedEnumVal))
            {
                return;
            }

            string linkedState = kind switch
            {
                BmsNoteKind.HoldStart => "StartPoint",
                BmsNoteKind.HoldEnd => "EndPoint",
                _ => "None",
            };

            if (!TryUpdateExistingNoteProperty(propMeta, templateExprHolder, newNote, linkedEnumVal, linkedState))
            {
                AttachNotePropertyFromTemplate(templateNote, templateExprHolder, newNote, linkedState);
            }
        }

        private static bool TryAttachNewNoteProperty(
            NoteInjectorMetadata noteMeta,
            NotePropertyInjectorMetadata propMeta,
            object? templateExprHolder,
            object newNote,
            object linkedEnumVal)
        {
            if (!noteMeta.CanSetProperty || (propMeta.FastDefaultCtor is null && propMeta.DefaultCtor is null))
            {
                return false;
            }

            try
            {
                object? propObj = propMeta.FastDefaultCtor is not null
                    ? propMeta.FastDefaultCtor()
                    : propMeta.DefaultCtor!.Invoke(null);
                if (propObj is null)
                {
                    return false;
                }

                propMeta.Apply(propObj, templateExprHolder, linkedEnumVal);
                noteMeta.SetProperty(newNote, propObj);
                return true;
            }
            catch (Exception ex)
            {
                if (LogOnce($"BmsInject.NoteProp.{newNote.GetType().FullName}"))
                {
                    MelonLogger.Warning($"[BmsInject] NoteProperty 직접 생성 실패, 폴백으로 전환합니다: {FormatExceptionMessage(ex)}");
                }

                return false;
            }
        }

        // 폴백: Note 생성자가 property를 이미 할당했거나 별도 이름일 때 기존/새 NoteProperty의 linked만 갱신한다.
        private static bool TryUpdateExistingNoteProperty(
            NotePropertyInjectorMetadata? propMeta,
            object? templateExprHolder,
            object newNote,
            object? linkedEnumVal,
            string linkedState)
        {
            object? targetProp = TryGetMemberByType(newNote, "NoteProperty", NotePropertyMemberCandidateNames)
                ?? TryAttachDefaultNoteProperty(propMeta, templateExprHolder, newNote);
            if (targetProp is null)
            {
                return false;
            }

            ApplyTemplateExpressionHolder(targetProp, templateExprHolder, onlyIfUnset: true);

            if (linkedEnumVal is not null)
            {
                TrySetValueByNameCandidates(targetProp, LinkedNames, linkedEnumVal);
            }
            else
            {
                SetLinkedStateByName(targetProp, linkedState);
            }

            return true;
        }

        private static void ApplyTemplateExpressionHolder(object targetProp, object? templateExprHolder, bool onlyIfUnset = false)
        {
            if (templateExprHolder is null)
            {
                return;
            }

            if (onlyIfUnset && TryGetMemberValue(targetProp, ExprHolderMemberCandidateNames) is not null)
            {
                return;
            }

            TrySetValueByNameCandidates(targetProp, ExpressionHolderNames, templateExprHolder);
        }

        private static object? TryAttachDefaultNoteProperty(
            NotePropertyInjectorMetadata? propMeta,
            object? templateExprHolder,
            object newNote)
        {
            if (propMeta?.DefaultCtor is null)
            {
                return null;
            }

            try
            {
                object? created = propMeta.DefaultCtor.Invoke(null);
                if (created is not null)
                {
                    ApplyTemplateExpressionHolder(created, templateExprHolder);
                    TrySetValueByNameCandidates(newNote, NotePropertyNames, created);
                }

                return created;
            }
            catch
            {
                // 생성자가 막히면 템플릿 노트의 NoteProperty 형식으로 다시 시도한다(AttachNotePropertyFromTemplate).
                return null;
            }
        }

        // 마지막 방어: templateNote의 property 타입에서 enum 값을 직접 파싱해 설정 시도
        private static void AttachNotePropertyFromTemplate(
            object templateNote,
            object? templateExprHolder,
            object newNote,
            string linkedState)
        {
            object? templateProp = TryGetMemberByType(templateNote, "NoteProperty", FallbackPropertyCandidateNames);
            object? created = templateProp is null ? null : InstantiateIl2CppObject(templateProp.GetType());
            if (created is null)
            {
                return;
            }

            ApplyTemplateExpressionHolder(created, templateExprHolder);
            SetLinkedStateByName(created, linkedState);
            TrySetValueByNameCandidates(newNote, NotePropertyNames, created);
        }

        private static void SetLinkedStateByName(object noteProperty, string linkedState)
        {
            if (TryGetMemberValue(noteProperty, LinkedReadCandidateNames) is Enum current
                && TryParseLinkedStateCached(current.GetType(), linkedState, out object? parsedLinked))
            {
                TrySetValueByNameCandidates(noteProperty, LinkedNames, parsedLinked);
            }
        }
    }
}
