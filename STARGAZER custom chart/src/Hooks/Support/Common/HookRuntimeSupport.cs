using System;
using System.Collections.Generic;
using System.Text;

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

        // 곡 선택 커서 이동·화면 갱신마다 불리는 훅의 예외 로그용. 게임 업데이트로 같은 예외가 호출마다 나면
        // 예전엔 커서를 움직일 때마다 경고/오류 한 줄씩 로그 파일에 써 메인 스레드를 붙잡았다(성공 경로 로그는 이미 1회로 줄여 둠).
        // (위치, 예외 형식)별로 1·10·100·1000…번째만 남기고 몇 번째인지 함께 적는다(RepeatedLogLogic). 메시지 머리의 [태그]는
        // build-and-deploy.md 트러블슈팅 맵이 쓰므로 호출부가 그대로 넘긴다.
        private const int MaxRepeatedFailureKeys = 256;
        private static readonly Dictionary<string, long> RepeatedFailureCounts = new Dictionary<string, long>(StringComparer.Ordinal);

        private static void LogRepeatedHookFailure(string context, Exception ex, bool asError = false)
        {
            Exception root = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
            string key = context + "|" + root.GetType().FullName;
            long occurrence;
            lock (RepeatedFailureCounts)
            {
                if (!RepeatedFailureCounts.TryGetValue(key, out occurrence) && RepeatedFailureCounts.Count >= MaxRepeatedFailureKeys)
                {
                    RepeatedFailureCounts.Clear();
                }

                occurrence++;
                RepeatedFailureCounts[key] = occurrence;
            }

            if (!RepeatedLogLogic.ShouldLogOccurrence(occurrence))
            {
                return;
            }

            string message = occurrence == 1
                ? $"{context}: {FormatExceptionMessage(ex)} (같은 위치·같은 예외의 반복은 10·100·1000…번째만 남깁니다)"
                : $"{context}: {FormatExceptionMessage(ex)} — 같은 실패 {occurrence}번째";
            if (asError)
            {
                MelonLoader.MelonLogger.Error(message);
            }
            else
            {
                MelonLoader.MelonLogger.Warning(message);
            }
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

        internal static string FormatKeyValuePairs<TValue>(
            IReadOnlyDictionary<string, TValue> entries,
            string kvSeparator,
            string entrySeparator,
            string prefix = "",
            string emptyText = "",
            Func<TValue, string>? valueFormatter = null)
        {
            if (entries.Count == 0)
            {
                return emptyText;
            }

            var sb = new StringBuilder(prefix);
            bool first = true;
            foreach (KeyValuePair<string, TValue> kvp in entries)
            {
                if (!first)
                {
                    sb.Append(entrySeparator);
                }

                first = false;
                sb.Append(kvp.Key);
                sb.Append(kvSeparator);
                sb.Append(valueFormatter is null ? kvp.Value : valueFormatter(kvp.Value));
            }

            return sb.ToString();
        }

        private static List<string> CollectAlbumPreloadPaths(int maxEntries, Func<CustomAlbum, string?> selectPath)
        {
            var preloadPaths = new List<string>();
            var queuedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CustomAlbum album in CustomAlbumRegistry.GetAlbums())
            {
                if (maxEntries > 0 && preloadPaths.Count >= maxEntries)
                {
                    break;
                }

                string? path = selectPath(album);
                if (path is not null)
                {
                    string servePath = ToServePath(path);
                    if (queuedPaths.Add(servePath))
                    {
                        preloadPaths.Add(servePath);
                    }
                }
            }

            return preloadPaths;
        }
    }
}
