using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // csproj는 게임의 IL2CPP 인터롭 어셈블리(Il2CppStargazer 네임스페이스가 든 Assembly-CSharp.dll,
        // Il2CppMikazuki.dll 등)를 참조하고, JudgeAllPerfectPatch·NoteMotionSupport는 강타입을 쓴다.
        // 하지만 트랙 주입·복제·메타데이터 계열 지원 코드는 문자열 타입명 + 리플렉션으로 짜여 있고 지금도 그렇다.
        // 인터롭 어셈블리는 게임 버전마다 재생성되므로, 이쪽 타입 이름이 바뀌면 빌드가 깨지는 대신
        // 런타임에 "target not found" / "타입을 찾지 못해" 경고로 드러난다.
        // 트랙 선택 화면에 들어갈 때마다 불리므로 PatchTargetSupport의 캐시된 해석기를 같이 쓴다
        // (전 어셈블리 순회는 첫 호출 1회뿐, 네임스페이스 변경 시 짧은 이름 폴백 포함).
        private static Type? FindType(string typeName) => ResolveGameType(typeName);

        private static readonly string[] ArtistLangCodes = { "KR", "EN", "JP", "CN", "TW" };
        private static readonly string[] DisplayNameCandidates = { "displayname" };
        private static readonly string[] DisplayNameEnCandidates = { "displaynameen" };
        private static readonly string[] ComposerCandidates = { "composer" };
        private static readonly string[] ArtistInfosCandidates = { "artistinfos" };
        private static readonly string[] ArtistInfosReadCandidateNames = { "artistInfos", "ArtistInfos" };
        private static readonly string[] TrackMetaDataCandidateNames = { "_metaData", "metaData", "MetaData", "m_metaData" };

        private static readonly ConcurrentDictionary<Type, MemberSetter> ArtistInfosSetterCache =
            new ConcurrentDictionary<Type, MemberSetter>();

        private static readonly ConcurrentDictionary<Type, MemberAccessor> TrackMetaFallbackCache =
            new ConcurrentDictionary<Type, MemberAccessor>();

        // Il2CppObjectBase.TryCast<T>()의 리플렉션판(CastToType 위임).
        // 대상 타입과 호환되지 않는 포인터를 (IntPtr) 생성자로 강제 래핑해 타입 혼동이 나지 않도록 한다.
        private static object? CastToConcreteTrackData(object track, Type targetType)
        {
            try
            {
                object? cast = CastToType(track, targetType);
                if (cast is null && EnableTrackSelectorVerboseLogging)
                {
                    MelonLogger.Warning($"[TrackSelector.Set.Dump] CastToConcreteTrackData 변환 불가: {track.GetType().FullName} -> {targetType.FullName}");
                }

                return cast;
            }
            catch (Exception ex)
            {
                if (EnableTrackSelectorVerboseLogging)
                {
                    MelonLogger.Warning($"[TrackSelector.Set.Dump] CastToConcreteTrackData 실패: {ex.Message}");
                }
            }
            return null;
        }

        private static void ApplyStartingPointMetadataOverrides(
            object track,
            Type concreteTrackType,
            string displayName,
            string composer)
        {
            try
            {
                object? metaObj = GetTrackMetaDataObject(track);
                if (metaObj is null)
                {
                    object? concreteTrack = CastToConcreteTrackData(track, concreteTrackType);
                    metaObj = concreteTrack is null ? null : GetTrackMetaDataObject(concreteTrack);
                }
                if (metaObj is null)
                {
                    MelonLogger.Warning($"[TrackSelector.Set] startingpoint 메타데이터를 찾지 못했습니다: requested={displayName}");
                    return;
                }

                bool displayNameChanged = TrySetValueByNameCandidates(metaObj, DisplayNameCandidates, displayName);
                bool displayNameEnChanged = TrySetValueByNameCandidates(metaObj, DisplayNameEnCandidates, displayName);
                bool composerChanged = TrySetValueByNameCandidates(metaObj, ComposerCandidates, composer);
                string actualDisplayName = TryGetMemberValue(metaObj, metaObj.GetType(), "displayName")?.ToString()
                                           ?? TryGetMemberValue(metaObj, metaObj.GetType(), "DisplayName")?.ToString()
                                           ?? "<unreadable>";

                if (CustomConfig.TrackSelectorVerboseLogging && (displayNameChanged || displayNameEnChanged || composerChanged))
                {
                    MelonLogger.Msg($"[TrackSelector.Set] startingpoint 메타데이터 수정: requested={displayName}, actual={actualDisplayName}, displayChanged={displayNameChanged}, composerChanged={composerChanged}");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[TrackSelector.Set] startingpoint 메타데이터 수정 실패: {ex.Message}");
            }
        }

        // overrideValue가 있으면 원본에 있던 모든 언어 키의 값을 그것으로 바꾼다. 예전에는 원본을 그대로 복사한 뒤
        // ArtistLangCodes(KR/EN/JP/CN/TW)만 덮어써서, 업데이트로 다른 언어 키(예: "ko", "en-US", 새 언어)가 생기면
        // 그 언어에서는 커스텀 곡에 공식 Starting Point 아티스트가 그대로 보였다.
        private static Il2CppSystem.Collections.Generic.Dictionary<string, string> CreateClonedArtistInfosDictionary(object? sourceDict, string? overrideValue = null)
        {
            var fresh = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            object? aliveSource = UnwrapAliveIl2Cpp(sourceDict);
            Il2CppSystem.Collections.Generic.Dictionary<string, string>? src =
                aliveSource as Il2CppSystem.Collections.Generic.Dictionary<string, string>
                ?? (aliveSource as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)?.TryCast<Il2CppSystem.Collections.Generic.Dictionary<string, string>>();

            if (src is not null && src.Pointer != IntPtr.Zero)
            {
                var enumerator = src.GetEnumerator();
                try
                {
                    while (enumerator.MoveNext())
                    {
                        var entry = enumerator.Current;
                        if (entry.Key is not null)
                        {
                            fresh[entry.Key] = overrideValue ?? entry.Value;
                        }
                    }
                }
                finally
                {
                    enumerator.Dispose();
                }
            }

            return fresh;
        }

        private static bool TrySetArtistInfosDictionary(object metaObj, Il2CppSystem.Collections.Generic.Dictionary<string, string> dict)
        {
            if (TrySetValueByNameCandidates(metaObj, ArtistInfosCandidates, dict))
            {
                return true;
            }

            MemberSetter setter = ArtistInfosSetterCache.GetOrAdd(metaObj.GetType(), ResolveArtistInfosSetter);
            return !setter.IsEmpty && setter.TrySetValue(metaObj, dict);
        }

        // 이름으로 못 찾으면 형식이 Dictionary<string,string>인 멤버가 하나뿐일 때만 쓴다(프로퍼티 먼저, 없으면 필드).
        private static MemberSetter ResolveArtistInfosSetter(Type type)
        {
            (PropertyInfo? prop, int propCount) = FindUniqueCandidate(
                PatchResolutionLogic.SafeGetProperties(type, InstanceMemberFlags),
                static p => p.CanWrite && PatchResolutionLogic.SafeGetIndexParameters(p) is { Length: 0 } && IsArtistInfosMember(p.Name, p.PropertyType));
            if (propCount == 1)
            {
                return new MemberSetter(prop, null, null);
            }

            if (propCount > 1)
            {
                WarnAmbiguousArtistInfos(type, "프로퍼티", "Prop", propCount);
                return MemberSetter.Empty;
            }

            (FieldInfo? field, int fieldCount) = FindUniqueCandidate(
                PatchResolutionLogic.SafeGetFields(type, InstanceMemberFlags),
                static f => !f.IsInitOnly && !f.IsLiteral && IsArtistInfosMember(f.Name, f.FieldType));
            if (fieldCount == 1)
            {
                return new MemberSetter(null, field, null);
            }

            if (fieldCount > 1)
            {
                WarnAmbiguousArtistInfos(type, "필드", "Field", fieldCount);
            }

            return MemberSetter.Empty;
        }

        private static (T? Single, int Count) FindUniqueCandidate<T>(T[] items, Func<T, bool> predicate) where T : class
        {
            T? single = null;
            int count = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (!predicate(items[i]))
                {
                    continue;
                }

                count++;
                if (count == 1)
                {
                    single = items[i];
                }
                else
                {
                    single = null;
                }
            }

            return (single, count);
        }

        private static bool IsArtistInfosMember(string name, Type memberType) =>
            !IsCompilerBackingMember(name) && MatchesShortTypeName(memberType, "Dictionary<String,String>", matchGenericArgs: true);

        private static void WarnAmbiguousArtistInfos(Type type, string kind, string key, int count)
        {
            if (LogOnce($"TrackSelector.artistInfos.ambiguous{key}.{type.FullName}"))
            {
                MelonLogger.Warning($"[TrackSelector.Set] {type.FullName} 에 Dictionary<string,string> {kind} 후보가 {count}개라 모호하여 연결하지 않습니다.");
            }
        }

        private static void DetachArtistInfosDictionary(object sourceMeta, object targetMeta, string? artistOverride = null)
        {
            try
            {
                object? sourceDict = TryGetMemberByType(sourceMeta, "Dictionary<String,String>", ArtistInfosReadCandidateNames);
                string? overrideValue = string.IsNullOrEmpty(artistOverride) ? null : artistOverride;
                var fresh = CreateClonedArtistInfosDictionary(sourceDict, overrideValue);
                if (overrideValue is not null)
                {
                    foreach (string lang in ArtistLangCodes)
                    {
                        fresh[lang] = overrideValue;
                    }
                }
                if (!TrySetArtistInfosDictionary(targetMeta, fresh) && LogOnce("TrackSelector.artistInfos.detach"))
                {
                    MelonLogger.Warning($"[TrackSelector.Set] {targetMeta.GetType().Name}에 독립 artistInfos 딕셔너리를 연결하지 못했습니다(이후 생략).");
                }
            }
            catch (Exception ex)
            {
                if (LogOnce($"TrackSelector.artistInfos.detach.{ex.GetType().Name}"))
                {
                    MelonLogger.Warning($"[TrackSelector.Set] 독립 artistInfos 복제 실패(이후 생략): {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static object? GetTrackMetaDataObject(object concreteTrack)
        {
            object? aliveTrack = UnwrapAliveIl2Cpp(concreteTrack);
            if (aliveTrack is null)
            {
                return null;
            }
            concreteTrack = aliveTrack;

            object? metaObj = TryGetMemberByType(
                concreteTrack,
                "INNER_TrackMetaData",
                TrackMetaDataCandidateNames);
            if (metaObj is not null)
            {
                return metaObj;
            }

            // 이름에 "meta"를 포함하는 멤버가 복수 INNER_TrackMetaData로 인해 모호했을 때의 캐시된 폴백 스캔
            MemberAccessor fallback = TrackMetaFallbackCache.GetOrAdd(concreteTrack.GetType(), ct =>
            {
                foreach (FieldInfo candidate in PatchResolutionLogic.SafeGetFields(ct, InstanceMemberFlags))
                {
                    if (!IsCompilerBackingMember(candidate.Name)
                        && IsMetaCandidateType(candidate.FieldType)
                        && candidate.Name.IndexOf("meta", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return new MemberAccessor(candidate.Name, null, candidate, null);
                    }
                }

                foreach (PropertyInfo candidate in PatchResolutionLogic.SafeGetProperties(ct, InstanceMemberFlags))
                {
                    if (candidate.CanRead && PatchResolutionLogic.SafeGetIndexParameters(candidate) is { Length: 0 }
                        && !IsCompilerBackingMember(candidate.Name)
                        && IsMetaCandidateType(candidate.PropertyType)
                        && candidate.Name.IndexOf("meta", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return new MemberAccessor(candidate.Name, candidate, null, null);
                    }
                }

                return MemberAccessor.Empty;
            });

            return fallback.IsEmpty ? null : fallback.GetValue(concreteTrack);
        }

        private static bool IsMetaCandidateType(Type type)
        {
            return !type.IsPrimitive && !type.IsEnum && type != typeof(string);
        }

    }
}
