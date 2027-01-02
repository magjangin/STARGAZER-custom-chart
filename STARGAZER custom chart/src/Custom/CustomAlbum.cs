using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    // hwa 아래 폴더 하나 = 커스텀 곡 하나("앨범"). 폴더 안의 파일을 역할별로 찾아 들고 있는다.
    // 게임/리플렉션 의존성 없는 순수 파일 조회라 단독으로 검증 가능하다.
    internal sealed partial class CustomAlbum
    {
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
            string[]? files = ListUsableFiles(directoryPath);
            if (files is null)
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

            album.WarnAboutUnusableFiles(infoPath);
            album.LoadBmsHeaderFallback();

            return album;
        }

        /// <summary>폴더의 파일을 이름순으로. macOS 부속 파일(._이름)과 Windows 예약 장치 이름(CON/NUL/COM1 등)은 진짜 파일 대신 골라지지 않게 뺀다.</summary>
        private static string[]? ListUsableFiles(string directoryPath)
        {
            try
            {
                string[] files = Array.FindAll(Directory.GetFiles(directoryPath), static f =>
                {
                    string name = Path.GetFileName(f);
                    return !name.StartsWith("._", StringComparison.Ordinal)
                        && !FileStampPathLogic.IsWindowsReservedDeviceName(name);
                });
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                return files;
            }
            catch
            {
                return null;
            }
        }

        private void WarnAboutUnusableFiles(string? infoPath)
        {
            var warnedLargePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            WarnIfTooLarge(BmsPath, "BMS", warnedLargePaths);
            foreach (string levelBms in _levelBmsPaths.Values)
            {
                WarnIfTooLarge(levelBms, "BMS", warnedLargePaths);
            }
            WarnIfTooLarge(infoPath, "info", warnedLargePaths);

            var sniffedAudioPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            WarnIfUnplayableAudio(MusicPath, "음원", sniffedAudioPaths);
            WarnIfUnplayableAudio(PreviewPath, "프리뷰", sniffedAudioPaths);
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
                SniffedAudioFormat sniffed = AudioFormatLogic.SniffFile(path);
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
    }
}
