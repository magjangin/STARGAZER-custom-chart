using System;
using MelonLoader;
using UnityEngine;
using UnityEngine.Video;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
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
                    && HasElapsedSince(_customBgaPrepareStartedAtUnscaled, Time.unscaledTime, 15f))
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

            bool slowSearch = HasElapsedSince(_customBgaPreparedAtUnscaled, nowUnscaled, 10f);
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

            double startTime = ClampPlaybackTime(musicSource.time);
            double videoLength = videoPlayer.length;
            if (double.IsFinite(videoLength) && BgaSyncLogic.IsPastVideoEnd(startTime, videoLength))
            {
                // 준비 지연 또는 짧은 BGA로 음원이 이미 영상 끝을 지난 경우 Play()가 0초부터 재생되지 않게 건너뛴다.
                _customBgaMusicSource = musicSource;
                _customBgaStarted = true;
                _customBgaNextDriftCheckTime = nowUnscaled + 1.0f;
                _customBgaNextResyncTime = nowUnscaled + 1.5f;
                MelonLogger.Msg($"[CustomBga] 음원 위치({startTime:F3}s)가 이미 영상 끝({videoLength:F2}s)을 지나 BGA 재생을 건너뜁니다.");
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

            SeekVideoWithinBounds(videoPlayer, startTime, videoLength, minSeekTime: 0.01);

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

            double resumeTime = ClampPlaybackTime(music.time);
            double videoLength = videoPlayer.length;
            if (!double.IsFinite(videoLength))
            {
                return true;
            }

            if (BgaSyncLogic.IsPastVideoEnd(resumeTime, videoLength))
            {
                return false;
            }

            SeekVideoWithinBounds(videoPlayer, resumeTime, videoLength, minSeekTime: 0.0);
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
            double videoLength = videoPlayer.length;
            double drift = videoTime - musicTime;
            if (double.IsFinite(musicTime)
                && double.IsFinite(videoTime)
                && double.IsFinite(videoLength)
                && Math.Abs(drift) > 0.25
                && Time.unscaledTime >= _customBgaNextResyncTime
                && !BgaSyncLogic.IsPastVideoEnd(musicTime, videoLength))
            {
                videoPlayer.time = Math.Max(0.0, musicTime);
                _customBgaNextResyncTime = Time.unscaledTime + 1.5f;
                MelonLogger.Msg($"[CustomBga] 싱크 보정: video={videoTime:F3}s -> music={musicTime:F3}s (drift={drift:+0.000;-0.000}s)");
            }
        }

        private static bool HasElapsedSince(float startedAt, float now, float seconds)
            => startedAt > 0f && (now - startedAt) >= seconds;

        private static double ClampPlaybackTime(float rawTime)
            => double.IsFinite(rawTime) ? Math.Max(0.0, rawTime) : 0.0;

        private static void SeekVideoWithinBounds(VideoPlayer videoPlayer, double targetTime, double videoLength, double minSeekTime)
        {
            if (targetTime >= minSeekTime
                && videoLength > BgaSyncLogic.EndMargin
                && targetTime < videoLength - BgaSyncLogic.EndMargin)
            {
                videoPlayer.time = targetTime;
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
    }
}
