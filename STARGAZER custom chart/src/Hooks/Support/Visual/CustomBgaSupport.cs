using System;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // Mikazuki.Player.BGAPlayer는 에디터용 죽은 잔재라 게임 플레이 씬에 연결되어 있지 않고,
        // BackgroundExtension.Extend도 빈 ret 0이다(2026-12-20 il2cpp_asm 실측).
        // 대신 PlayerBase.jacket 직후(darkFilter/gear 아래)에 RectMask2D 컨테이너를 두고
        // RawImage + VideoPlayer(RenderTexture 1장 공유)를 얹어 커스텀 곡의 BGA 영상을 재생한다.
        private const string CustomBgaObjectName = "HwaCustomBgaOverlay";
        private static readonly string[] PlayerBaseJacketNames = { "jacket", "_jacket", "Jacket" };
        private static readonly string[] PlayerBaseDarkFilterNames = { "darkFilter", "_darkFilter", "DarkFilter" };

        private static bool _customBgaActive;
        private static bool _customBgaPrepared;
        private static bool _customBgaStarted;
        private static bool _customBgaPausedByTimeScale;
        private static bool _customBgaPrepareTimeoutWarned;
        private static bool _customBgaSourceTimeoutWarned;
        private static float _customBgaPrepareStartedAtUnscaled;
        private static float _customBgaPreparedAtUnscaled;
        private static float _customBgaNextSourceSearchTime;
        private static float _customBgaNextDriftCheckTime;
        private static float _customBgaNextResyncTime;
        private static AudioSource? _customBgaMusicSource;
        private static GameObject? _customBgaObject;
        private static RawImage? _customBgaBgImage;
        private static RawImage? _customBgaFgImage;
        private static AspectRatioFitter? _customBgaBgFitter;
        private static AspectRatioFitter? _customBgaFgFitter;
        private static VideoPlayer? _customBgaVideoPlayer;
        private static RenderTexture? _customBgaRenderTexture;

        private static void TryStartCustomBgaForPlayScene(object? playerBase)
        {
            CleanupCustomBga();

            if (!CustomConfig.BgaEnabled || !IsCustomChartPlayActive)
            {
                return;
            }

            string? bgaPath = CurrentPlayAlbum?.BgaPath;
            if (string.IsNullOrWhiteSpace(bgaPath) || !File.Exists(bgaPath))
            {
                return;
            }

            object? alivePlayer = UnwrapAliveIl2Cpp(playerBase);
            if (alivePlayer is null)
            {
                return;
            }

            try
            {
                if (!TryFindBgaAnchor(alivePlayer, out Image? jacketImage, out RectTransform? jacketRect, out Transform? parent))
                {
                    return;
                }

                string fullPath = Path.GetFullPath(bgaPath);
                RenderTexture? renderTexture = CreateBgaRenderTexture();
                if (renderTexture is null)
                {
                    return;
                }

                BuildBgaLayers(alivePlayer, jacketImage!, jacketRect!, parent!, renderTexture, fullPath);
                MelonLogger.Msg($"[CustomBga] BGA 준비 시작: {fullPath} ({renderTexture.width}x{renderTexture.height})");
            }
            catch (Exception ex)
            {
                CleanupCustomBga();
                LogRepeatedHookFailure("[CustomBga] 초기화 실패", ex);
            }
        }

        // 영상을 깔 자리(플레이 화면의 자켓과 그 부모)를 찾고, 남아 있던 이전 BGA 오브젝트를 치운다.
        private static bool TryFindBgaAnchor(
            object alivePlayer,
            out Image? jacketImage,
            out RectTransform? jacketRect,
            out Transform? parent)
        {
            jacketRect = null;
            parent = null;
            jacketImage = TryGetPlayerBaseImage(alivePlayer, PlayerBaseJacketNames);
            if (jacketImage == null || jacketImage.Pointer == IntPtr.Zero)
            {
                MelonLogger.Warning("[CustomBga] PlayerBase.jacket 이미지를 찾지 못해 BGA를 건너뜁니다.");
                return false;
            }

            jacketRect = jacketImage.rectTransform;
            parent = jacketImage.transform.parent;
            if (jacketRect == null || jacketRect.Pointer == IntPtr.Zero || parent == null || parent.Pointer == IntPtr.Zero)
            {
                MelonLogger.Warning("[CustomBga] jacket 부모 Transform을 찾지 못해 BGA를 건너뜁니다.");
                return false;
            }

            Transform? existing = parent.Find(CustomBgaObjectName);
            if (existing != null && existing.Pointer != IntPtr.Zero)
            {
                SafeDestroyUnityObject(existing.gameObject);
            }

            return true;
        }

        private static RenderTexture? CreateBgaRenderTexture()
        {
            bool fullHd = Screen.width >= 1920;
            var renderTexture = new RenderTexture(fullHd ? 1920 : 1280, fullHd ? 1080 : 720, 0, RenderTextureFormat.ARGB32);
            // 부분 초기화 중 예외가 나도 CleanupCustomBga가 GPU/씬 리소스를 회수할 수 있게 생성 직후 정적 필드에 연결한다.
            _customBgaRenderTexture = renderTexture;
            renderTexture.name = "HwaCustomBgaRT";
            if (!renderTexture.IsCreated() && !renderTexture.Create())
            {
                CleanupCustomBga();
                MelonLogger.Warning("[CustomBga] RenderTexture 생성에 실패해 BGA를 건너뜁니다.");
                return null;
            }

            return renderTexture;
        }

        private static void BuildBgaLayers(
            object alivePlayer,
            Image jacketImage,
            RectTransform jacketRect,
            Transform parent,
            RenderTexture renderTexture,
            string fullPath)
        {
            (GameObject overlayGo, RectTransform containerRect) = CreateBgaOverlayContainer(alivePlayer, jacketImage, jacketRect, parent);
            const float InitialAspect = 16f / 9f;

            // 같은 RenderTexture를 2장이 공유해 디코딩 1회로 어두운 꽉 찬 배경 + 중앙 16:9 원본을 만든다.
            (RawImage bgImage, AspectRatioFitter bgFitter) = CreateBgaLayer(
                "BgaBgFill",
                containerRect,
                overlayGo.layer,
                renderTexture,
                new Color(0.28f, 0.28f, 0.28f, 1f),
                AspectRatioFitter.AspectMode.EnvelopeParent,
                InitialAspect);

            (RawImage fgImage, AspectRatioFitter fgFitter) = CreateBgaLayer(
                "BgaFgFit",
                containerRect,
                overlayGo.layer,
                renderTexture,
                Color.white,
                AspectRatioFitter.AspectMode.FitInParent,
                InitialAspect);

            VideoPlayer videoPlayer = CreateAndPrepareBgaVideoPlayer(overlayGo, fullPath, renderTexture);

            _customBgaObject = overlayGo;
            _customBgaBgImage = bgImage;
            _customBgaFgImage = fgImage;
            _customBgaBgFitter = bgFitter;
            _customBgaFgFitter = fgFitter;
            _customBgaVideoPlayer = videoPlayer;
            _customBgaRenderTexture = renderTexture;
            _customBgaPrepared = false;
            _customBgaStarted = false;
            _customBgaPausedByTimeScale = false;
            _customBgaPrepareTimeoutWarned = false;
            _customBgaSourceTimeoutWarned = false;
            _customBgaPrepareStartedAtUnscaled = Time.unscaledTime;
            _customBgaPreparedAtUnscaled = 0f;
            _customBgaNextSourceSearchTime = 0f;
            _customBgaNextDriftCheckTime = 0f;
            _customBgaNextResyncTime = 0f;
            _customBgaMusicSource = null;
            _customBgaActive = true;
        }

        private static (GameObject OverlayGo, RectTransform ContainerRect) CreateBgaOverlayContainer(
            object alivePlayer,
            Image jacketImage,
            RectTransform jacketRect,
            Transform parent)
        {
            var overlayGo = new GameObject(CustomBgaObjectName);
            _customBgaObject = overlayGo;
            overlayGo.layer = jacketImage.gameObject.layer;

            RectTransform containerRect = overlayGo.AddComponent<RectTransform>();
            containerRect.SetParent(parent, false);
            containerRect.anchorMin = jacketRect.anchorMin;
            containerRect.anchorMax = jacketRect.anchorMax;
            containerRect.pivot = jacketRect.pivot;
            containerRect.anchoredPosition = jacketRect.anchoredPosition;
            containerRect.sizeDelta = jacketRect.sizeDelta;
            containerRect.localScale = Vector3.one;
            containerRect.localRotation = jacketRect.localRotation;

            // 좌우 만화책 패널 쪽으로 영상이 삐져나오지 않도록 jacket 영역 안에서 잘라낸다.
            overlayGo.AddComponent<RectMask2D>();

            // darkFilter 바로 뒤(위 레이어)에 배치해 게임 기본 어두움 필터의 영향을 받지 않고 원본 100% 밝기로 보이게 한다.
            // (기어/노트/판정은 이보다 뒤쪽 레이어라 위에 그대로 그려진다.)
            Image? darkFilterImage = TryGetPlayerBaseImage(alivePlayer, PlayerBaseDarkFilterNames);
            int targetIndex = jacketImage.transform.GetSiblingIndex() + 1;
            if (darkFilterImage != null && darkFilterImage.Pointer != IntPtr.Zero && darkFilterImage.transform.parent == parent)
            {
                int darkIndex = darkFilterImage.transform.GetSiblingIndex();
                if (darkIndex >= jacketImage.transform.GetSiblingIndex())
                {
                    targetIndex = darkIndex + 1;
                }
            }
            containerRect.SetSiblingIndex(targetIndex);
            return (overlayGo, containerRect);
        }

        private static VideoPlayer CreateAndPrepareBgaVideoPlayer(GameObject overlayGo, string fullPath, RenderTexture renderTexture)
        {
            VideoPlayer videoPlayer = overlayGo.AddComponent<VideoPlayer>();
            _customBgaVideoPlayer = videoPlayer;
            videoPlayer.playOnAwake = false;
            videoPlayer.waitForFirstFrame = true;
            videoPlayer.isLooping = false;
            videoPlayer.skipOnDrop = true;
            videoPlayer.source = VideoSource.Url;
            // Unity 버전별 WMF 퍼센트 인코딩 디코딩 차이를 피하기 위해 원본 절대 경로를 그대로 사용한다.
            videoPlayer.url = fullPath;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.targetTexture = renderTexture;
            videoPlayer.aspectRatio = VideoAspectRatio.NoScaling;
            videoPlayer.Prepare();
            return videoPlayer;
        }

        private static (RawImage Image, AspectRatioFitter Fitter) CreateBgaLayer(
            string name,
            RectTransform parent,
            int layer,
            RenderTexture texture,
            Color color,
            AspectRatioFitter.AspectMode aspectMode,
            float aspectRatio)
        {
            var go = new GameObject(name);
            go.layer = layer;

            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;

            RawImage rawImage = go.AddComponent<RawImage>();
            rawImage.texture = texture;
            rawImage.raycastTarget = false;
            rawImage.color = color;
            rawImage.enabled = false;

            AspectRatioFitter fitter = go.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = aspectMode;
            fitter.aspectRatio = aspectRatio;

            return (rawImage, fitter);
        }

        private static void UpdateCustomBga()
        {
            if (!_customBgaActive)
            {
                return;
            }

            try
            {
                VideoPlayer? videoPlayer = _customBgaVideoPlayer;
                if (videoPlayer == null || videoPlayer.Pointer == IntPtr.Zero)
                {
                    CleanupCustomBga();
                    return;
                }

                if (!_customBgaPrepared && !TryFinishBgaPrepare(videoPlayer))
                {
                    return;
                }

                if (!_customBgaStarted)
                {
                    TryStartBgaPlayback(videoPlayer);
                    return;
                }

                UpdateBgaPauseAndDrift(videoPlayer);
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure("[CustomBga] 갱신 실패", ex);
                CleanupCustomBga();
            }
        }

        private static bool TryFinishBgaPrepare(VideoPlayer videoPlayer)
        {
            if (!videoPlayer.isPrepared)
            {
                if (!_customBgaPrepareTimeoutWarned
                    && _customBgaPrepareStartedAtUnscaled > 0f
                    && (Time.unscaledTime - _customBgaPrepareStartedAtUnscaled) >= 15f)
                {
                    _customBgaPrepareTimeoutWarned = true;
                    MelonLogger.Warning("[CustomBga] 영상 준비(VideoPlayer.Prepare)가 15초 넘게 완료되지 않았습니다. 코덱 또는 파일 손상을 확인하세요.");
                }
                return false;
            }

            uint vw = videoPlayer.width;
            uint vh = videoPlayer.height;
            if (vw > 0 && vh > 0)
            {
                float actualAspect = (float)vw / vh;
                if (_customBgaBgFitter != null && _customBgaBgFitter.Pointer != IntPtr.Zero)
                {
                    _customBgaBgFitter.aspectRatio = actualAspect;
                }
                if (_customBgaFgFitter != null && _customBgaFgFitter.Pointer != IntPtr.Zero)
                {
                    _customBgaFgFitter.aspectRatio = actualAspect;
                }
            }

            _customBgaPrepared = true;
            _customBgaPreparedAtUnscaled = Time.unscaledTime;
            MelonLogger.Msg($"[CustomBga] BGA 준비 완료 (length={videoPlayer.length:F2}s, {vw}x{vh}), 음원 시작 대기 중");
            return true;
        }

        private static void TryStartBgaPlayback(VideoPlayer videoPlayer)
        {
            // 게임 플레이 씬은 진입 후 PlayDelayer 대기를 거쳐 BGM AudioSource가 재생되므로,
            // 실제 음악 AudioSource가 재생을 시작한 시점의 time에 맞춰 영상을 시작한다.
            float nowUnscaled = Time.unscaledTime;
            if (nowUnscaled < _customBgaNextSourceSearchTime)
            {
                return;
            }

            bool slowSearch = _customBgaPreparedAtUnscaled > 0f && (nowUnscaled - _customBgaPreparedAtUnscaled) >= 10f;
            _customBgaNextSourceSearchTime = nowUnscaled + (slowSearch ? 0.5f : 0.05f);
            AudioSource? musicSource = FindPlayingMusicAudioSource(videoPlayer.length, out float matchedClipLength);
            if (musicSource == null)
            {
                if (slowSearch && !_customBgaSourceTimeoutWarned)
                {
                    _customBgaSourceTimeoutWarned = true;
                    MelonLogger.Warning($"[CustomBga] 이 곡의 커스텀 음원 또는 영상 길이({videoPlayer.length:F2}s)와 비슷한(±10s) BGM AudioSource를 10초 동안 찾지 못해 탐색 주기를 0.5초로 낮춥니다.");
                }
                return;
            }

            float rawStartTime = musicSource.time;
            double startTime = double.IsFinite(rawStartTime) ? Math.Max(0.0, rawStartTime) : 0.0;
            if (BgaSyncLogic.IsPastVideoEnd(startTime, videoPlayer.length))
            {
                // 준비 지연 또는 짧은 BGA로 음원이 이미 영상 끝을 지난 경우 Play()가 0초부터 재생되지 않게 건너뛴다.
                _customBgaMusicSource = musicSource;
                _customBgaStarted = true;
                _customBgaNextDriftCheckTime = nowUnscaled + 1.0f;
                _customBgaNextResyncTime = nowUnscaled + 1.5f;
                MelonLogger.Msg($"[CustomBga] 음원 위치({startTime:F3}s)가 이미 영상 끝({videoPlayer.length:F2}s)을 지나 BGA 재생을 건너뜁니다.");
                return;
            }

            if (_customBgaBgImage != null && _customBgaBgImage.Pointer != IntPtr.Zero)
            {
                _customBgaBgImage.enabled = true;
            }
            if (_customBgaFgImage != null && _customBgaFgImage.Pointer != IntPtr.Zero)
            {
                _customBgaFgImage.enabled = true;
            }

            if (startTime > 0.01 && videoPlayer.length > 0.1 && startTime < videoPlayer.length - 0.1)
            {
                videoPlayer.time = startTime;
            }

            videoPlayer.Play();
            _customBgaMusicSource = musicSource;
            _customBgaStarted = true;
            _customBgaNextDriftCheckTime = nowUnscaled + 1.0f;
            _customBgaNextResyncTime = nowUnscaled + 1.5f;
            MelonLogger.Msg($"[CustomBga] BGA 재생 시작 (musicTime={startTime:F3}s, clipLength={matchedClipLength:F2}s)");
        }

        private static void UpdateBgaPauseAndDrift(VideoPlayer videoPlayer)
        {
            if (videoPlayer == null || videoPlayer.Pointer == IntPtr.Zero)
            {
                return;
            }

            AudioSource? music = GetAliveBgaMusicSource(out AudioClip? clip);

            // 게임 일시정지(PausePopup)는 Time.timeScale을 0으로 내리지 않고 음원/내부 상태를 멈출 수 있으므로
            // Time.timeScale, AudioListener.pause, 재생 중인 BGM AudioSource의 일시정지 상태를 함께 확인한다.
            bool pausedByMusic = music is not null && clip is not null && IsPausedMidway(music, clip);
            bool paused = Time.timeScale <= 0.0001f || AudioListener.pause || pausedByMusic;
            if (paused)
            {
                if (!_customBgaPausedByTimeScale)
                {
                    if (videoPlayer.isPlaying)
                    {
                        videoPlayer.Pause();
                    }
                    _customBgaPausedByTimeScale = true;
                }
                return;
            }

            if (_customBgaPausedByTimeScale)
            {
                ResumeBgaAfterPause(videoPlayer, music);
                return;
            }

            if (Time.unscaledTime >= _customBgaNextDriftCheckTime)
            {
                _customBgaNextDriftCheckTime = Time.unscaledTime + 0.5f;
                CorrectBgaDrift(videoPlayer, music);
            }
        }

        // 영상이 따라가는 음원. 음원이나 클립이 이미 파괴됐으면 null.
        private static AudioSource? GetAliveBgaMusicSource(out AudioClip? clip)
        {
            clip = null;
            AudioSource? music = _customBgaMusicSource;
            if (music == null || music.Pointer == IntPtr.Zero)
            {
                return null;
            }

            clip = music.clip;
            return clip != null && clip.Pointer != IntPtr.Zero ? music : null;
        }

        private static bool IsPausedMidway(AudioSource music, AudioClip clip)
        {
            float musicTime = music.time;
            float clipLength = clip.length;
            return !music.isPlaying && musicTime > 0.01f && musicTime < clipLength - 0.15f;
        }

        private static void ResumeBgaAfterPause(VideoPlayer videoPlayer, AudioSource? music)
        {
            // 영상이 음악보다 먼저 끝난 뒤의 일시정지 해제라면 마지막 화면을 그대로 둔다.
            if (TrySeekBgaToMusic(videoPlayer, music))
            {
                videoPlayer.Play();
            }

            // Play가 예외를 던지면 여기까지 오지 않아 다음 프레임에 다시 시도한다.
            _customBgaPausedByTimeScale = false;
            _customBgaNextDriftCheckTime = Time.unscaledTime + 0.5f;
        }

        // 음악 위치로 영상을 옮긴다. 음악이 이미 영상 끝을 지났으면 false(다시 틀지 않음).
        private static bool TrySeekBgaToMusic(VideoPlayer videoPlayer, AudioSource? music)
        {
            if (music is null || !music.isPlaying)
            {
                return true;
            }

            float rawResumeTime = music.time;
            double resumeTime = double.IsFinite(rawResumeTime) ? Math.Max(0.0, rawResumeTime) : 0.0;
            double videoLength = videoPlayer.length;
            if (!double.IsFinite(videoLength))
            {
                return true;
            }

            if (BgaSyncLogic.IsPastVideoEnd(resumeTime, videoLength))
            {
                return false;
            }

            if (videoLength > 0.1 && resumeTime < videoLength - 0.1)
            {
                videoPlayer.time = resumeTime;
            }

            return true;
        }

        private static void CorrectBgaDrift(VideoPlayer videoPlayer, AudioSource? music)
        {
            if (music is null || !music.isPlaying)
            {
                return;
            }

            double musicTime = music.time;
            double videoTime = videoPlayer.time;
            double drift = videoTime - musicTime;
            if (double.IsFinite(musicTime)
                && double.IsFinite(videoTime)
                && Math.Abs(drift) > 0.25
                && Time.unscaledTime >= _customBgaNextResyncTime
                && !BgaSyncLogic.IsPastVideoEnd(musicTime, videoPlayer.length))
            {
                videoPlayer.time = Math.Max(0.0, musicTime);
                _customBgaNextResyncTime = Time.unscaledTime + 1.5f;
                MelonLogger.Msg($"[CustomBga] 싱크 보정: video={videoTime:F3}s -> music={musicTime:F3}s (drift={drift:+0.000;-0.000}s)");
            }
        }

        private static void CleanupCustomBga()
        {
            _customBgaActive = false;
            _customBgaPrepared = false;
            _customBgaStarted = false;
            _customBgaPausedByTimeScale = false;
            _customBgaPrepareTimeoutWarned = false;
            _customBgaSourceTimeoutWarned = false;
            _customBgaPrepareStartedAtUnscaled = 0f;
            _customBgaPreparedAtUnscaled = 0f;
            _customBgaNextSourceSearchTime = 0f;
            _customBgaNextDriftCheckTime = 0f;
            _customBgaNextResyncTime = 0f;
            _customBgaMusicSource = null;

            VideoPlayer? videoPlayer = _customBgaVideoPlayer;
            _customBgaVideoPlayer = null;
            _customBgaBgImage = null;
            _customBgaFgImage = null;
            _customBgaBgFitter = null;
            _customBgaFgFitter = null;

            if (videoPlayer != null && videoPlayer.Pointer != IntPtr.Zero)
            {
                try
                {
                    videoPlayer.Stop();
                    videoPlayer.targetTexture = null;
                }
                catch
                {
                }
            }

            GameObject? overlayGo = _customBgaObject;
            _customBgaObject = null;
            SafeDestroyUnityObject(overlayGo);

            RenderTexture? rt = _customBgaRenderTexture;
            _customBgaRenderTexture = null;
            if (rt != null && rt.Pointer != IntPtr.Zero)
            {
                try
                {
                    rt.Release();
                }
                catch
                {
                }
                SafeDestroyUnityObject(rt);
            }
        }

        private static AudioSource? FindPlayingMusicAudioSource(double videoLength, out float bestClipLength)
        {
            bestClipLength = 0f;
            var sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            if (sources is null || sources.Length == 0)
            {
                return null;
            }

            IntPtr customClipPtr = GetCurrentCustomBgmClipPointer();
            AudioSource? best = null;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null || src.Pointer == IntPtr.Zero || !src.isPlaying)
                {
                    continue;
                }

                AudioClip? clip = src.clip;
                if (clip == null || clip.Pointer == IntPtr.Zero)
                {
                    continue;
                }

                float clipLen = clip.length;
                bool isCurrentCustomClip = customClipPtr != IntPtr.Zero && clip.Pointer == customClipPtr;
                double? score = BgaSyncLogic.ScoreMusicCandidate(isCurrentCustomClip, clipLen, videoLength);
                if (score is null)
                {
                    continue;
                }

                if (score.Value < bestDiff)
                {
                    bestDiff = score.Value;
                    best = src;
                    bestClipLength = clipLen;
                }
            }

            return best;
        }

        // 지금 곡에 공급한 커스텀 음원 클립의 IL2CPP 포인터. 캐시를 읽기만 한다(플레이 중 핫리로드 무효화를 일으키지 않도록 TryGetCachedCustomBgm을 쓰지 않는다).
        private static IntPtr GetCurrentCustomBgmClipPointer()
        {
            string? musicPath = CurrentPlayAlbum?.MusicPath;
            if (string.IsNullOrEmpty(musicPath)
                || !CustomBgmClipCache.TryGetValue(ToServePath(musicPath), out BgmCacheEntry? entry)
                || entry.Clip == null
                || entry.Clip.Pointer == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            return entry.Clip.Pointer;
        }

        private static Image? TryGetPlayerBaseImage(object playerBase, string[] candidateNames)
        {
            Type type = playerBase.GetType();
            object? raw = null;
            for (int i = 0; i < candidateNames.Length; i++)
            {
                raw = TryGetMemberValue(playerBase, type, candidateNames[i]);
                if (raw is not null)
                {
                    break;
                }
            }

            if (raw is null)
            {
                return null;
            }

            if (raw is Image img)
            {
                return UnwrapAliveIl2Cpp(img) is Image alive ? alive : null;
            }

            if (raw is Il2CppObjectBase il2CppObj && il2CppObj.Pointer != IntPtr.Zero)
            {
                Image? casted = il2CppObj.TryCast<Image>();
                if (casted != null && casted.Pointer != IntPtr.Zero)
                {
                    return casted;
                }
            }

            return null;
        }
    }
}
