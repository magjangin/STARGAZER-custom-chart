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
                catch (Exception ex)
                {
                    LogRepeatedHookFailure("[CustomBga] VideoPlayer 정리 실패", ex);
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
                catch (Exception ex)
                {
                    LogRepeatedHookFailure("[CustomBga] RenderTexture 해제 실패", ex);
                }
                SafeDestroyUnityObject(rt);
            }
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
