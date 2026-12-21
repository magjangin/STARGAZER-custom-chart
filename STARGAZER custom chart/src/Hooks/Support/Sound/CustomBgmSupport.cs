using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.Networking;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static void LogBgmDebugFileInfo()
        {
            foreach (CustomAlbum album in CustomAlbumRegistry.GetAlbums())
            {
                try
                {
                    if (album.MusicPath is null || !File.Exists(album.MusicPath))
                    {
                        MelonLogger.Warning($"[BgmDebug] 음원 없음: {album.Name}");
                        continue;
                    }

                    var file = new FileInfo(album.MusicPath);
                    MelonLogger.Msg($"[BgmDebug] 음원 확인({album.Name}): {file.Name} bytes={file.Length} modified={file.LastWriteTime:O}");
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[BgmDebug] 음원 확인 실패({album.Name}): {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private sealed class BgmCacheEntry
        {
            public BgmCacheEntry(AudioClip clip, DateTime lastWriteUtc, long lastAccessSeq)
            {
                Clip = clip;
                LastWriteUtc = lastWriteUtc;
                LastAccessSeq = lastAccessSeq;
            }

            public AudioClip Clip { get; }
            public DateTime LastWriteUtc { get; }
            public long LastAccessSeq { get; set; }
        }

        // 메인 스레드 전용: Unity 코루틴(MelonCoroutines)과 Harmony 훅 모두 메인 스레드에서 실행되므로 락 없이 접근한다.
        private static readonly Dictionary<string, BgmCacheEntry> CustomBgmClipCache =
            new Dictionary<string, BgmCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DownloadHandlerAudioClip> CustomBgmDownloadHandlerCache =
            new Dictionary<string, DownloadHandlerAudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> CustomBgmFailedCache =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> CustomBgmLoadsInProgress = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<object>> PendingCustomBgmCallbacks = new Dictionary<string, List<object>>(StringComparer.OrdinalIgnoreCase);
        // 커서 이동 캐시 적중 시 보간 문자열 키 할당을 피하기 위한 전용 1회 로그 집합(메인 스레드 전용).
        private static readonly HashSet<(string Path, bool IsPreview)> LoggedServedBgmKeys =
            new HashSet<(string Path, bool IsPreview)>();
        private static readonly HashSet<(string AlbumName, bool IsPreview, string Reason)> LoggedMissingBgmKeys =
            new HashSet<(string AlbumName, bool IsPreview, string Reason)>();
        private static readonly ConcurrentDictionary<MethodBase, bool> BgmTargetIsPreviewCache =
            new ConcurrentDictionary<MethodBase, bool>();
        private static string? _lastServedBgmPath;
        private static string? _lastServedPreviewPath;
        private static long _bgmAccessSeq;

        private static void EvictBgmCacheEntry(string fullPath)
        {
            if (CustomBgmClipCache.Remove(fullPath, out BgmCacheEntry? entry)
                && entry.Clip != null
                && entry.Clip.Pointer != IntPtr.Zero)
            {
                try
                {
                    UnityEngine.Object.Destroy(entry.Clip);
                }
                catch
                {
                }
            }

            if (CustomBgmDownloadHandlerCache.Remove(fullPath, out DownloadHandlerAudioClip? handler))
            {
                try
                {
                    handler.Dispose();
                }
                catch
                {
                }
            }
        }

        private static void EnforceBgmCacheLimit(string keepPath)
        {
            int maxEntries = CustomConfig.BgmCacheMaxEntries;
            if (maxEntries <= 0)
            {
                return;
            }

            var pinned = new List<string>(7) { keepPath };
            if (_lastServedBgmPath is not null)
            {
                pinned.Add(_lastServedBgmPath);
            }
            if (_lastServedPreviewPath is not null)
            {
                pinned.Add(_lastServedPreviewPath);
            }
            if (CurrentPlayAlbum?.MusicPath is { } m)
            {
                pinned.Add(ToServePath(m));
            }
            if (CurrentPlayAlbum?.PreviewPath is { } p)
            {
                pinned.Add(ToServePath(p));
            }
            if (LevelSelectorAlbum?.MusicPath is { } sm)
            {
                pinned.Add(ToServePath(sm));
            }
            if (LevelSelectorAlbum?.PreviewPath is { } sp)
            {
                pinned.Add(ToServePath(sp));
            }

            while (CustomBgmClipCache.Count >= maxEntries)
            {
                string? oldestKey = AssetCacheEvictionLogic.SelectOldestEvictableKey(
                    CustomBgmClipCache,
                    static entry => entry.LastAccessSeq,
                    pinned);

                if (oldestKey is null)
                {
                    break;
                }

                EvictBgmCacheEntry(oldestKey);
            }
        }

        private const int MaxConcurrentBgmPreloads = 2;

        // 곡 목록 커서 이동 시 프레임 드랍을 막기 위해 앨범의 프리뷰 경로(전용 프리뷰가 없으면 본 음원)를 미리 디코딩해 둔다.
        // BgmCacheMaxEntries 상한까지 최대 MaxConcurrentBgmPreloads개씩 순차 디코딩해 기동 직후 I/O 경합을 줄인다.
        private static void StartCustomBgmPreload()
        {
            int maxEntries = CustomConfig.BgmCacheMaxEntries;
            var preloadPaths = new List<string>();
            var queuedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CustomAlbum album in CustomAlbumRegistry.GetAlbums())
            {
                if (maxEntries > 0 && preloadPaths.Count >= maxEntries)
                {
                    break;
                }

                string? previewPath = album.PreviewPath ?? album.MusicPath;
                if (previewPath is not null)
                {
                    string servePath = ToServePath(previewPath);
                    if (queuedPaths.Add(servePath))
                    {
                        preloadPaths.Add(servePath);
                    }
                }
            }

            if (preloadPaths.Count == 0)
            {
                return;
            }

            try
            {
                MelonCoroutines.Start(PreloadBgmQueueCoroutine(preloadPaths));
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomBgm] 프리로드 큐 코루틴 시작 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static IEnumerator PreloadBgmQueueCoroutine(List<string> paths)
        {
            // MelonLoader 0.7.3의 SM_Component.ProcessCoroutineQueue가 Awake에서 큐를 순회하는 도중
            // 중첩 MelonCoroutines.Start가 호출되면 Collection was modified 예외로 프리로드 큐가 통째로 죽는다.
            // 한 프레임 양보한 뒤에 자식 디코딩 코루틴을 시작한다.
            yield return null;

            var activePaths = new List<string>(MaxConcurrentBgmPreloads);
            for (int i = 0; i < paths.Count; i++)
            {
                while (activePaths.Count >= MaxConcurrentBgmPreloads)
                {
                    for (int j = activePaths.Count - 1; j >= 0; j--)
                    {
                        if (!CustomBgmLoadsInProgress.Contains(activePaths[j]))
                        {
                            activePaths.RemoveAt(j);
                        }
                    }

                    if (activePaths.Count >= MaxConcurrentBgmPreloads)
                    {
                        yield return null;
                    }
                }

                string path = paths[i];
                if (StartCustomAudioClipLoad(path) == CustomAudioLoadState.Loading)
                {
                    activePaths.Add(path);
                }
            }

            MelonLogger.Msg($"[CustomBgm] 프리로드 큐 등록 완료: {paths.Count}개");
        }

        private static void ResetPlaySessionState()
        {
            IsCustomChartPlayActive = false;
            CurrentPlayAlbum = null;
            CustomChartPlayLevelKey = null;
            LastProbedPatternPtr = IntPtr.Zero;
            WrappedPatternLoaders.Clear();
            _activePatternLoaderWrapper = null;
            _lastServedBgmPath = null;
            ResetNoteMotionState();
        }

        private static readonly string[] PlayStateLevelNames = { "PlayLevel", "playLevel", "Level", "level" };
        private static readonly string[] PlayStateTrackNames = { "PlayTrack", "playTrack", "Track", "track" };
        private static readonly string[] TrackDisplayTitleNames = { "TrackDisplayName", "TrackDisplayNameEN", "DisplayName", "displayName" };

        private static void UpdateCustomChartPlayState(object? travelArgs)
        {
            ResetPlaySessionState();
            travelArgs = UnwrapAliveIl2Cpp(travelArgs);
            if (travelArgs is null)
            {
                MelonLogger.Msg("[BgmDebug] play state travelArgs=<null>");
                return;
            }

            // 플레이 화면 난이도 표시에 쓰려고 이 시점에 재생 난이도를 기억해 둔다.
            // 업데이트로 TravelArgs 프로퍼티 이름이 바뀌어도 ELevels/ITrackData 유일 멤버 폴백으로 살아남도록 한다.
            CustomChartPlayLevelKey = TryGetMemberByType(travelArgs, "ELevels", PlayStateLevelNames)?.ToString();

            object? track = UnwrapAliveIl2Cpp(TryGetMemberByType(travelArgs, "ITrackData", PlayStateTrackNames));
            if (track is null)
            {
                MelonLogger.Msg("[BgmDebug] play state track=<null>");
                return;
            }

            string title = TryGetMemberValue(track, TrackDisplayTitleNames)?.ToString()
                ?? string.Empty;
            // 표시명은 사용자가 바꿀 수 있고, TrackID는 복제 원본인 공식 트랙과 동일하다.
            // 우리가 주입한 객체인지(객체 동일성)로만 확실하게 판별할 수 있다.
            // 재생 중인 앨범은 BMS 차트 주입과 플레이 화면 난이도 표시가 쓴다.
            CurrentPlayAlbum = TryGetAlbumForTrack(track);
            IsCustomChartPlayActive = CurrentPlayAlbum is not null;
            MelonLogger.Msg($"[BgmDebug] play state custom={IsCustomChartPlayActive} album={CurrentPlayAlbum?.Name ?? "<none>"} title={title}");
        }

        private static string DescribeAudioClip(object? value)
        {
            if (value is not AudioClip clip)
            {
                return value is null ? "<null>" : $"<{value.GetType().FullName ?? value.GetType().Name}>";
            }

            if (clip == null || clip.Pointer == IntPtr.Zero)
            {
                return "<AudioClip destroyed>";
            }

            try
            {
                return $"name={clip.name},instanceId={clip.GetInstanceID()},pointer={DescribePointer(clip)},length={clip.length:0.###},samples={clip.samples},channels={clip.channels},frequency={clip.frequency},loadState={clip.loadState}";
            }
            catch (Exception ex)
            {
                return $"<AudioClip inspect failed: {ex.GetType().Name}>";
            }
        }

        private static string DescribePointer(object value)
        {
            IntPtr ptr = TryGetIl2CppPointer(value);
            return ptr != IntPtr.Zero ? $"0x{ptr.ToInt64():X}" : "<unknown>";
        }

        // 캐시 조회 전용(fullPath는 Path.GetFullPath로 정규화된 값). 파일 수정 시각이 바뀌었으면 캐시를 무효화해 핫리로드를 지원한다.
        private static bool TryGetCachedCustomBgm(string fullPath, out AudioClip? clip)
        {
            if (CustomBgmClipCache.TryGetValue(fullPath, out BgmCacheEntry? cached))
            {
                if (cached.Clip != null && cached.Clip.Pointer != IntPtr.Zero && GetLastWriteTimeUtcThrottled(fullPath) == cached.LastWriteUtc)
                {
                    cached.LastAccessSeq = ++_bgmAccessSeq;
                    clip = cached.Clip;
                    return true;
                }

                // Unity 쪽에서 파괴됐거나 디스크 파일이 수정된 경우. 기존 리소스를 즉시 해제한다.
                EvictBgmCacheEntry(fullPath);
            }

            clip = null;
            return false;
        }

        private static bool IsKnownFailedAudio(string fullPath)
        {
            if (!CustomBgmFailedCache.TryGetValue(fullPath, out DateTime failedWriteUtc))
            {
                return false;
            }

            if (GetLastWriteTimeUtcThrottled(fullPath) == failedWriteUtc)
            {
                return true;
            }

            CustomBgmFailedCache.Remove(fullPath);
            return false;
        }

        private static void RecordLastServedBgmPath(string fullPath, bool isPreview)
        {
            if (isPreview)
            {
                _lastServedPreviewPath = fullPath;
            }
            else
            {
                _lastServedBgmPath = fullPath;
            }
        }
    }
}
