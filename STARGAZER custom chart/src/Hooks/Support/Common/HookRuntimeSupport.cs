using System;
using System.Collections.Generic;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static bool EnableVerboseInvocationLogging => CustomConfig.VerboseInvocationLogging;
        private static bool EnableFocusedHarmonyInvocationLogging => CustomConfig.FocusedHarmonyInvocationLogging;
        private static bool EnableRuntimeProbeLogging => CustomConfig.RuntimeProbeLogging;
        private static bool EnableTrackSelectorVerboseLogging => CustomConfig.TrackSelectorVerboseLogging;

        private const int MaxLoggedOnceEntries = 4096;
        private static readonly HashSet<string> LoggedOnceCache = new HashSet<string>(StringComparer.Ordinal);
        private static readonly object LoggedOnceLock = new object();
        private static bool _logOnceOverflowWarned;

        private static bool LogOnce(string key)
        {
            bool warnOverflow = false;
            bool added = false;
            lock (LoggedOnceLock)
            {
                if (LoggedOnceCache.Contains(key))
                {
                    return false;
                }

                if (LoggedOnceCache.Count >= MaxLoggedOnceEntries)
                {
                    if (!_logOnceOverflowWarned)
                    {
                        _logOnceOverflowWarned = true;
                        warnOverflow = true;
                    }
                }
                else
                {
                    added = LoggedOnceCache.Add(key);
                }
            }

            if (warnOverflow)
            {
                MelonLoader.MelonLogger.Warning($"[LogOnce] 1회 로그 캐시 상한({MaxLoggedOnceEntries})에 도달해 이후 신규 키 로그는 생략합니다.");
            }

            return added;
        }

        // 키는 PatchSpec 논리 이름(TypeName.MethodName)이다. 대체 해석된 대상도 같은 키로 판정된다.
        private static readonly HashSet<string> FocusedHarmonyInvocationMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "Il2CppStargazer.Play.PlayerBase.Play",
            PatternLoaderTypeName + ".Load",
            PatternLoaderTypeName + "." + PatternLoaderLambdaName,
            "Il2CppStargazer.Play.Widgets.CurrentTrackViewer.Listen",
            "Il2CppStargazer.Travel.Result.PlayInfoViewer.ShowPlayInfo",
            "Il2CppStargazer.Travel.LevelSelector.LevelSelector.FetchJacektImage",
        };

        private const int InvocationLogWindowMs = 1000;
        private const int InvocationLogMaxPerWindow = 3;

        // savecustomkey/config.txt의 autoplay 값으로 제어한다. 파일이 없으면 autoplay=false로 새로 만든다.
        // 메인 스레드 전용: Harmony 훅과 Unity 콜백 모두 메인 스레드에서 실행된다.
        private static bool EnableForceAutoPlayAtPlayerBasePlay => CustomConfig.AutoPlay;
        internal static bool IsCustomChartPlayActive;
    }
}
