using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    // hwa 폴더를 훑어 앨범(=커스텀 곡) 목록을 만든다. 결과는 캐시한다 — 트랙 주입, 자켓/BGM 서빙,
    // 난이도 표시 등 여러 훅이 매번 호출하므로 파일 IO를 반복하지 않는다.
    internal static class CustomAlbumRegistry
    {
        private static readonly object ScanLock = new object();
        private static List<CustomAlbum>? _albums;

        public static string RootPath => Path.Combine(HookHealth.ResolveGameDirectory(), "hwa");

        public static IReadOnlyList<CustomAlbum> GetAlbums()
        {
            lock (ScanLock)
            {
                if (_albums is not null)
                {
                    return _albums;
                }

                List<CustomAlbum> scanned = Scan(out bool cacheResult);
                if (cacheResult)
                {
                    _albums = scanned;
                }

                return scanned;
            }
        }

        private static List<CustomAlbum> Scan(out bool cacheResult)
        {
            var result = new List<CustomAlbum>();
            string root = RootPath;
            cacheResult = true;

            if (!Directory.Exists(root))
            {
                MelonLogger.Warning($"[Album] hwa 폴더가 없습니다: {root}");
                cacheResult = false;
                return result;
            }

            ScanAlbumDirectories(root, result, ref cacheResult);

            // 곡으로 인정된 하위 폴더가 하나도 없으면 예전 방식(hwa 바로 아래에 파일을 두는 구성)으로 간주한다.
            if (result.Count == 0)
            {
                CustomAlbum? legacy = TryLoadAlbum(root);
                if (legacy is not null && legacy.IsPlayable)
                {
                    MelonLogger.Msg("[Album] 하위 폴더가 없어 hwa 루트를 앨범 하나로 사용합니다.");
                    result.Add(legacy);
                }
            }

            LogScannedAlbums(result);
            return result;
        }

        private static void ScanAlbumDirectories(string root, List<CustomAlbum> result, ref bool cacheResult)
        {
            string[] directories;
            try
            {
                directories = Directory.GetDirectories(root);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Album] hwa 하위 폴더 스캔 실패: {ex.GetType().Name}: {ex.Message}");
                cacheResult = false;
                return;
            }

            // 예외는 폴더마다 따로 잡는다. 한 폴더의 info.txt를 못 읽었다고 그 뒤 앨범까지 전부 빠지면 안 된다.
            Array.Sort(directories, StringComparer.OrdinalIgnoreCase);
            foreach (string dir in directories)
            {
                // 맥에서 만든 zip 부속 폴더(__MACOSX, ._*)와 Windows 예약 장치 이름은 건너뛴다.
                string dirName = Path.GetFileName(dir);
                if (dirName.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)
                    || dirName.StartsWith("._", StringComparison.Ordinal)
                    || FileStampPathLogic.IsWindowsReservedDeviceName(dirName))
                {
                    continue;
                }

                CustomAlbum? album = TryLoadAlbum(dir);
                if (album is null)
                {
                    continue;
                }

                if (!album.IsPlayable)
                {
                    MelonLogger.Warning($"[Album] 건너뜀(차트/음원 없음): {album.Name}");
                    continue;
                }

                result.Add(album);
            }
        }

        private static void LogScannedAlbums(List<CustomAlbum> albums)
        {
            foreach (CustomAlbum album in albums)
            {
                foreach (string warning in album.Warnings)
                {
                    MelonLogger.Warning($"[Album][{album.Name}] {warning}");
                }

                string levelBms = album.LevelBmsPaths.Count == 0
                    ? string.Empty
                    : FormatKeyValueSummary(" levelBms=", album.LevelBmsPaths, ':', describeValue: true);

                string levels = album.Info is null || album.Info.Levels.Count == 0
                    ? "<none>"
                    : FormatKeyValueSummary(string.Empty, album.Info.Levels, '=', describeValue: false);

                MelonLogger.Msg($"[Album] {album.Name}: title={album.DisplayName} artist={album.Artist} "
                    + $"bms={Describe(album.BmsPath)}{levelBms} music={Describe(album.MusicPath)} jacket={Describe(album.JacketPath)} "
                    + $"levels={levels}");
            }

            MelonLogger.Msg($"[Album] 총 {albums.Count}개 앨범을 찾았습니다.");
        }

        private static string FormatKeyValueSummary(
            string prefix,
            IReadOnlyDictionary<string, string> entries,
            char separator,
            bool describeValue)
        {
            var sb = new StringBuilder(prefix);
            bool first = true;
            foreach (KeyValuePair<string, string> kvp in entries)
            {
                if (!first)
                {
                    sb.Append('/');
                }

                first = false;
                sb.Append(kvp.Key);
                sb.Append(separator);
                sb.Append(describeValue ? Describe(kvp.Value) : kvp.Value);
            }

            return sb.ToString();
        }

        private static CustomAlbum? TryLoadAlbum(string directoryPath)
        {
            try
            {
                return CustomAlbum.TryLoad(directoryPath);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Album] 건너뜀(폴더 읽기 실패): {directoryPath}: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        private static string Describe(string? path) => path is null ? "<none>" : Path.GetFileName(path);
    }
}
