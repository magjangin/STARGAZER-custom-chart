using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    // hwa 아래 폴더 하나 = 커스텀 곡 하나("앨범"). 폴더 안의 파일을 역할별로 찾아 들고 있는다.
    // 게임/리플렉션 의존성 없는 순수 파일 조회라 단독으로 검증 가능하다.
    internal sealed class CustomAlbum
    {
        private static readonly string[] JacketNameCandidates =
        {
            "jacket.png", "jacket.jpg", "jacket.jpeg",
            "cover.png", "cover.jpg", "cover.jpeg",
            "thumbnail.png", "thumbnail.jpg", "thumbnail.jpeg",
            "illust.png", "illust.jpg", "illust.jpeg",
            "illustration.png", "illustration.jpg", "illustration.jpeg",
            "자켓.png", "자켓.jpg", "자켓.jpeg",
            "커버.png", "커버.jpg", "커버.jpeg",
            "썸네일.png", "썸네일.jpg", "썸네일.jpeg",
            "일러스트.png", "일러스트.jpg", "일러스트.jpeg",
            "封面.png", "封面.jpg", "封面.jpeg",
            "封套.png", "封套.jpg", "封套.jpeg",
            "曲绘.png", "曲绘.jpg", "曲绘.jpeg",
            "插图.png", "插图.jpg", "插图.jpeg",
        };

        private static readonly string[] MusicNameCandidates =
        {
            "music.ogg", "music.mp3", "music.wav",
            "bgm.ogg", "bgm.mp3", "bgm.wav",
            "audio.ogg", "audio.mp3", "audio.wav",
            "song.ogg", "song.mp3", "song.wav",
            "track.ogg", "track.mp3", "track.wav",
            "음원.ogg", "음원.mp3", "음원.wav",
            "음악.ogg", "음악.mp3", "음악.wav",
            "音乐.ogg", "音乐.mp3", "音乐.wav",
        };

        private static readonly string[] PreviewNameCandidates =
        {
            "music_preview.ogg", "music_preview.mp3", "music_preview.wav",
            "preview.ogg", "preview.mp3", "preview.wav",
            "bgm_preview.ogg", "bgm_preview.mp3", "bgm_preview.wav",
            "미리듣기.ogg", "미리듣기.mp3", "미리듣기.wav",
            "프리뷰.ogg", "프리뷰.mp3", "프리뷰.wav",
            "试听.ogg", "试听.mp3", "试听.wav",
        };

        private static readonly HashSet<string> PreviewNameCandidateSet =
            new HashSet<string>(PreviewNameCandidates, StringComparer.OrdinalIgnoreCase);

        private static readonly string[] BgaNameCandidates =
        {
            "bga.mp4", "bga.webm",
            "bg.mp4", "bg.webm",
            "video.mp4", "video.webm",
            "movie.mp4", "movie.webm",
            "cinema.mp4", "cinema.webm",
            "시네마.mp4", "시네마.webm",
            "영상.mp4", "영상.webm",
            "背景.mp4", "背景.webm",
            "视频.mp4", "视频.webm",
        };

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg" };

        private static readonly HashSet<string> NonInfoTxtNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "readme.txt", "license.txt", "changelog.txt", "credits.txt",
        };

        private static readonly HashSet<string> NonJacketImageStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bg", "background", "bga", "stage", "banner", "wall", "wallpaper",
        };

        private static readonly string[] CanonicalLevels = { "cosmic", "stellar", "void" };

        private readonly Dictionary<string, string> _levelBmsPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _warnings = new List<string>();

        private CustomAlbum(string directoryPath)
        {
            DirectoryPath = directoryPath;
            Name = new DirectoryInfo(directoryPath).Name;
        }

        public string DirectoryPath { get; }
        public string Name { get; }
        public CustomTrackInfo? Info { get; private set; }
        public string? BmsPath { get; private set; }
        public IReadOnlyDictionary<string, string> LevelBmsPaths => _levelBmsPaths;
        public string? MusicPath { get; private set; }
        public string? PreviewPath { get; private set; }
        public string? JacketPath { get; private set; }
        public string? BgaPath { get; private set; }
        public IReadOnlyList<string> Warnings => _warnings;

        // info.txt 없이 BMS 파일만 넣어도 곡이 제대로 보이도록 BMS 헤더의 #TITLE/#ARTIST를 폴백으로 쓴다.
        public string? BmsTitle { get; private set; }
        public string? BmsArtist { get; private set; }

        // 표시명 우선순위: info.txt 제목 → BMS #TITLE → 폴더 이름.
        public string DisplayName =>
            !string.IsNullOrEmpty(Info?.Title) ? Info!.Title!
            : !string.IsNullOrEmpty(BmsTitle) ? BmsTitle!
            : TextNormalizer.Compose(Name); // 맥에서 압축한 폴더는 이름의 한글이 자모로 풀려 있다. 식별자(Name)는 바꾸지 않는다.

        // 아티스트 우선순위: info.txt → BMS #ARTIST → 기본값.
        public string Artist =>
            !string.IsNullOrEmpty(Info?.Artist) ? Info!.Artist!
            : !string.IsNullOrEmpty(BmsArtist) ? BmsArtist!
            : DefaultArtist;

        internal const string DefaultArtist = "화영왕";

        // 곡으로 인정하는 최소 조건: 차트나 음원 중 하나는 있어야 한다.
        public bool IsPlayable => BmsPath is not null || _levelBmsPaths.Count > 0 || MusicPath is not null;

        public string? GetBmsPath(string? levelKey)
        {
            if (!string.IsNullOrWhiteSpace(levelKey)
                && _levelBmsPaths.TryGetValue(levelKey.Trim(), out string? levelPath))
            {
                return levelPath;
            }

            return BmsPath;
        }

        public static CustomAlbum? TryLoad(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                return null;
            }

            // 경로를 여기서 한 번 절대 경로로 정규화해 둔다. 자켓·BGM 서빙 훅(곡 선택 커서 이동마다 호출)은
            // 이 경로를 캐시 키로 그대로 쓰므로 호출마다 Path.GetFullPath를 다시 하지 않는다.
            try
            {
                directoryPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directoryPath));
            }
            catch
            {
                return null;
            }

            var album = new CustomAlbum(directoryPath);
            string[] files;
            try
            {
                // macOS 부속 파일(._이름)과 Windows 예약 장치 이름(CON/NUL/COM1 등)은 진짜 파일 대신 골라지지 않게 제외한다.
                files = Array.FindAll(Directory.GetFiles(directoryPath), static f =>
                {
                    string name = Path.GetFileName(f);
                    return !name.StartsWith("._", StringComparison.Ordinal)
                        && !FileStampPathLogic.IsWindowsReservedDeviceName(name);
                });
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return null;
            }

            var byName = new Dictionary<string, string>(files.Length, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                byName.TryAdd(Path.GetFileName(file), file);
            }

            album.ResolveBmsPaths(files);

            // 음원은 MusicNameCandidates 후보를 우선하고, 없으면 .ogg/.mp3 중 가장 큰 파일을 쓴다.
            // BMS 패키지는 키음을 *.wav뿐 아니라 *.ogg로도 넣는 경우가 많아, 이름순 첫 파일을 고르면 짧은 키음이 곡 음원이 된다.
            album.MusicPath = FindFirstCandidate(byName, MusicNameCandidates)
                ?? album.FindLargestAudio(files, ".ogg")
                ?? album.FindLargestAudio(files, ".mp3");

            album.PreviewPath = FindFirstCandidate(byName, PreviewNameCandidates) ?? album.MusicPath;
            album.JacketPath = album.FindJacket(files, byName);

            string? infoPath = album.ResolveInfoPath(files, byName);
            album.Info = infoPath is null ? null : CustomTrackInfo.TryParse(infoPath);
            album.BgaPath = ResolveBgaPath(directoryPath, byName, album.Info?.Bga);

            var warnedLargePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            album.WarnIfTooLarge(album.BmsPath, "BMS", warnedLargePaths);
            foreach (string levelBms in album._levelBmsPaths.Values)
            {
                album.WarnIfTooLarge(levelBms, "BMS", warnedLargePaths);
            }
            album.WarnIfTooLarge(infoPath, "info", warnedLargePaths);

            var sniffedAudioPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            album.WarnIfUnplayableAudio(album.MusicPath, "음원", sniffedAudioPaths);
            album.WarnIfUnplayableAudio(album.PreviewPath, "프리뷰", sniffedAudioPaths);

            album.LoadBmsHeaderFallback();

            return album;
        }

        private static string? ResolveBgaPath(string directoryPath, Dictionary<string, string> byName, string? infoBga)
        {
            if (!string.IsNullOrWhiteSpace(infoBga))
            {
                string candidate = infoBga.Trim();
                if (!Path.IsPathRooted(candidate))
                {
                    try
                    {
                        string combined = Path.GetFullPath(Path.Combine(directoryPath, candidate));
                        string dirPrefix = Path.TrimEndingDirectorySeparator(directoryPath) + Path.DirectorySeparatorChar;
                        if (combined.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase)
                            && !FileStampPathLogic.IsWindowsReservedDeviceName(Path.GetFileName(combined))
                            && IsNonEmptyFile(combined))
                        {
                            return combined;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return FindFirstCandidate(byName, BgaNameCandidates);
        }

        private void WarnIfTooLarge(string? path, string label, HashSet<string> warnedPaths)
        {
            if (path is not null && warnedPaths.Add(path) && SafeTextReader.IsTooLarge(path))
            {
                _warnings.Add($"{label} 파일 '{Path.GetFileName(path)}' 이(가) {SafeTextReader.MaxTextFileBytes / (1024 * 1024)}MB 상한을 넘어 읽지 않습니다.");
            }
        }

        // 시작 시 [Album] 로그에서 바로 알 수 있게, Unity가 재생하지 못하는 음원(Ogg Opus·FLAC)과 재생이 보장되지 않는
        // 음원(확장자만 바꾼 AAC/M4A)을 미리 경고한다. 예전에는 곡을 고르거나 플레이할 때 [CustomBgm] 오류로만 드러났다(v1.2.32).
        // 파일 머리 512바이트만 읽는다.
        private void WarnIfUnplayableAudio(string? path, string label, HashSet<string> sniffedPaths)
        {
            if (path is null || !sniffedPaths.Add(path))
            {
                return;
            }

            try
            {
                Span<byte> head = stackalloc byte[AudioFormatLogic.SniffLength];
                int read;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    read = stream.Read(head);
                }

                SniffedAudioFormat sniffed = AudioFormatLogic.Sniff(head.Slice(0, read));
                string? reason = AudioFormatLogic.DescribeUnsupported(sniffed) ?? AudioFormatLogic.DescribeUncertain(sniffed);
                if (reason is not null)
                {
                    _warnings.Add($"{label} 파일 '{Path.GetFileName(path)}': {reason}");
                }
            }
            catch
            {
                // 보조 진단이라 읽기 실패는 무시한다(실제 로드 때 [CustomBgm]이 다시 판단한다).
            }
        }

        // info.txt에 제목/아티스트가 모두 있으면 BMS를 열 필요가 없다. 하나라도 비어 있을 때만 헤더를 읽는다.
        private void LoadBmsHeaderFallback()
        {
            if (!string.IsNullOrEmpty(Info?.Title) && !string.IsNullOrEmpty(Info?.Artist))
            {
                return;
            }

            string? bms = BmsPath;
            if (bms is null)
            {
                foreach (string value in _levelBmsPaths.Values)
                {
                    bms = value;
                    break;
                }
            }
            if (bms is null)
            {
                return;
            }

            try
            {
                (BmsTitle, BmsArtist) = BmsChart.ReadHeaderMetadata(bms);
            }
            catch
            {
                // 보조 메타데이터라 실패해도 폴더 이름/기본값으로 계속 간다.
            }
        }

        // 차트 확장자 순위(낮을수록 우선). .bme(7/9키 확장)·.bml(롱노트)는 .bms와 같은 문법이고, 7키 채널 18/19는
        // BmsChart.NormalizeToCoreChannel이 이미 4레인으로 접는다. BMS 패키지에는 .bme만 든 경우가 흔해 예전엔
        // 차트를 못 찾고 음원만 있는 곡으로 잡혔다. 같은 곡이 여러 확장자로 있으면 .bms를 우선한다.
        // (.pms는 팝픈 9키라 채널 배치가 달라 넣지 않는다.)
        private static int ChartExtensionRank(string file)
        {
            string ext = Path.GetExtension(file);
            if (string.Equals(ext, ".bms", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (string.Equals(ext, ".bme", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            if (string.Equals(ext, ".bml", StringComparison.OrdinalIgnoreCase))
            {
                return 2;
            }

            return -1;
        }

        // 같은 난이도 후보끼리: 정확히 "cosmic.bms" 형태가 접미사("*_cosmic.bms")보다, 그다음 .bms가 .bme/.bml보다 우선한다.
        // 둘 다 같으면 먼저 본 파일(이름순)을 유지한다.
        private static bool IsBetterLevelChart(string candidate, string current, string level)
        {
            bool candidateExact = string.Equals(Path.GetFileNameWithoutExtension(candidate).Trim(), level, StringComparison.OrdinalIgnoreCase);
            bool currentExact = string.Equals(Path.GetFileNameWithoutExtension(current).Trim(), level, StringComparison.OrdinalIgnoreCase);
            if (candidateExact != currentExact)
            {
                return candidateExact;
            }

            return ChartExtensionRank(candidate) < ChartExtensionRank(current);
        }

        private static string PickPreferredChart(List<string> sortedCharts)
        {
            string best = sortedCharts[0];
            for (int i = 1; i < sortedCharts.Count; i++)
            {
                if (ChartExtensionRank(sortedCharts[i]) < ChartExtensionRank(best))
                {
                    best = sortedCharts[i];
                }
            }

            return best;
        }

        private void ResolveBmsPaths(string[] sortedFiles)
        {
            var generalBms = new List<string>();
            var levelCandidates = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sortedFiles.Length; i++)
            {
                string file = sortedFiles[i];
                if (ChartExtensionRank(file) < 0)
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(file);
                string? matchedLevel = MatchLevelFromStem(stem);
                if (matchedLevel is not null)
                {
                    if (!levelCandidates.TryGetValue(matchedLevel, out var candidates))
                    {
                        candidates = new List<string>();
                        levelCandidates[matchedLevel] = candidates;
                    }
                    candidates.Add(file);

                    if (!_levelBmsPaths.TryGetValue(matchedLevel, out string? current)
                        || IsBetterLevelChart(file, current, matchedLevel))
                    {
                        _levelBmsPaths[matchedLevel] = file;
                    }
                }
                else
                {
                    generalBms.Add(file);
                }
            }

            foreach (var pair in levelCandidates)
            {
                if (pair.Value.Count > 1)
                {
                    _warnings.Add($"{pair.Key} 난이도 차트 파일이 {pair.Value.Count}개 발견되어 '{Path.GetFileName(_levelBmsPaths[pair.Key])}' 를 사용합니다.");
                }
            }

            string? generalChart = generalBms.Count > 0 ? PickPreferredChart(generalBms) : null;
            if (generalBms.Count > 1)
            {
                _warnings.Add($"기본 차트(.bms/.bme/.bml) 파일이 {generalBms.Count}개 발견되어 '{Path.GetFileName(generalChart)}' 를 사용합니다.");
            }

            BmsPath = generalChart is not null
                ? generalChart
                : (_levelBmsPaths.TryGetValue("stellar", out string? stellar) ? stellar
                    : _levelBmsPaths.TryGetValue("cosmic", out string? cosmic) ? cosmic
                    : _levelBmsPaths.TryGetValue("void", out string? @void) ? @void
                    : null);
        }

        private static string? MatchLevelFromStem(string stem)
        {
            // "cosmic", "song_cosmic", "song-cosmic", "song cosmic", "song (cosmic)", "song [cosmic]" 를 모두 인정한다.
            string trimmed = stem.Trim();
            foreach (string level in CanonicalLevels)
            {
                if (string.Equals(trimmed, level, StringComparison.OrdinalIgnoreCase)
                    || trimmed.EndsWith("_" + level, StringComparison.OrdinalIgnoreCase)
                    || trimmed.EndsWith("-" + level, StringComparison.OrdinalIgnoreCase)
                    || trimmed.EndsWith(" " + level, StringComparison.OrdinalIgnoreCase)
                    || trimmed.EndsWith("(" + level + ")", StringComparison.OrdinalIgnoreCase)
                    || trimmed.EndsWith("[" + level + "]", StringComparison.OrdinalIgnoreCase))
                {
                    return level;
                }
            }

            return null;
        }

        private string? ResolveInfoPath(string[] sortedFiles, Dictionary<string, string> byName)
        {
            string? explicitInfo = FirstNamed(byName, "info.txt");
            if (explicitInfo is not null)
            {
                return explicitInfo;
            }

            string? firstTxt = null;
            int txtCount = 0;
            for (int i = 0; i < sortedFiles.Length; i++)
            {
                string f = sortedFiles[i];
                if (!string.Equals(Path.GetExtension(f), ".txt", StringComparison.OrdinalIgnoreCase)
                    || NonInfoTxtNames.Contains(Path.GetFileName(f)))
                {
                    continue;
                }
                firstTxt ??= f;
                txtCount++;
            }

            if (firstTxt is null)
            {
                return null;
            }

            if (txtCount > 1)
            {
                _warnings.Add($"info.txt 없이 .txt 파일이 {txtCount}개 있어 '{Path.GetFileName(firstTxt)}' 를 사용합니다.");
            }

            return firstTxt;
        }

        private static string? FindFirstCandidate(Dictionary<string, string> byName, string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                if (byName.TryGetValue(candidate, out string? hit) && IsNonEmptyFile(hit))
                {
                    return hit;
                }
            }
            return null;
        }

        private static bool IsNonEmptyFile(string path)
        {
            try
            {
                return new FileInfo(path).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static string? FirstNamed(Dictionary<string, string> byName, string fileName)
        {
            return byName.TryGetValue(fileName, out string? hit) ? hit : null;
        }

        private string? FindLargestAudio(string[] sortedFiles, string extension)
        {
            string? best = null;
            long bestLength = -1;
            int count = 0;
            foreach (string file in sortedFiles)
            {
                if (!string.Equals(Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase)
                    || PreviewNameCandidateSet.Contains(Path.GetFileName(file)))
                {
                    continue;
                }

                count++;
                long length;
                try
                {
                    length = new FileInfo(file).Length;
                }
                catch
                {
                    continue;
                }

                if (length <= 0)
                {
                    continue;
                }

                // 크기가 같으면 이름순으로 앞선 파일(sortedFiles 순서)을 유지한다.
                if (length > bestLength)
                {
                    bestLength = length;
                    best = file;
                }
            }

            if (count > 1 && best is not null)
            {
                _warnings.Add($"music 파일 없이 {extension} 파일이 {count}개 있어 가장 큰 '{Path.GetFileName(best)}' 를 곡 음원으로 사용합니다(music{extension}로 이름을 바꾸면 확실합니다).");
            }

            return best;
        }

        private string? FindJacket(string[] sortedFiles, Dictionary<string, string> byName)
        {
            string? candidateHit = FindFirstCandidate(byName, JacketNameCandidates);
            if (candidateHit is not null)
            {
                return candidateHit;
            }

            string? firstImage = null;
            string? firstPreferred = null;
            int imageCount = 0;
            for (int i = 0; i < sortedFiles.Length; i++)
            {
                string f = sortedFiles[i];
                if (!IsImageExtension(Path.GetExtension(f)) || !IsNonEmptyFile(f))
                {
                    continue;
                }
                firstImage ??= f;
                if (firstPreferred is null && !NonJacketImageStems.Contains(Path.GetFileNameWithoutExtension(f)))
                {
                    firstPreferred = f;
                }
                imageCount++;
            }

            if (firstImage is null)
            {
                return null;
            }

            string selected = firstPreferred ?? firstImage;
            if (imageCount > 1)
            {
                _warnings.Add($"자켓 후보 이미지가 {imageCount}개 있어 '{Path.GetFileName(selected)}' 를 자켓으로 사용합니다.");
            }

            return selected;
        }

        private static bool IsImageExtension(string ext)
        {
            for (int i = 0; i < ImageExtensions.Length; i++)
            {
                if (string.Equals(ImageExtensions[i], ext, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
