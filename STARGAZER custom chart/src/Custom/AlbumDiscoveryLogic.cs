using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// 커스텀 앨범 폴더의 파일명·확장자 기반 탐색 규칙을 담당하는 순수 로직(파일 I/O·Unity 의존성 없음).
    /// </summary>
    internal static class AlbumDiscoveryLogic
    {
        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg" };
        private static readonly string[] CanonicalLevels = { "cosmic", "stellar", "void" };

        // 차트 확장자 순위(낮을수록 우선). .bme(7/9키 확장)·.bml(롱노트)는 .bms와 같은 문법이고, 7키 채널 18/19는
        // BmsChart.NormalizeToCoreChannel이 이미 4레인으로 접는다. BMS 패키지에는 .bme만 든 경우가 흔해 예전엔
        // 차트를 못 찾고 음원만 있는 곡으로 잡혔다. 같은 곡이 여러 확장자로 있으면 .bms를 우선한다.
        // (.pms는 팝픈 9키라 채널 배치가 달라 넣지 않는다.)
        internal static int ChartExtensionRank(string file)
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
        internal static bool IsBetterLevelChart(string candidate, string current, string level)
        {
            bool candidateExact = string.Equals(Path.GetFileNameWithoutExtension(candidate).Trim(), level, StringComparison.OrdinalIgnoreCase);
            bool currentExact = string.Equals(Path.GetFileNameWithoutExtension(current).Trim(), level, StringComparison.OrdinalIgnoreCase);
            if (candidateExact != currentExact)
            {
                return candidateExact;
            }

            return ChartExtensionRank(candidate) < ChartExtensionRank(current);
        }

        internal static string PickPreferredChart(IReadOnlyList<string> sortedCharts)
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

        internal static string? MatchLevelFromStem(string stem)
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

        internal static bool IsImageExtension(string ext)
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
