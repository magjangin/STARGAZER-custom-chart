using System;
using System.IO;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod : MelonMod
    {
        private static readonly HarmonyLib.Harmony RuntimeHarmonyInstance = new HarmonyLib.Harmony("com.hwayoungwang.stargazer.customchart");

        // MelonLoader는 OnEarlyInitializeMelon → [HarmonyPatch] PatchAll(각 Prepare) → OnInitializeMelon 순으로 부른다.
        // Prepare가 설정을 처음 읽으므로 로거와 게임 폴더 경로를 여기서 먼저 연결한다(OnInitializeMelon에서도 다시 연결 — 무해).
        public override void OnEarlyInitializeMelon()
        {
            try
            {
                SafeTextReader.EnsureInitialized();
                CustomConfig.ResolveBaseDirectory = HookHealth.ResolveGameDirectory;
                CustomConfig.AttachLogger(MelonLogger.Msg, MelonLogger.Warning);
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"[Mod] OnEarlyInitializeMelon failed: {FormatExceptionMessage(ex)}");
            }
        }

        public override void OnInitializeMelon()
        {
            LoggerInstance.Msg("[Mod] OnInitialize called.");

            RunStep("SafeTextReader", SafeTextReader.EnsureInitialized);
            RunStep("ConfigInit", () =>
            {
                CustomConfig.ResolveBaseDirectory = HookHealth.ResolveGameDirectory;
                CustomConfig.AttachLogger(MelonLogger.Msg, MelonLogger.Warning);
            });
            RunStep("EnsureAlbumRoot", EnsureAlbumRootExists);
            RunStep("ConfigLog", () =>
            {
                // 여기서 한 번 읽어 두면 savecustomkey 폴더와 기본 config.txt가 없을 때 만들어진다.
                LoggerInstance.Msg($"[Mod] autoplay={CustomConfig.AutoPlay} (설정: {CustomConfig.FilePath})");
                LoggerInstance.Msg($"[Mod] NoteSway={CustomConfig.NoteSway} NoteSpeedChaos={CustomConfig.NoteSpeedChaos}");
            });
            RunStep("GameFingerprint", HookHealth.CheckGameFingerprint);
            RunStep("HookTable", ValidateInvocationHookTable);
            RunStep("BgmDebug", LogBgmDebugFileInfo);
            RunStep("BgmPreload", StartCustomBgmPreload);
            RunStep("JacketPreload", StartCustomJacketPreload);
            ApplyDeferredPatches();
        }

        public override void OnLateInitializeMelon()
        {
            try
            {
                // 이 시점엔 [HarmonyPatch] 클래스(SaveGuard 등)의 PatchAll이 끝나 있다. 이후 요약부터 한 번도
                // 보고되지 않은 핵심 기능을 실패로 센다(HookHealth.CriticalFeatures).
                HookHealth.MarkStartupComplete();
                ApplyDeferredPatches();
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"[Mod] OnLateInitializeMelon failed: {FormatExceptionMessage(ex)}");
            }
        }

        // 프레임당 1회. 노트 연출 훅이 노트마다 Time.*(IL2CPP 호출)를 읽지 않도록 값을 미리 받아 둔다.
        // 연출이 꺼져 있으면 아무것도 하지 않는다.
        public override void OnUpdate()
        {
            try
            {
                CacheNoteMotionFrame();
            }
            catch (Exception ex)
            {
                WarnNoteMotionOnce("frame", ex);
            }
            UpdateCustomBga();
            if (CustomConfig.SmokeTest)
            {
                SmokeTest.Tick();
            }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (CustomConfig.SmokeTest)
            {
                SmokeTest.OnSceneLoaded();
            }

            try
            {
                if (!SaveGuardLogic.ShouldPreservePlaySession(sceneName))
                {
                    CleanupCustomBga();
                    ResetPlaySessionState();
                    if (SaveGuardLogic.ShouldClearLevelSelectorAlbum(sceneName))
                    {
                        LevelSelectorAlbum = null;
                        ResetFocusedViewerDebounce();
                    }
                }

                ApplyDeferredPatches();
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"[Mod] OnSceneWasLoaded failed: {FormatExceptionMessage(ex)}");
            }
        }

        // 수동 Patch 계열은 대상 타입이 늦게 로드될 수 있어 초기화/후기 초기화/씬 로드마다 다시 시도한다.
        // 각 단계를 개별 격리해 앞쪽 수동 패치가 예외를 던져도 뒤쪽 패치와 [Health][CRITICAL] 요약이 막히지 않게 한다.
        private void ApplyDeferredPatches()
        {
            RunStep("FocusedTrackViewerPatch", TryApplyFocusedTrackViewerPatches);
            RunStep("JudgeAllPerfectPatch", () => JudgeAllPerfectPatch.Initialize(RuntimeHarmonyInstance));
            RunStep("TrackUnlockAllPatch", () => TrackUnlockAllPatch.Initialize(RuntimeHarmonyInstance));
            // [HarmonyPatch] 클래스(공용 훅)는 OnInitializeMelon 전에 PatchAll로 이미 걸려 있다.
            RunStep("BmsInjectPathHealth", ReportBmsInjectPathHealth);
            // 상태가 바뀐 경우에만 [Health] 요약이 다시 찍힌다(HookHealth.LogSummary 참고).
            RunStep("HookHealth", HookHealth.LogSummary);
        }

        private void RunStep(string stepName, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"[Mod] {stepName} failed: {FormatExceptionMessage(ex)}");
            }
        }

        // 게임 디렉터리에 'hwa' 폴더(커스텀 곡 루트)를 자동으로 만든다.
        private void EnsureAlbumRootExists()
        {
            string hwaPath = CustomAlbumRegistry.RootPath;
            if (Directory.Exists(hwaPath))
            {
                LoggerInstance.Msg($"[Mod] Directory already exists: {hwaPath}");
                return;
            }

            Directory.CreateDirectory(hwaPath);
            LoggerInstance.Msg($"[Mod] Created directory: {hwaPath}");
        }
    }
}
