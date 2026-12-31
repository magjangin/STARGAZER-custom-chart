using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // INNER_TrackData.LoadJacketSprite(Action<Sprite>)는 LoadBGMClip/LoadPreviewClip과
        // 시그니처가 동일한 트랙별 콜백 로더다(decompiled/Assembly-CSharp/Il2CppStargazer/TrackLoader.cs).
        private sealed class JacketCacheEntry
        {
            public JacketCacheEntry(Sprite sprite, Texture2D texture, DateTime lastWriteUtc, long lastAccessSeq)
            {
                Sprite = sprite;
                Texture = texture;
                LastWriteUtc = lastWriteUtc;
                LastAccessSeq = lastAccessSeq;
            }

            public Sprite Sprite { get; }
            public Texture2D Texture { get; }
            public DateTime LastWriteUtc { get; }
            public long LastAccessSeq { get; set; }
        }

        // TryGetAlbumForTrack(객체 동일성 기준)으로 그 트랙이 어느 앨범(hwa 하위 폴더)인지 찾아
        // 그 앨범의 자켓 이미지를 서빙한다 — BGM 서빙과 같은 방식.
        // 메인 스레드 전용
        private const long MaxJacketFileBytes = 32L * 1024 * 1024;
        private const int RecentServedJacketKeepCount = 12;
        private static readonly Dictionary<string, JacketCacheEntry> CustomJacketCache =
            new Dictionary<string, JacketCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> CustomJacketFailedCache =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        // 커서 이동 캐시 적중 시 보간 문자열 키 할당을 피하기 위한 전용 1회 로그 집합(메인 스레드 전용).
        private static readonly HashSet<string> LoggedServedJacketPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> RecentServedJacketPaths = new List<string>(RecentServedJacketKeepCount);
        private static long _jacketAccessSeq;

        private static void StartCustomJacketPreload()
        {
            int maxEntries = CustomConfig.JacketCacheMaxEntries;
            var preloadPaths = new List<string>();
            var queuedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CustomAlbum album in CustomAlbumRegistry.GetAlbums())
            {
                if (maxEntries > 0 && preloadPaths.Count >= maxEntries)
                {
                    break;
                }

                if (album.JacketPath is not null)
                {
                    string servePath = ToServePath(album.JacketPath);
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
                MelonCoroutines.Start(PreloadJacketsCoroutine(preloadPaths));
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomJacket] 프리로드 큐 코루틴 시작 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static IEnumerator PreloadJacketsCoroutine(List<string> paths)
        {
            // 타이틀 등 대기 프레임에 1장씩 분산 디코딩해 곡 목록 커서 이동 시 동기 PNG 디코딩 스파이크를 없앤다.
            int loaded = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                yield return null;
                try
                {
                    if (LoadCustomJacketSprite(paths[i], isNormalizedPath: true) is not null)
                    {
                        loaded++;
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[CustomJacket] 프리로드 실패: {paths[i]}: {ex.GetType().Name}: {ex.Message}");
                }
            }

            MelonLogger.Msg($"[CustomJacket] 프리로드 완료: {loaded}/{paths.Count}개");
        }

        private static void RecordRecentServedJacket(string fullPath)
        {
            for (int i = RecentServedJacketPaths.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentServedJacketPaths[i], fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    RecentServedJacketPaths.RemoveAt(i);
                }
            }

            RecentServedJacketPaths.Add(fullPath);
            if (RecentServedJacketPaths.Count > RecentServedJacketKeepCount)
            {
                RecentServedJacketPaths.RemoveAt(0);
            }
        }

        private static void RemoveRecentServedJacket(string fullPath)
        {
            for (int i = RecentServedJacketPaths.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentServedJacketPaths[i], fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    RecentServedJacketPaths.RemoveAt(i);
                }
            }
        }

        private static void EvictJacketCacheEntry(string fullPath)
        {
            if (!CustomJacketCache.Remove(fullPath, out JacketCacheEntry? cached))
            {
                return;
            }

            Texture2D? texFromSprite = null;
            if (cached.Sprite != null && cached.Sprite.Pointer != IntPtr.Zero)
            {
                try
                {
                    texFromSprite = cached.Sprite.texture;
                    UnityEngine.Object.Destroy(cached.Sprite);
                }
                catch
                {
                }
            }

            Texture2D? tex = (cached.Texture != null && cached.Texture.Pointer != IntPtr.Zero) ? cached.Texture : texFromSprite;
            if (tex != null && tex.Pointer != IntPtr.Zero)
            {
                try
                {
                    UnityEngine.Object.Destroy(tex);
                }
                catch
                {
                }
            }
        }

        private static void EnforceJacketCacheLimit(string keepPath)
        {
            int maxEntries = CustomConfig.JacketCacheMaxEntries;
            if (maxEntries <= 0)
            {
                return;
            }

            int effectiveRecentKeep = AssetCacheEvictionLogic.ComputeEffectiveRecentKeepCount(RecentServedJacketKeepCount, maxEntries);
            var pinned = new List<string>(effectiveRecentKeep + 3) { keepPath };
            int recentStart = Math.Max(0, RecentServedJacketPaths.Count - effectiveRecentKeep);
            for (int i = recentStart; i < RecentServedJacketPaths.Count; i++)
            {
                pinned.Add(RecentServedJacketPaths[i]);
            }

            if (LevelSelectorAlbum?.JacketPath is { } l)
            {
                pinned.Add(ToServePath(l));
            }
            if (CurrentPlayAlbum?.JacketPath is { } p)
            {
                pinned.Add(ToServePath(p));
            }

            while (CustomJacketCache.Count >= maxEntries)
            {
                string? oldestKey = AssetCacheEvictionLogic.SelectOldestEvictableKey(
                    CustomJacketCache,
                    static entry => entry.LastAccessSeq,
                    pinned);

                if (oldestKey is null)
                {
                    break;
                }

                EvictJacketCacheEntry(oldestKey);
            }
        }

        private static Sprite? LoadCustomJacketSprite(string filePath, bool isNormalizedPath = false)
        {
            // CustomAlbum.TryLoad가 경로를 이미 절대 경로로 정규화해 둔다(호출마다 GetFullPath 생략).
            string fullPath = isNormalizedPath ? filePath : ToServePath(filePath);

            // 곡 선택 커서 이동마다 불리는 경로라 수정 시각은 경로별로 잠깐 캐시한 값을 쓴다(FileStampSupport).
            DateTime lastWriteUtc = GetLastWriteTimeUtcThrottled(fullPath);
            if (lastWriteUtc == MissingFileStamp)
            {
                EvictJacketCacheEntry(fullPath);
                RemoveRecentServedJacket(fullPath);
                CustomJacketFailedCache.Remove(fullPath);
                return null;
            }
            if (CustomJacketFailedCache.TryGetValue(fullPath, out DateTime failedWriteUtc))
            {
                if (failedWriteUtc == lastWriteUtc)
                {
                    return null;
                }

                CustomJacketFailedCache.Remove(fullPath);
            }

            if (CustomJacketCache.TryGetValue(fullPath, out JacketCacheEntry? cached))
            {
                if (cached.Sprite != null
                    && cached.Sprite.Pointer != IntPtr.Zero
                    && cached.Texture != null
                    && cached.Texture.Pointer != IntPtr.Zero
                    && cached.LastWriteUtc == lastWriteUtc)
                {
                    cached.LastAccessSeq = ++_jacketAccessSeq;
                    return cached.Sprite;
                }

                EvictJacketCacheEntry(fullPath);
            }

            Texture2D? texture = null;
            Sprite? sprite = null;
            try
            {
                // 실제로 읽을 때는 지금 값을 다시 본다(캐시에 저장되는 수정 시각과 읽은 내용이 어긋나지 않게).
                lastWriteUtc = GetLastWriteTimeUtcFresh(fullPath, out long fileLength);
                if (lastWriteUtc == MissingFileStamp)
                {
                    EvictJacketCacheEntry(fullPath);
                    RemoveRecentServedJacket(fullPath);
                    CustomJacketFailedCache.Remove(fullPath);
                    return null;
                }

                byte[]? bytes = TryReadJacketBytes(fullPath, lastWriteUtc, fileLength);
                if (bytes is null)
                {
                    return null;
                }

                (texture, sprite) = CreateJacketSpriteFromBytes(fullPath, lastWriteUtc, bytes);
                if (texture is null || sprite is null)
                {
                    return null;
                }

                EvictJacketCacheEntry(fullPath);
                EnforceJacketCacheLimit(fullPath);
                CustomJacketFailedCache.Remove(fullPath);
                CustomJacketCache[fullPath] = new JacketCacheEntry(sprite, texture, lastWriteUtc, ++_jacketAccessSeq);
                if (CustomConfig.RuntimeProbeLogging)
                {
                    MelonLogger.Msg($"[CustomJacket] Cached custom jacket: {fullPath} ({texture.width}x{texture.height})");
                }
                return sprite;
            }
            catch (Exception ex)
            {
                SafeDestroyUnityObject(sprite);
                SafeDestroyUnityObject(texture);
                // 파일 잠금 등 일시적인 I/O 오류는 실패 캐시에 영구 고착시키지 않는다.
                if (ex is not IOException && ex is not UnauthorizedAccessException)
                {
                    CustomJacketFailedCache[fullPath] = lastWriteUtc;
                }
                MelonLogger.Warning($"[CustomJacket] 로드 실패: {fullPath}: {ex.Message}");
                return null;
            }
        }

        private static byte[]? TryReadJacketBytes(string fullPath, DateTime lastWriteUtc, long fileLength)
        {
            if (fileLength <= 0)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                return null;
            }

            if (fileLength > MaxJacketFileBytes)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                MelonLogger.Warning($"[CustomJacket] 자켓 이미지가 너무 큽니다({fileLength} bytes > {MaxJacketFileBytes}): {fullPath}");
                return null;
            }

            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= 0)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                return null;
            }

            if (stream.Length > MaxJacketFileBytes)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                MelonLogger.Warning($"[CustomJacket] 자켓 이미지가 너무 큽니다({stream.Length} bytes > {MaxJacketFileBytes}): {fullPath}");
                return null;
            }

            int length = (int)stream.Length;
            var bytes = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(bytes, offset, length - offset);
                if (read <= 0)
                {
                    break;
                }
                offset += read;
            }

            if (offset != length)
            {
                Array.Resize(ref bytes, offset);
            }

            if (bytes.Length == 0)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                return null;
            }

            return bytes;
        }

        private static (Texture2D? Texture, Sprite? Sprite) CreateJacketSpriteFromBytes(string fullPath, DateTime lastWriteUtc, byte[] bytes)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
            if (!ImageConversion.LoadImage(texture, bytes, markNonReadable: true))
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                MelonLogger.Warning($"[CustomJacket] 이미지 디코딩 실패: {fullPath}");
                SafeDestroyUnityObject(texture);
                return (null, null);
            }
            texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;

            Sprite? sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            if (sprite == null || sprite.Pointer == IntPtr.Zero)
            {
                CustomJacketFailedCache[fullPath] = lastWriteUtc;
                MelonLogger.Warning($"[CustomJacket] Sprite 생성 실패: {fullPath}");
                SafeDestroyUnityObject(texture);
                return (null, null);
            }

            sprite.name = "CustomJacket_" + Path.GetFileNameWithoutExtension(fullPath);
            sprite.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return (texture, sprite);
        }

        private static void SafeDestroyUnityObject(UnityEngine.Object? obj)
        {
            if (obj == null || obj.Pointer == IntPtr.Zero)
            {
                return;
            }

            try
            {
                UnityEngine.Object.Destroy(obj);
            }
            catch
            {
            }
        }

        [HarmonyPatch]
        private static class CustomJacketLoaderPatch
        {
            private static readonly List<MethodBase> Targets = new List<MethodBase>();

            private static bool Prepare() => PrepareTargets(Targets, new[]
            {
                new PatchSpec("Il2CppStargazer.TrackLoader+INNER_TrackData", "LoadJacketSprite", 1, "Action")
                    .WithAlternates("LoadJacketImage", "LoadJacket", "LoadCoverSprite"),
            }, "커스텀 자켓");

            private static IEnumerable<MethodBase> TargetMethods() => Targets;

            private static bool Prefix(object? __instance, object[]? __args)
            {
                try
                {
                    if (__args is null || __args.Length == 0 || __args[0] is null)
                    {
                        return true;
                    }

                    object? aliveInstance = UnwrapAliveIl2Cpp(__instance);
                    if (aliveInstance is null)
                    {
                        return true;
                    }

                    // 공식 트랙에 커스텀 커버가 들어가지 않도록, 우리가 주입한 객체인지로만 판별한다.
                    // (TrackID는 복제 원본인 공식 "Starting Point"와 동일해서 구분 기준이 될 수 없다.)
                    // 어느 앨범 폴더의 이미지를 쓸지도 이 조회 결과로 정해진다.
                    CustomAlbum? album = TryGetAlbumForTrack(aliveInstance);
                    if (album?.JacketPath is null)
                    {
                        return true;
                    }

                    string path = album.JacketPath;
                    string fullPath = ToServePath(path);
                    Sprite? sprite = LoadCustomJacketSprite(fullPath, isNormalizedPath: true);
                    if (sprite is null)
                    {
                        return true;
                    }

                    RecordRecentServedJacket(fullPath);
                    if (LoggedServedJacketPaths.Add(fullPath))
                    {
                        MelonLogger.Msg($"[CustomJacket] Serving custom jacket for '{album.DisplayName}': {fullPath} (이후 같은 요청은 로그 생략)");
                    }

                    // 콜백 호출이 실패한 경우 원본 로더를 막으면 UI가 콜백을 기다리며 멈출 수 있으므로 성공 시에만 원본 차단.
                    if (TryInvokeSingleArgCallback(__args[0], sprite, "CustomJacket"))
                    {
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    LogRepeatedHookFailure("[CustomJacket] CustomJacketLoaderPatch.Prefix 오류", ex, asError: true);
                }

                return true;
            }
        }
    }
}
