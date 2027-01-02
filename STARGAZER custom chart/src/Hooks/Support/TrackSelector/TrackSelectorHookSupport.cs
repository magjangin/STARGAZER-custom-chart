using System;
using System.Collections.Generic;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static void WarnCloneTypeFallback(string expected, Type resolved)
        {
            if (LogOnce($"TrackSelector.CloneTypeFallback.{expected}"))
            {
                MelonLogger.Warning($"[HookPatch][resolve] {expected} 형식을 이름으로 찾지 못해 복제 원본 객체의 형식 {resolved.FullName} 을(를) 씁니다.");
            }
        }

        // [Health] 요약에 "커스텀 곡 주입 (목록에 든 앨범 수/전체 앨범 수)"로 남긴다. 업데이트로 복제(생성자·메타데이터)나
        // Insert가 깨지면 곡 선택 화면에 커스텀 곡이 안 보이는데, 예전에는 흩어진 경고만 있어 Health 블록만 보고는 몰랐다.
        private const string InjectionHealthFeature = "커스텀 곡 주입";

        private static bool HasAnyCollectionItem(object tracks)
        {
            foreach (object? _ in EnumerateCollectionItems(tracks, 1))
            {
                return true;
            }

            return false;
        }

        private static bool HasAnyNullClonePtr(List<int> missingAlbums, IntPtr?[] clonePtrs)
        {
            for (int i = 0; i < missingAlbums.Count; i++)
            {
                if (clonePtrs[missingAlbums[i]] is null)
                {
                    return true;
                }
            }

            return false;
        }

        private static void HandleTrackSelectorSetTracks(object? tracks)
        {
            object? aliveTracks = UnwrapAliveIl2Cpp(tracks);
            if (aliveTracks is null)
            {
                return;
            }
            tracks = aliveTracks;

            try
            {
                ResetPlaySessionState();
                if (EnableTrackSelectorVerboseLogging)
                {
                    MelonLogger.Msg("[TrackSelector.Set] TrackSelector의 Set 메서드가 호출되었습니다!");
                }

                IReadOnlyList<CustomAlbum> albums = CustomAlbumRegistry.GetAlbums();
                if (albums.Count == 0)
                {
                    MelonLogger.Msg("[TrackSelector.Set] hwa에 앨범이 없어 주입을 건너뜁니다.");
                    return;
                }

                int trackCount = TryGetCollectionCount(tracks) ?? -1; // -1 = 개수를 못 읽음
                if (trackCount == 0 || (trackCount < 0 && !HasAnyCollectionItem(tracks)))
                {
                    MelonLogger.Msg("[TrackSelector.Set] 트랙 리스트가 비어 있습니다.");
                    return;
                }

                trackCount = Math.Max(trackCount, 0);
                int enumerateLimit = Math.Max(8, trackCount > 0 ? trackCount : 2048);

                if (EnableTrackSelectorVerboseLogging)
                {
                    LogTrackSelectorSample(tracks, trackCount);
                }

                InjectMissingAlbums(tracks, albums, trackCount, enumerateLimit);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[TrackSelector.Set] 처리 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void InjectMissingAlbums(object tracks, IReadOnlyList<CustomAlbum> albums, int trackCount, int enumerateLimit)
        {
            // 앨범마다 기존 복제본을 재사용한다. 목록(정렬·필터로 새로 만든 목록 포함)에 이미 들어 있는 복제본은
            // 다시 넣지 않는다 — 첫 항목 검사만으로는 정렬된 목록 중간의 복제본을 못 보고 중복 삽입할 수 있다.
            // 1회 순회로 목록에 이미 든 커스텀 트랙 포인터와 복제 원본 후보(비커스텀)를 함께 수집한다.
            (HashSet<IntPtr> presentClonePtrs, List<object> nonCustomTracks) = CollectPresentClonesAndCandidates(tracks, trackCount, enumerateLimit);

            IntPtr?[] clonePtrs = CollectClonePointers(albums);

            List<int> missingAlbums = CustomTrackInjectionLogic.FindAlbumsMissingFromList(clonePtrs, presentClonePtrs);
            int alreadyPresent = albums.Count - missingAlbums.Count;
            if (missingAlbums.Count == 0)
            {
                HookHealth.ReportCurrent(InjectionHealthFeature, albums.Count, albums.Count);
                if (EnableTrackSelectorVerboseLogging)
                {
                    MelonLogger.Msg("[TrackSelector.Set] 모든 커스텀 트랙이 이미 목록에 있어 추가 주입을 건너뜁니다.");
                }
                return;
            }

            // 새로 복제해야 하는 앨범이 있을 때만 복제 원본을 찾는다(재사용만 하면 원본 탐색 불필요).
            object? source = null;
            Type? concreteTrackType = null;
            Type? concreteMetaType = null;
            if (HasAnyNullClonePtr(missingAlbums, clonePtrs))
            {
                source = ResolveCloneSourceAndTypes(nonCustomTracks, out concreteTrackType, out concreteMetaType);
            }

            List<(object Track, CustomAlbum Album)> pending = BuildPendingCustomTracks(
                albums, missingAlbums, source, concreteTrackType, concreteMetaType, out int reused);

            if (pending.Count == 0)
            {
                MelonLogger.Warning("[TrackSelector.Set] 넣을 커스텀 트랙이 없어(복제 실패/원본 없음) 주입을 건너뜁니다.");
                HookHealth.ReportCurrent(InjectionHealthFeature, alreadyPresent, albums.Count, source is null ? "복제 원본(startingpoint) 또는 복제 형식 없음" : "트랙 복제 실패");
                return;
            }

            InsertPendingCustomTracks(tracks, pending, albums.Count, alreadyPresent, reused, trackCount);
        }

        private static IntPtr?[] CollectClonePointers(IReadOnlyList<CustomAlbum> albums)
        {
            var clonePtrs = new IntPtr?[albums.Count];
            for (int i = 0; i < albums.Count; i++)
            {
                clonePtrs[i] = TryGetInjectedClone(albums[i], out IntPtr clonePtr, out _) ? clonePtr : null;
            }

            return clonePtrs;
        }

        private static void LogTrackSelectorSample(object tracks, int trackCount)
        {
            MelonLogger.Msg($"[TrackSelector.Set] 트랙 데이터 리스트: count={trackCount}");
            int i = 0;
            foreach (object? track in EnumerateCollectionItems(tracks, 5))
            {
                if (track is null)
                {
                    MelonLogger.Msg($"[TrackSelector.Set] - 트랙 {i}: null");
                }
                else
                {
                    Type concreteType = track.GetType();
                    string displayName = TryGetMemberValue(track, concreteType, "TrackDisplayName")?.ToString() ?? "?";
                    string displayNameEn = TryGetMemberValue(track, concreteType, "TrackDisplayNameEN")?.ToString() ?? "?";
                    MelonLogger.Msg($"[TrackSelector.Set] - 트랙 {i}: type={concreteType.FullName ?? concreteType.Name}, TrackDisplayName={displayName}, TrackDisplayNameEN={displayNameEn}");
                }
                i++;
            }
        }

        private static (HashSet<IntPtr> PresentClonePtrs, List<object> NonCustomTracks) CollectPresentClonesAndCandidates(
            object tracks,
            int trackCount,
            int enumerateLimit)
        {
            var presentClonePtrs = new HashSet<IntPtr>();
            var nonCustomTracks = new List<object>(Math.Min(Math.Max(trackCount, 16), 256));
            foreach (object? rawItem in EnumerateCollectionItems(tracks, enumerateLimit))
            {
                object? item = UnwrapAliveIl2Cpp(rawItem);
                if (item is null)
                {
                    continue;
                }

                IntPtr itemPtr = TryGetIl2CppPointer(item);
                if (itemPtr != IntPtr.Zero && InjectedCustomTrackAlbums.ContainsKey(itemPtr))
                {
                    presentClonePtrs.Add(itemPtr);
                }
                else
                {
                    nonCustomTracks.Add(item);
                }
            }

            return (presentClonePtrs, nonCustomTracks);
        }

        private static object? ResolveCloneSourceAndTypes(
            List<object> nonCustomTracks,
            out Type? concreteTrackType,
            out Type? concreteMetaType)
        {
            // ID가 정확히 "startingpoint"인 트랙을 우선한다(Jazz Arrange 등 접두 일치 변형이 먼저 나와도 원곡을 복제).
            object? source = CloneSourceSelection.Pick(
                nonCustomTracks,
                GetTrackIdText,
                out bool exactSourceMatch);
            if (source is null)
            {
                MelonLogger.Msg("[TrackSelector.Set] startingpoint 트랙을 찾지 못했습니다. 새 복제는 건너뛰고 기존 복제본만 다시 넣습니다.");
            }
            else if (!exactSourceMatch && LogOnce("TrackSelector.CloneSource.Prefix"))
            {
                MelonLogger.Warning("[TrackSelector.Set] ID가 정확히 'startingpoint'인 트랙이 없어 접두 일치 트랙을 복제 원본으로 씁니다. 게임 업데이트로 ID가 바뀌었는지 확인하세요.");
            }

            concreteTrackType = FindType("Il2CppStargazer.TrackLoader+INNER_TrackData");
            concreteMetaType = FindType("Il2CppStargazer.TrackLoader+INNER_TrackMetaData");

            // 업데이트 내성: 이름으로 못 찾으면(중첩 타입 개명·이동) 복제 원본 객체의 실제 형식에서 얻는다.
            // 목록 항목은 구체 INNER_TrackData 래퍼로 오므로 그 형식과 그 메타데이터 형식이 곧 복제 대상이다.
            // 인터페이스(ITrackData) 래퍼로 오면 생성자가 없어 복제가 안 되므로 구체 클래스일 때만 쓴다.
            if (source is not null)
            {
                if (concreteTrackType is null && IsConcreteIl2CppClass(source.GetType()))
                {
                    concreteTrackType = source.GetType();
                    WarnCloneTypeFallback("INNER_TrackData", concreteTrackType);
                }

                if (concreteMetaType is null && GetTrackMetaDataObject(source) is { } sourceMeta
                    && IsConcreteIl2CppClass(sourceMeta.GetType()))
                {
                    concreteMetaType = sourceMeta.GetType();
                    WarnCloneTypeFallback("INNER_TrackMetaData", concreteMetaType);
                }
            }

            if (source is not null && (concreteTrackType is null || concreteMetaType is null))
            {
                MelonLogger.Warning("[TrackSelector.Set] INNER_TrackData/INNER_TrackMetaData 타입을 찾지 못해 새 복제를 건너뜁니다.");
                return null;
            }

            return source;
        }

        private static List<(object Track, CustomAlbum Album)> BuildPendingCustomTracks(
            IReadOnlyList<CustomAlbum> albums,
            List<int> missingAlbums,
            object? source,
            Type? concreteTrackType,
            Type? concreteMetaType,
            out int reused)
        {
            // 앨범(hwa 하위 폴더)마다 startingpoint를 한 번만 복제해 독립 트랙으로 만들고, 이후에는 그 객체를 재사용한다.
            var pending = new List<(object Track, CustomAlbum Album)>();
            reused = 0;

            foreach (int albumIndex in missingAlbums)
            {
                CustomAlbum album = albums[albumIndex];
                if (TryGetInjectedClone(album, out _, out object? existing) && existing is not null)
                {
                    pending.Add((existing, album));
                    reused++;
                    continue;
                }

                if (source is null)
                {
                    continue;
                }

                object? clone = CloneTrackData(source, concreteTrackType!, concreteMetaType!, album.Artist);
                if (clone is null)
                {
                    // 곡 선택 화면에 들어올 때마다 다시 시도하지만, 같은 앨범의 실패 경고는 한 번만 남긴다([Health] 요약에는 계속 반영).
                    if (LogOnce($"TrackSelector.CloneFail.{album.Name}"))
                    {
                        MelonLogger.Warning($"[TrackSelector.Set] 트랙 복제 실패로 건너뜁니다(이후 같은 앨범은 로그 생략): {album.Name}");
                    }
                    continue;
                }

                // 커스텀 트랙 식별은 표시명도 TrackID도 아닌 객체 동일성으로 하므로,
                // 표시명에는 "테스트 " 같은 내부용 접두를 붙이지 않는다.
                ApplyStartingPointMetadataOverrides(clone, concreteTrackType!, album.DisplayName, album.Artist);

                // 자켓/BGM/차트가 공식 트랙을 건드리지 않도록, 방금 만든 이 객체만 앨범과 함께 등록한다.
                // 포인터를 못 얻어 식별 등록이 안 된 복제본은 공식 곡으로 오인되므로 목록에 넣지 않는다.
                if (RegisterInjectedCustomTrack(clone, album))
                {
                    pending.Add((clone, album));
                }
            }

            return pending;
        }

        private static void InsertPendingCustomTracks(
            object tracks,
            List<(object Track, CustomAlbum Album)> pending,
            int totalAlbums,
            int alreadyPresent,
            int reused,
            int trackCount)
        {
            // 맨 앞에 하나씩 밀어넣으므로 역순으로 넣어야 앨범 순서대로 보인다.
            int applied = 0;
            var insertedNames = new List<string>(pending.Count);
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (TryInsertAtStart(tracks, pending[i].Track))
                    {
                        applied++;
                        insertedNames.Add(pending[i].Album.DisplayName);
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[TrackSelector.Set] Insert 실패({pending[i].Album.Name}): {FormatExceptionMessage(ex)}");
                }
            }

            int injectedTotal = alreadyPresent + applied;
            HookHealth.ReportCurrent(
                InjectionHealthFeature,
                injectedTotal,
                totalAlbums,
                injectedTotal >= totalAlbums ? null : $"목록에 못 넣은 앨범 {totalAlbums - injectedTotal}개(복제/Insert 실패 — 위쪽 [TrackSelector.Set] 경고 확인)");

            if (applied > 0)
            {
                insertedNames.Reverse();
                int updatedCount = TryGetCollectionCount(tracks) ?? (trackCount + applied);
                string names = string.Join(", ", insertedNames);
                MelonLogger.Msg($"[TrackSelector.Set] 커스텀 트랙을 주입했습니다! 적용={applied}/{totalAlbums} (재사용 {reused}) 현재 트랙 수: {updatedCount} ({names})");
            }
            else
            {
                MelonLogger.Warning("[TrackSelector.Set] 커스텀 트랙 Insert 호출에 실패했습니다.");
            }
        }
    }
}
