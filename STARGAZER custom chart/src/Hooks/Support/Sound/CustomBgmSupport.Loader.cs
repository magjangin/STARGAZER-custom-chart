using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.Networking;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private enum CustomAudioLoadState
        {
            // 파일 없음·같은 파일로 이미 디코딩 실패·코루틴 시작 실패. 콜백을 걸어 두면 영원히 불리지 않는다.
            Unavailable,
            // 디코딩이 진행 중(방금 시작했거나 이미 돌고 있음). 끝나면 CompletePendingCustomBgmCallbacks가 콜백을 부른다.
            Loading,
            // 캐시에 최신 클립이 있다(readyClip).
            Ready,
        }

        private static CustomAudioLoadState StartCustomAudioClipLoad(string filePath) => StartCustomAudioClipLoad(filePath, out _);

        private static CustomAudioLoadState StartCustomAudioClipLoad(string filePath, out AudioClip? readyClip)
        {
            readyClip = null;
            string fullPath = ToServePath(filePath);
            DateTime lastWriteUtc = GetLastWriteTimeUtcFresh(fullPath);
            if (lastWriteUtc == MissingFileStamp)
            {
                EvictBgmCacheEntry(fullPath);
                CustomBgmFailedCache.Remove(fullPath);
                return CustomAudioLoadState.Unavailable;
            }

            CustomAudioLoadState? cachedState = CheckBgmCacheOrInProgress(fullPath, lastWriteUtc, out readyClip);
            if (cachedState is { } resolved)
            {
                return resolved;
            }

            // 새로 디코딩할 때만(캐시 적중 경로 제외) 파일 머리를 읽어 실제 형식을 본다(AudioFormatLogic 주석 참고).
            AudioType audioType = ResolveAudioTypeForFile(fullPath, out string? unsupportedReason);
            if (unsupportedReason is not null)
            {
                // 같은 파일(수정 시각)로는 다시 시도하지 않는다. 원본 로더로 되돌아가 공식 음원이 대신 나온다.
                CustomBgmFailedCache[fullPath] = lastWriteUtc;
                MelonLogger.Error($"[CustomBgm] 재생할 수 없는 음원 형식입니다: {fullPath} — {unsupportedReason}");
                return CustomAudioLoadState.Unavailable;
            }

            CustomBgmLoadsInProgress.Add(fullPath);
            try
            {
                MelonCoroutines.Start(LoadCustomAudioClipCoroutine(fullPath, lastWriteUtc, audioType));
                return CustomAudioLoadState.Loading;
            }
            catch (Exception ex)
            {
                // 진행 중 표시를 남겨 두면 이후 요청이 전부 "Loading"으로 보여 콜백이 영원히 대기한다.
                CustomBgmLoadsInProgress.Remove(fullPath);
                MelonLogger.Warning($"[CustomBgm] 디코딩 코루틴 시작 실패: {fullPath}: {FormatExceptionMessage(ex)}");
                return CustomAudioLoadState.Unavailable;
            }
        }

        private static CustomAudioLoadState? CheckBgmCacheOrInProgress(string fullPath, DateTime lastWriteUtc, out AudioClip? readyClip)
        {
            readyClip = null;
            if (CustomBgmFailedCache.TryGetValue(fullPath, out DateTime failedWriteUtc))
            {
                if (failedWriteUtc == lastWriteUtc)
                {
                    return CustomAudioLoadState.Unavailable;
                }

                CustomBgmFailedCache.Remove(fullPath);
            }

            if (CustomBgmClipCache.TryGetValue(fullPath, out BgmCacheEntry? cached))
            {
                if (cached.Clip != null && cached.Clip.Pointer != IntPtr.Zero && cached.LastWriteUtc == lastWriteUtc)
                {
                    cached.LastAccessSeq = ++_bgmAccessSeq;
                    readyClip = cached.Clip;
                    return CustomAudioLoadState.Ready;
                }

                EvictBgmCacheEntry(fullPath);
            }

            return CustomBgmLoadsInProgress.Contains(fullPath) ? CustomAudioLoadState.Loading : null;
        }

        private static AudioType ResolveAudioType(string path)
        {
            ReadOnlySpan<char> ext = Path.GetExtension(path.AsSpan());
            if (ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase)) return AudioType.OGGVORBIS;
            if (ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase)) return AudioType.MPEG;
            if (ext.Equals(".wav", StringComparison.OrdinalIgnoreCase)) return AudioType.WAV;
            if (ext.Equals(".aif", StringComparison.OrdinalIgnoreCase) || ext.Equals(".aiff", StringComparison.OrdinalIgnoreCase)) return AudioType.AIFF;
            return AudioType.UNKNOWN;
        }

        // 파일 머리로 형식을 판별해 AudioType을 정한다. 판별 불가·읽기 실패면 확장자(ResolveAudioType)로 폴백한다.
        // Unity가 못 여는 형식이면 unsupportedReason에 안내 문구를 넣는다.
        private static AudioType ResolveAudioTypeForFile(string fullPath, out string? unsupportedReason)
        {
            unsupportedReason = null;
            SniffedAudioFormat sniffed;
            try
            {
                sniffed = AudioFormatLogic.SniffFile(fullPath);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomBgm] 음원 형식 판별 실패(확장자로 진행): {fullPath}: {FormatExceptionMessage(ex)}");
                return ResolveAudioType(fullPath);
            }

            unsupportedReason = AudioFormatLogic.DescribeUnsupported(sniffed);
            if (unsupportedReason is not null)
            {
                return AudioType.UNKNOWN;
            }

            AudioType? byContent = MapSniffedAudioType(sniffed);

            if (byContent is null)
            {
                string? uncertain = AudioFormatLogic.DescribeUncertain(sniffed);
                if (uncertain is not null)
                {
                    MelonLogger.Warning($"[CustomBgm] {Path.GetFileName(fullPath)}: {uncertain}");
                }

                return ResolveAudioType(fullPath);
            }

            if (AudioFormatLogic.ContradictsExtension(sniffed, Path.GetExtension(fullPath)))
            {
                MelonLogger.Warning($"[CustomBgm] 확장자와 실제 형식이 다릅니다({Path.GetExtension(fullPath)} → {sniffed}). 실제 형식({byContent})으로 읽습니다: {fullPath}");
            }

            return byContent.Value;
        }

        private static AudioType? MapSniffedAudioType(SniffedAudioFormat sniffed) => sniffed switch
        {
            SniffedAudioFormat.OggVorbis => AudioType.OGGVORBIS,
            SniffedAudioFormat.Mpeg => AudioType.MPEG,
            SniffedAudioFormat.Wav => AudioType.WAV,
            SniffedAudioFormat.Aiff => AudioType.AIFF,
            _ => null,
        };

        private static IEnumerator LoadCustomAudioClipCoroutine(string filePath, DateTime lastWriteUtc, AudioType audioType)
        {
            var request = new BgmRequest();
            try
            {
                if (!TryPrepareBgmRequest(request, filePath, lastWriteUtc, audioType))
                {
                    yield break;
                }

                yield return request.Web!.SendWebRequest();

                StoreLoadedBgm(request, filePath, lastWriteUtc, audioType);
            }
            finally
            {
                CustomBgmLoadsInProgress.Remove(filePath);
                ReleaseBgmRequest(request);
                CompletePendingCustomBgmCallbacks(filePath, request.Clip);
            }
        }

        // 음원 하나를 읽는 동안의 상태. 캐시에 넘기지 못한 것은 ReleaseBgmRequest가 정리한다.
        private sealed class BgmRequest
        {
            public UnityWebRequest? Web;
            public DownloadHandlerAudioClip? Handler;
            public AudioClip? Clip;
            public bool HandlerCached;
            public bool ClipCached;
        }

        private static bool TryPrepareBgmRequest(BgmRequest request, string filePath, DateTime lastWriteUtc, AudioType audioType)
        {
            try
            {
                string uri = FileStampPathLogic.ToFileUri(filePath);
                if (CustomConfig.RuntimeProbeLogging)
                {
                    MelonLogger.Msg($"[CustomBgm] Starting load from uri: {uri} (audioType={audioType})");
                }

                request.Web = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
                request.Web.disposeDownloadHandlerOnDispose = false;
                request.Handler = request.Web.downloadHandler?.TryCast<DownloadHandlerAudioClip>();
                if (request.Handler != null)
                {
                    request.Handler.streamAudio = false;
                }

                return true;
            }
            catch (Exception ex)
            {
                MarkBgmFailedUnlessIo(filePath, lastWriteUtc, ex);
                MelonLogger.Error($"[CustomBgm] 커스텀 BGM 요청 준비 실패: {filePath}: {FormatExceptionMessage(ex)}");
                return false;
            }
        }

        private static void StoreLoadedBgm(BgmRequest request, string filePath, DateTime lastWriteUtc, AudioType audioType)
        {
            try
            {
                UnityWebRequest web = request.Web!;
                if (web.result != UnityWebRequest.Result.Success)
                {
                    CustomBgmFailedCache[filePath] = lastWriteUtc;
                    MelonLogger.Error($"[CustomBgm] 커스텀 BGM 로드에 실패했습니다: {filePath} (audioType={audioType}): {web.error}");
                    return;
                }

                AudioClip? clip = DownloadHandlerAudioClip.GetContent(web);
                if (clip == null || clip.Pointer == IntPtr.Zero)
                {
                    CustomBgmFailedCache[filePath] = lastWriteUtc;
                    MelonLogger.Error($"[CustomBgm] 로드된 클립이 null입니다: {filePath} (audioType={audioType})");
                    return;
                }

                CacheDecodedAudioClip(request, filePath, lastWriteUtc, clip);
            }
            catch (Exception ex)
            {
                MarkBgmFailedUnlessIo(filePath, lastWriteUtc, ex);
                MelonLogger.Error($"[CustomBgm] 커스텀 BGM 디코딩 처리 실패: {filePath}: {FormatExceptionMessage(ex)}");
            }
        }

        private static void CacheDecodedAudioClip(BgmRequest request, string filePath, DateTime lastWriteUtc, AudioClip clip)
        {
            request.Clip = clip;
            clip.name = "CustomBGM_" + Path.GetFileNameWithoutExtension(filePath);
            clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            EvictBgmCacheEntry(filePath);
            EnforceBgmCacheLimit(filePath);
            CustomBgmFailedCache.Remove(filePath);
            CustomBgmClipCache[filePath] = new BgmCacheEntry(clip, lastWriteUtc, ++_bgmAccessSeq);
            request.ClipCached = true;
            if (request.Handler != null)
            {
                CustomBgmDownloadHandlerCache[filePath] = request.Handler;
                request.HandlerCached = true;
            }

            if (CustomConfig.RuntimeProbeLogging)
            {
                MelonLogger.Msg($"[CustomBgm] Cached custom BGM: {filePath} clip={DescribeAudioClip(clip)}");
            }
        }

        // 잠긴 파일처럼 다시 시도하면 풀릴 수 있는 입출력 오류는 실패로 기억하지 않는다.
        private static void MarkBgmFailedUnlessIo(string filePath, DateTime lastWriteUtc, Exception ex)
        {
            if (ex is not IOException && ex is not UnauthorizedAccessException)
            {
                CustomBgmFailedCache[filePath] = lastWriteUtc;
            }
        }

        private static void ReleaseBgmRequest(BgmRequest request)
        {
            if (!request.ClipCached && request.Clip is not null)
            {
                SafeDestroyUnityObject(request.Clip);
                request.Clip = null;
            }

            if (!request.HandlerCached)
            {
                // 형식이 예상과 달라 Handler로 잡지 못한 경우에도 네이티브 버퍼는 직접 놓아야 한다(disposeDownloadHandlerOnDispose=false).
                DisposeQuietly(() => (request.Handler ?? request.Web?.downloadHandler)?.Dispose());
            }

            DisposeQuietly(() => request.Web?.Dispose());
        }

        private static void DisposeQuietly(Action dispose)
        {
            try
            {
                dispose();
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure("[CustomBgm] 음원 요청 정리 실패", ex);
            }
        }

        // 디코딩을 시작(또는 진행 중인 디코딩에 합류)하고 콜백을 대기열에 건다. 반환값:
        //  - Loading: 콜백을 걸었다(원본 로더는 건너뛴다).
        //  - Ready: 그 사이 캐시가 준비됐다(readyClip으로 바로 서빙).
        //  - Unavailable: 콜백을 걸지 않았다(원본 로더로 되돌린다).
        // 예전엔 콜백을 먼저 걸고 로드를 시작했는데, 스로틀된 존재 확인(최대 2초 묵은 값)과 달리 실제로는 파일이
        // 지워졌거나 같은 파일로 이미 실패한 상태면 로드가 시작되지 않아 콜백이 영원히 불리지 않았다(곡 로딩 무한 대기).
        private static CustomAudioLoadState TryQueueCustomBgmCallback(string fullPath, object callback, out AudioClip? readyClip)
        {
            CustomAudioLoadState state = StartCustomAudioClipLoad(fullPath, out readyClip);
            if (state != CustomAudioLoadState.Loading)
            {
                return state;
            }

            if (!PendingCustomBgmCallbacks.TryGetValue(fullPath, out List<object>? callbacks))
            {
                callbacks = new List<object>();
                PendingCustomBgmCallbacks[fullPath] = callbacks;
            }

            callbacks.Add(callback);
            MelonLogger.Msg($"[CustomBgm] Queued callback while cache loads: {fullPath} pending={callbacks.Count}");
            return CustomAudioLoadState.Loading;
        }

        private static void CompletePendingCustomBgmCallbacks(string path, AudioClip? clip)
        {
            if (!PendingCustomBgmCallbacks.Remove(path, out List<object>? callbacks))
            {
                return;
            }

            AudioClip? aliveClip = clip != null && clip.Pointer != IntPtr.Zero ? clip : null;
            foreach (object callback in callbacks)
            {
                TryInvokeSingleArgCallback(callback, aliveClip, "CustomBgm");
            }

            MelonLogger.Msg($"[CustomBgm] Completed pending callbacks: {path} count={callbacks.Count} clipReady={aliveClip != null}");
        }

        [HarmonyPatch]
        private static class CustomBgmLoaderPatch
        {
            private static readonly List<MethodBase> Targets = new List<MethodBase>();

            private static bool Prepare() => PrepareTargets(Targets, new[]
            {
                new PatchSpec("Il2CppStargazer.TrackLoader+INNER_TrackData", "LoadBGMClip", 1, "Action")
                    .WithAlternates("LoadBgmClip", "LoadBGM", "LoadAudioClip"),
                new PatchSpec("Il2CppStargazer.TrackLoader+INNER_TrackData", "LoadPreviewClip", 1, "Action")
                    .WithAlternates("LoadPreviewBGM", "LoadPreviewBgm", "LoadPreviewAudioClip"),
            }, "커스텀 BGM/프리뷰");

            private static IEnumerable<MethodBase> TargetMethods() => Targets;

            private static bool Prefix(MethodBase __originalMethod, object? __instance, object[]? __args)
            {
                try
                {
                    if (__args is null || __args.Length == 0 || __args[0] is null) return true;

                    object? aliveInstance = UnwrapAliveIl2Cpp(__instance);
                    if (aliveInstance is null)
                    {
                        return true;
                    }

                    // 공식 트랙을 건드리지 않도록 우리가 주입한 객체인지로 판별한다(TrackID는 원본과 동일해 못 씀).
                    // 어느 앨범 폴더의 음원을 쓸지도 이 조회 결과로 정해진다.
                    CustomAlbum? album = TryGetAlbumForTrack(aliveInstance);
                    return album is null || !TryServeAlbumAudio(album, __originalMethod, __args[0]);
                }
                catch (Exception ex)
                {
                    LogRepeatedHookFailure("[CustomBgm] CustomBgmLoaderPatch.Prefix 오류", ex, asError: true);
                }
                return true;
            }

            // 대체 이름(예: LoadPreviewBGM)으로 연결된 경우에도 프리뷰 역할을 그대로 유지하도록 논리 이름을 먼저 본다.
            private static bool IsPreviewTarget(MethodBase originalMethod) =>
                BgmTargetIsPreviewCache.GetOrAdd(originalMethod, static method =>
                {
                    string? logicalName = TryGetResolvedTargetLogicalName(method);
                    return logicalName is not null
                        ? logicalName.EndsWith(".LoadPreviewClip", StringComparison.Ordinal)
                        : method.Name.IndexOf("Preview", StringComparison.OrdinalIgnoreCase) >= 0;
                });

            // true면 우리가 콜백을 맡았으니 원본 로더를 건너뛴다.
            private static bool TryServeAlbumAudio(CustomAlbum album, MethodBase originalMethod, object callback)
            {
                bool isPreview = IsPreviewTarget(originalMethod);
                string? path = isPreview ? album.PreviewPath : album.MusicPath;
                if (path is null)
                {
                    WarnFallbackToOriginalAudio(album, isPreview, path, "음원 경로 없음");
                    return false;
                }

                // 앨범 경로는 로드 시 이미 정규화돼 있다(CustomAlbum.TryLoad) — 커서 이동마다 GetFullPath 생략.
                string fullPath = ToServePath(path);

                // 캐시 적중 시에는 수정 시각(핫리로드)만 확인하고 즉시 서빙한다.
                if (TryGetCachedCustomBgm(fullPath, out AudioClip? clip) && clip is not null)
                {
                    RecordLastServedBgmPath(fullPath, isPreview);
                    if (LoggedServedBgmKeys.Add((fullPath, isPreview)))
                    {
                        MelonLogger.Msg($"[CustomBgm] Serving cached {originalMethod.Name} for '{album.DisplayName}': {fullPath} (이후 같은 요청은 로그 생략)");
                    }

                    return TryInvokeSingleArgCallback(callback, clip, "CustomBgm");
                }

                if (!FileExistsThrottled(fullPath))
                {
                    WarnFallbackToOriginalAudio(album, isPreview, path, "파일 없음");
                    return false;
                }

                if (IsKnownFailedAudio(fullPath))
                {
                    WarnFallbackToOriginalAudio(album, isPreview, path, "이전 디코딩 실패");
                    return false;
                }

                switch (TryQueueCustomBgmCallback(fullPath, callback, out AudioClip? readyClip))
                {
                    case CustomAudioLoadState.Loading:
                        RecordLastServedBgmPath(fullPath, isPreview);
                        return true;
                    case CustomAudioLoadState.Ready when readyClip is not null:
                        RecordLastServedBgmPath(fullPath, isPreview);
                        return TryInvokeSingleArgCallback(callback, readyClip, "CustomBgm");
                    default:
                        // 스로틀된 존재 확인과 달리 지금 보니 파일이 없거나 이미 실패한 파일이다 → 원본으로.
                        WarnFallbackToOriginalAudio(album, isPreview, path, "로드 시작 불가(파일 없음/이전 디코딩 실패)");
                        return false;
                }
            }

            // 곡 선택 커서가 움직일 때마다(프리뷰) 불리는 경로라 같은 원인은 1회만 남긴다(로그 파일 쓰기 폭주 방지).
            // 파일을 고치면 IsKnownFailedAudio가 수정 시각으로 실패 캐시를 풀어 다시 시도한다.
            private static void WarnFallbackToOriginalAudio(CustomAlbum album, bool isPreview, string? path, string reason)
            {
                if (LoggedMissingBgmKeys.Add((album.Name, isPreview, reason)))
                {
                    MelonLogger.Warning($"[CustomBgm] 커스텀 음원을 쓸 수 없어 원본으로 되돌립니다({album.Name}, {reason}): {path ?? "<none>"}");
                }
            }
        }
    }
}
