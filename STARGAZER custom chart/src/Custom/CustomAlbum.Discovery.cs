using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    internal sealed partial class CustomAlbum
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

        private static string? ResolveBgaPath(string directoryPath, Dictionary<string, string> byName, string? infoBga)
        {
            if (!string.IsNullOrWhiteSpace(infoBga))
            {
                string candidate = infoBga.Trim();
                if (!Path.IsPathRooted(candidate) && !FileStampPathLogic.HasDisallowedRelativePathSegment(candidate))
                {
                    try
                    {
                        string combined = Path.GetFullPath(Path.Combine(directoryPath, candidate));
                        string dirPrefix = Path.TrimEndingDirectorySeparator(directoryPath) + Path.DirectorySeparatorChar;
                        if (combined.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase)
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
            var levelCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in sortedFiles)
            {
                if (ChartExtensionRank(file) < 0)
                {
                    continue;
                }

                string? level = MatchLevelFromStem(Path.GetFileNameWithoutExtension(file));
                if (level is null)
                {
                    generalBms.Add(file);
                    continue;
                }

                levelCounts[level] = levelCounts.GetValueOrDefault(level) + 1;
                if (!_levelBmsPaths.TryGetValue(level, out string? current) || IsBetterLevelChart(file, current, level))
                {
                    _levelBmsPaths[level] = file;
                }
            }

            foreach (var (level, count) in levelCounts)
            {
                if (count > 1)
                {
                    _warnings.Add($"{level} 난이도 차트 파일이 {count}개 발견되어 '{Path.GetFileName(_levelBmsPaths[level])}' 를 사용합니다.");
                }
            }

            string? generalChart = generalBms.Count > 0 ? PickPreferredChart(generalBms) : null;
            if (generalBms.Count > 1)
            {
                _warnings.Add($"기본 차트(.bms/.bme/.bml) 파일이 {generalBms.Count}개 발견되어 '{Path.GetFileName(generalChart)}' 를 사용합니다.");
            }

            // 기본 차트가 없으면 어려운 난이도부터 대신 쓴다.
            BmsPath = generalChart
                ?? _levelBmsPaths.GetValueOrDefault("stellar")
                ?? _levelBmsPaths.GetValueOrDefault("cosmic")
                ?? _levelBmsPaths.GetValueOrDefault("void");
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
