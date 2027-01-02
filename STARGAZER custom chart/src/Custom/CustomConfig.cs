using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace STARGAZER_custom_chart
{
    // savecustomkey/config.txt 설정. hwa 폴더와 같은 위치(게임 루트)에 둔다.
    // 형식은 info.txt와 같은 "키 = 값" 또는 "키 : 값" 한 줄씩. '#'으로 시작하는 줄은 주석.
    // 파일이 없으면 기본값으로 새로 만들어 준다 — 사용자가 뭘 바꿀 수 있는지 파일 자체로 알 수 있도록.
    // 이미 있는 파일에 새 설정이 추가됐다면, 빠진 항목만 주석과 함께 파일 끝에 덧붙인다.
    internal static partial class CustomConfig
    {
        private const string FolderName = "savecustomkey";
        private const string FileName = "config.txt";

        private const string HeaderText =
            "# STARGAZER Custom Chart 설정\n"
            + "# 값을 바꾼 뒤 게임을 다시 시작하면 적용됩니다.\n";

        // 설정은 [HarmonyPatch] 클래스의 Prepare(예: NoteMotionPatches → NoteSway)가 처음 읽는데, 그 시점은
        // ModEntry가 로거를 연결하기 전이다(2026-11-24 실측: [Config] 로그가 한 줄도 남지 않음 — 값 해석 경고까지 버려졌다).
        // 그래서 로거가 붙기 전 메시지는 모아 두었다가 AttachLogger에서 한꺼번에 내보낸다.
        private static readonly object PendingLogsLock = new object();
        private static List<(bool IsWarning, string Message)>? _pendingLogs = new List<(bool, string)>();
        private static Action<string>? _logInfoSink;
        private static Action<string>? _logWarningSink;

        internal static void LogInfo(string message) => Emit(false, message);

        internal static void LogWarning(string message) => Emit(true, message);

        private static void Emit(bool isWarning, string message)
        {
            Action<string>? sink;
            lock (PendingLogsLock)
            {
                sink = isWarning ? _logWarningSink : _logInfoSink;
                if (sink is null)
                {
                    // 상한: 로거가 끝내 안 붙는 환경(단위 테스트)에서 무한히 쌓이지 않게.
                    if (_pendingLogs is { Count: < 256 })
                    {
                        _pendingLogs.Add((isWarning, message));
                    }

                    return;
                }
            }

            sink(message);
        }

        internal static void AttachLogger(Action<string> info, Action<string> warning)
        {
            if (info is null || warning is null)
            {
                return;
            }

            List<(bool IsWarning, string Message)>? flushed;
            lock (PendingLogsLock)
            {
                _logInfoSink = info;
                _logWarningSink = warning;
                flushed = _pendingLogs;
                _pendingLogs = null;
            }

            if (flushed is null)
            {
                return;
            }

            foreach ((bool isWarning, string message) in flushed)
            {
                (isWarning ? warning : info)(message);
            }
        }

        // MelonLoader 0.7(net6)에서는 AppDomain.BaseDirectory가 빈 문자열이므로 ModEntry에서
        // HookHealth.ResolveGameDirectory로 연결한다. 연결 전에 읽혀도 절대 경로가 되도록 현재 디렉터리로 폴백한다
        // (게임은 게임 폴더를 작업 디렉터리로 시작한다). xUnit 테스트는 LoadFromFolder로 폴더를 직접 넘긴다.
        private static volatile Func<string> _resolveBaseDirectory = () =>
            string.IsNullOrWhiteSpace(AppDomain.CurrentDomain.BaseDirectory)
                ? Environment.CurrentDirectory
                : AppDomain.CurrentDomain.BaseDirectory;

        internal static Func<string> ResolveBaseDirectory
        {
            get => _resolveBaseDirectory;
            set => _resolveBaseDirectory = value ?? throw new ArgumentNullException(nameof(value));
        }

        // 파일 생성·누락 항목 추가·기본값 조회가 모두 이 단일 정의를 사용한다.
        private static readonly ConfigEntry[] Entries =
        {
            new ConfigEntry("autoplay", "false",
                "오토플레이 강제 사용 여부 (true = 자동 연주 및 공식 기록 저장 차단, false = 직접 플레이)"),

            new ConfigEntry("AllPerfect", "false",
                "올 퍼펙트 판정 모드 (true = 키 입력 시 타이밍 오차 없이 무조건 BLUE 최고 판정 및 결과 100% 반영, false = 기본 판정)"),
            new ConfigEntry("AllPerfectCustomOnly", "true",
                "올 퍼펙트 판정을 커스텀 곡에서만 적용할지 여부 (true = 커스텀 곡 전용, false = 공식 곡에도 적용 및 공식 기록 저장 차단)"),

            new ConfigEntry("UnlockAll", "true",
                "전곡 해금 및 볼트 제한 해제 (true = 볼트/DLC/어드벤처 잠금 없이 모든 공식 수록곡 즉시 플레이 가능, false = 기본 잠금 유지)"),

            new ConfigEntry("NoteSway", "0",
                "노트가 눈송이처럼 좌우로 흔들리며 내려오는 연출 (1 = 켜짐, 0 = 꺼짐)",
                "판정에는 전혀 영향이 없는 순수 시각 효과입니다."),
            new ConfigEntry("NoteSwayAmplitude", "20",
                "흔들림 폭 (픽셀). 너무 크면 레인 밖으로 나가 잘릴 수 있습니다."),
            new ConfigEntry("NoteSwaySpeed", "0.8",
                "흔들림 속도 (초당 왕복 횟수)"),
            new ConfigEntry("NoteSwayDamping", "1",
                "판정선에 가까워지면 흔들림을 잦아들게 함 (1 = 켜짐, 0 = 꺼짐)",
                "끄면 판정선에 닿는 순간까지 계속 흔들립니다."),
            new ConfigEntry("NoteSwayDampingTime", "0.4",
                "판정선 도달 몇 초 전부터 흔들림이 잦아들지"),

            new ConfigEntry("NoteSpeedChaos", "0",
                "[챌린지] 노트마다 낙하 속도를 제각각으로 (1 = 켜짐, 0 = 꺼짐)",
                "노트끼리 서로 추월하므로 읽기가 매우 어려워집니다. 판정에는 영향이 없습니다."),
            new ConfigEntry("NoteSpeedChaosMin", "0.6",
                "속도 배율 범위 (1 = 원래 속도). 예: 0.6 ~ 1.8"),
            new ConfigEntry("NoteSpeedChaosMax", "1.8") { GroupWithPrevious = true },
            new ConfigEntry("NoteSpeedChaosPerLane", "1",
                "1 = 레인마다 속도가 다름(같은 레인 안에서는 순서 유지, 읽을 수는 있음)",
                "0 = 노트마다 속도가 다름(완전 카오스)"),

            new ConfigEntry("VerboseInvocationLogging", "false",
                "[디버그] Harmony 훅 호출 로그 출력 여부 (true = 켜짐, false = 꺼짐)"),
            new ConfigEntry("FocusedHarmonyInvocationLogging", "true",
                "[디버그] VerboseInvocationLogging 활성 시 주요 훅만 로그 출력 (true = 주요 훅만, false = 전체)"),
            new ConfigEntry("RuntimeProbeLogging", "false",
                "[디버그] 런타임 프로브 상세 로그 출력 여부"),
            new ConfigEntry("TrackSelectorVerboseLogging", "false",
                "[디버그] TrackSelector 주입 상세 로그 출력 여부"),

            new ConfigEntry("BgmCacheMaxEntries", "24",
                "메모리에 유지할 커스텀 BGM AudioClip 최대 개수 (0 = 무제한, 초과 시 가장 오래 안 쓴 클립부터 해제)"),
            new ConfigEntry("JacketCacheMaxEntries", "32",
                "메모리에 유지할 커스텀 자켓 Sprite/Texture2D 최대 개수 (0 = 무제한, 초과 시 가장 오래 안 쓴 자켓부터 메모리 해제)"),
            new ConfigEntry("BgaEnabled", "true",
                "커스텀 곡 BGA(배경 영상) 재생 여부 (true = 앨범 폴더의 bga.mp4/webm 등 자동 재생, false = 끄기)"),

            new ConfigEntry("SmokeTest", "false",
                "무인 점검 (true = 게임을 켜면 소리 없이 커스텀 곡 하나를 자동 연주하고 로그에 [SmokeTest] PASS/FAIL을 남김, false = 끄기)",
                "모드가 잘 도는지 볼 때만 켜고, 다 보았으면 false로 되돌리세요. 기록은 저장되지 않습니다."),
        };

        private static readonly Dictionary<string, string> DefaultsByKey = BuildDefaultsMap();

        private static Dictionary<string, string> BuildDefaultsMap()
        {
            var map = new Dictionary<string, string>(Entries.Length, StringComparer.OrdinalIgnoreCase);
            foreach (ConfigEntry entry in Entries)
            {
                map[entry.Key] = entry.DefaultValue;
            }
            return map;
        }

        // 파일을 한 번만 읽어 만든 값 묶음. 설정은 게임 재시작 시에만 바뀌므로(HeaderText 안내) 다시 읽지 않는다.
        // 노트 연출/판정 훅이 프레임·노트마다 읽으므로 초기화 후 접근은 잠금 없이 Volatile.Read 1회로 끝난다.
        private static readonly object CurrentLock = new object();
        private static Settings? _current;

        private static Settings Current
        {
            get
            {
                Settings? current = Volatile.Read(ref _current);
                if (current is not null)
                {
                    return current;
                }

                lock (CurrentLock)
                {
                    current = _current;
                    if (current is null)
                    {
                        current = Load(FolderPath, FilePath);
                        Volatile.Write(ref _current, current);
                    }

                    return current;
                }
            }
        }

        public static bool AutoPlay => Current.AutoPlay;
        public static bool AllPerfect => Current.AllPerfect;
        public static bool AllPerfectCustomOnly => Current.AllPerfectCustomOnly;
        public static bool UnlockAll => Current.UnlockAll;
        public static bool NoteSway => Current.NoteSway;
        public static float NoteSwayAmplitude => Current.NoteSwayAmplitude;
        public static float NoteSwaySpeed => Current.NoteSwaySpeed;
        public static bool NoteSwayDamping => Current.NoteSwayDamping;
        public static float NoteSwayDampingTime => Current.NoteSwayDampingTime;
        public static bool NoteSpeedChaos => Current.NoteSpeedChaos;
        public static float NoteSpeedChaosMin => Current.NoteSpeedChaosMin;
        public static float NoteSpeedChaosMax => Current.NoteSpeedChaosMax;
        public static bool NoteSpeedChaosPerLane => Current.NoteSpeedChaosPerLane;
        public static bool VerboseInvocationLogging => Current.VerboseInvocationLogging;
        public static bool FocusedHarmonyInvocationLogging => Current.FocusedHarmonyInvocationLogging;
        public static bool RuntimeProbeLogging => Current.RuntimeProbeLogging;
        public static bool TrackSelectorVerboseLogging => Current.TrackSelectorVerboseLogging;
        public static int BgmCacheMaxEntries => Current.BgmCacheMaxEntries;
        public static int JacketCacheMaxEntries => Current.JacketCacheMaxEntries;
        public static bool BgaEnabled => Current.BgaEnabled;
        public static bool SmokeTest => Current.SmokeTest;

        public static string FolderPath => Path.Combine(ResolveBaseDirectory(), FolderName);

        public static string FilePath => Path.Combine(FolderPath, FileName);

        internal static Settings LoadFromFolder(string folderPath)
        {
            return Load(folderPath, Path.Combine(folderPath, FileName));
        }

        private static Settings Load(string folderPath, string filePath)
        {
            // Entries 기본값으로 초기화된 Settings를 만든 뒤 파일 값으로 덮어쓴다.
            var settings = CreateDefaultSettings();

            try
            {
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                    LogInfo($"[Config] 설정 폴더를 만들었습니다: {folderPath}");
                }

                if (!File.Exists(filePath))
                {
                    SafeTextReader.WriteAllTextAtomic(filePath, BuildDefaultContents());
                    LogInfo($"[Config] 기본 설정 파일을 만들었습니다: {filePath}");
                    LogSettingsSummary(settings);
                    return settings;
                }

                if (SafeTextReader.IsTooLarge(filePath))
                {
                    LogWarning($"[Config] 설정 파일 크기가 상한({SafeTextReader.MaxTextFileBytes / (1024 * 1024)}MB)을 넘어 읽지 않고 기본값을 사용합니다: {filePath}");
                    return settings;
                }

                var presentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> values = ParseFile(filePath, presentKeys);
                WarnUnknownKeys(presentKeys);
                AppendMissingEntries(filePath, presentKeys);

                ApplyCoreSettings(settings, values);
                ApplyNoteMotionSettings(settings, values);
                ApplyDiagnosticAndCacheSettings(settings, values);

                LogSettingsSummary(settings);
            }
            catch (Exception ex)
            {
                LogWarning($"[Config] 설정을 읽지 못해 기본값을 사용합니다: {ex.GetType().Name}: {ex.Message}");
            }

            return settings;
        }

        private static void ApplyCoreSettings(Settings settings, Dictionary<string, string> values)
        {
            settings.AutoPlay = ReadBool(values, "autoplay", settings.AutoPlay);
            settings.AllPerfect = ReadBool(values, "AllPerfect", settings.AllPerfect);
            settings.AllPerfectCustomOnly = ReadBool(values, "AllPerfectCustomOnly", settings.AllPerfectCustomOnly);
            settings.UnlockAll = ReadBool(values, "UnlockAll", settings.UnlockAll);
        }

        private static void ApplyNoteMotionSettings(Settings settings, Dictionary<string, string> values)
        {
            settings.NoteSway = ReadBool(values, "NoteSway", settings.NoteSway);
            settings.NoteSwayAmplitude = ClampFloatSetting(values, "NoteSwayAmplitude", settings.NoteSwayAmplitude, 0f, 10000f);
            settings.NoteSwaySpeed = ClampFloatSetting(values, "NoteSwaySpeed", settings.NoteSwaySpeed, 0f, 100f);
            settings.NoteSwayDamping = ReadBool(values, "NoteSwayDamping", settings.NoteSwayDamping);
            settings.NoteSwayDampingTime = ClampFloatSetting(values, "NoteSwayDampingTime", settings.NoteSwayDampingTime, 0f, 60f);

            settings.NoteSpeedChaos = ReadBool(values, "NoteSpeedChaos", settings.NoteSpeedChaos);
            settings.NoteSpeedChaosMin = ReadFloat(values, "NoteSpeedChaosMin", settings.NoteSpeedChaosMin);
            settings.NoteSpeedChaosMax = ReadFloat(values, "NoteSpeedChaosMax", settings.NoteSpeedChaosMax);
            settings.NoteSpeedChaosPerLane = ReadBool(values, "NoteSpeedChaosPerLane", settings.NoteSpeedChaosPerLane);
            NormalizeSpeedChaosRange(settings);
        }

        private static void ApplyDiagnosticAndCacheSettings(Settings settings, Dictionary<string, string> values)
        {
            settings.VerboseInvocationLogging = ReadBool(values, "VerboseInvocationLogging", settings.VerboseInvocationLogging);
            settings.FocusedHarmonyInvocationLogging = ReadBool(values, "FocusedHarmonyInvocationLogging", settings.FocusedHarmonyInvocationLogging);
            settings.RuntimeProbeLogging = ReadBool(values, "RuntimeProbeLogging", settings.RuntimeProbeLogging);
            settings.TrackSelectorVerboseLogging = ReadBool(values, "TrackSelectorVerboseLogging", settings.TrackSelectorVerboseLogging);
            settings.BgmCacheMaxEntries = ReadNonNegativeCacheLimit(values, "BgmCacheMaxEntries", settings.BgmCacheMaxEntries);
            settings.JacketCacheMaxEntries = ReadNonNegativeCacheLimit(values, "JacketCacheMaxEntries", settings.JacketCacheMaxEntries);
            settings.BgaEnabled = ReadBool(values, "BgaEnabled", settings.BgaEnabled);
            settings.SmokeTest = ReadBool(values, "SmokeTest", settings.SmokeTest);
            if (settings.SmokeTest)
            {
                // 점검은 늘 같은 조건으로 돈다. 파일의 값은 그대로 둔다.
                settings.AutoPlay = true;
                settings.AllPerfect = false;
            }
        }

        private static Settings CreateDefaultSettings()
        {
            return new Settings
            {
                AutoPlay = GetDefaultBool("autoplay"),
                AllPerfect = GetDefaultBool("AllPerfect"),
                AllPerfectCustomOnly = GetDefaultBool("AllPerfectCustomOnly"),
                UnlockAll = GetDefaultBool("UnlockAll"),
                NoteSway = GetDefaultBool("NoteSway"),
                NoteSwayAmplitude = GetDefaultFloat("NoteSwayAmplitude"),
                NoteSwaySpeed = GetDefaultFloat("NoteSwaySpeed"),
                NoteSwayDamping = GetDefaultBool("NoteSwayDamping"),
                NoteSwayDampingTime = GetDefaultFloat("NoteSwayDampingTime"),
                NoteSpeedChaos = GetDefaultBool("NoteSpeedChaos"),
                NoteSpeedChaosMin = GetDefaultFloat("NoteSpeedChaosMin"),
                NoteSpeedChaosMax = GetDefaultFloat("NoteSpeedChaosMax"),
                NoteSpeedChaosPerLane = GetDefaultBool("NoteSpeedChaosPerLane"),
                VerboseInvocationLogging = GetDefaultBool("VerboseInvocationLogging"),
                FocusedHarmonyInvocationLogging = GetDefaultBool("FocusedHarmonyInvocationLogging"),
                RuntimeProbeLogging = GetDefaultBool("RuntimeProbeLogging"),
                TrackSelectorVerboseLogging = GetDefaultBool("TrackSelectorVerboseLogging"),
                BgmCacheMaxEntries = GetDefaultInt("BgmCacheMaxEntries"),
                JacketCacheMaxEntries = GetDefaultInt("JacketCacheMaxEntries"),
                BgaEnabled = GetDefaultBool("BgaEnabled"),
                SmokeTest = GetDefaultBool("SmokeTest"),
            };
        }

        private static int GetDefaultInt(string key)
        {
            return DefaultsByKey.TryGetValue(key, out string? raw) ? ParseInt(raw, key, 0) : 0;
        }

        private static bool GetDefaultBool(string key)
        {
            return DefaultsByKey.TryGetValue(key, out string? raw) && ParseBool(raw, key, false);
        }

        private static float GetDefaultFloat(string key)
        {
            return DefaultsByKey.TryGetValue(key, out string? raw) ? ParseFloat(raw, key, 0f) : 0f;
        }

        private static void LogSettingsSummary(Settings settings)
        {
            LogInfo($"[Config] autoplay={settings.AutoPlay} AllPerfect={settings.AllPerfect}(customOnly={settings.AllPerfectCustomOnly}) UnlockAll={settings.UnlockAll}");
            LogInfo($"[Config] NoteSway={settings.NoteSway} amplitude={settings.NoteSwayAmplitude} speed={settings.NoteSwaySpeed} damping={settings.NoteSwayDamping}/{settings.NoteSwayDampingTime}s");
            LogInfo($"[Config] NoteSpeedChaos={settings.NoteSpeedChaos} range={settings.NoteSpeedChaosMin}~{settings.NoteSpeedChaosMax} perLane={settings.NoteSpeedChaosPerLane}");
            LogInfo($"[Config] BgaEnabled={settings.BgaEnabled} BgmCacheMaxEntries={settings.BgmCacheMaxEntries} JacketCacheMaxEntries={settings.JacketCacheMaxEntries}");
        }

        private static float ClampFloatSetting(Dictionary<string, string> values, string key, float fallback, float minAllowed, float maxAllowed)
        {
            float value = ReadFloat(values, key, fallback);
            if (value < minAllowed)
            {
                LogWarning($"[Config] {key} 값은 {minAllowed} 이상이어야 합니다. {value} -> {minAllowed} 로 보정합니다.");
                return minAllowed;
            }

            if (value > maxAllowed)
            {
                LogWarning($"[Config] {key} 값이 너무 큽니다({value} > {maxAllowed}). {maxAllowed} 로 제한합니다.");
                return maxAllowed;
            }

            return value;
        }

        // 배율이 0 이하면 노트가 멈추거나 뒤집혀 날아간다. 뒤집힌 범위도 여기서 바로잡는다.
        private static void NormalizeSpeedChaosRange(Settings settings)
        {
            const float MinAllowed = 0.05f;
            const float MaxAllowed = 100f;

            if (settings.NoteSpeedChaosMin < MinAllowed || settings.NoteSpeedChaosMax < MinAllowed)
            {
                LogWarning($"[Config] NoteSpeedChaos 배율은 {MinAllowed} 이상이어야 합니다. 값을 올려서 씁니다.");
                settings.NoteSpeedChaosMin = Math.Max(MinAllowed, settings.NoteSpeedChaosMin);
                settings.NoteSpeedChaosMax = Math.Max(MinAllowed, settings.NoteSpeedChaosMax);
            }

            if (settings.NoteSpeedChaosMin > MaxAllowed || settings.NoteSpeedChaosMax > MaxAllowed)
            {
                LogWarning($"[Config] NoteSpeedChaos 배율은 {MaxAllowed} 이하여야 합니다. 값을 내려서 씁니다.");
                settings.NoteSpeedChaosMin = Math.Min(MaxAllowed, settings.NoteSpeedChaosMin);
                settings.NoteSpeedChaosMax = Math.Min(MaxAllowed, settings.NoteSpeedChaosMax);
            }

            if (settings.NoteSpeedChaosMin > settings.NoteSpeedChaosMax)
            {
                LogWarning("[Config] NoteSpeedChaosMin이 Max보다 큽니다. 두 값을 바꿔서 씁니다.");
                (settings.NoteSpeedChaosMin, settings.NoteSpeedChaosMax) = (settings.NoteSpeedChaosMax, settings.NoteSpeedChaosMin);
            }
        }

        internal sealed class Settings
        {
            public bool AutoPlay;
            public bool AllPerfect;
            public bool AllPerfectCustomOnly;
            public bool UnlockAll;
            public bool NoteSway;
            public float NoteSwayAmplitude;
            public float NoteSwaySpeed;
            public bool NoteSwayDamping;
            public float NoteSwayDampingTime;
            public bool NoteSpeedChaos;
            public float NoteSpeedChaosMin;
            public float NoteSpeedChaosMax;
            public bool NoteSpeedChaosPerLane;
            public bool VerboseInvocationLogging;
            public bool FocusedHarmonyInvocationLogging;
            public bool RuntimeProbeLogging;
            public bool TrackSelectorVerboseLogging;
            public int BgmCacheMaxEntries;
            public int JacketCacheMaxEntries;
            public bool BgaEnabled;
            public bool SmokeTest;
        }

        private sealed class ConfigEntry
        {
            public ConfigEntry(string key, string defaultValue, params string[] comments)
            {
                Key = key;
                NormalizedKey = NormalizeKey(key);
                DefaultValue = defaultValue;
                Comments = comments;
            }

            public string Key { get; }
            public string NormalizedKey { get; }
            public string DefaultValue { get; }
            public string[] Comments { get; }

            // 앞 항목의 설명이 이 항목까지 설명하는 경우(Min/Max 짝) 빈 줄 없이 붙여 쓴다.
            public bool GroupWithPrevious { get; init; }

            public void AppendTo(StringBuilder builder)
            {
                foreach (string comment in Comments)
                {
                    builder.Append("# ").Append(comment).Append('\n');
                }

                builder.Append(Key).Append('=').Append(DefaultValue).Append('\n');
            }
        }
    }
}
