using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    // hwa/info.txt 파서. 게임/리플렉션 의존성 없는 순수 텍스트 파싱.
    // 형식: 한 줄에 "키 : 값" 또는 "키 = 값". 곡 제목/아티스트/난이도(cosmic,stellar,void)를 인식한다.
    internal sealed class CustomTrackInfo
    {
        private static readonly char[] InfoSeparators = { ':', '=', '：', '＝' };

        private static readonly HashSet<string> TitleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "곡 제목", "곡제목", "제목", "title", "name", "曲名", "歌曲名称", "歌名", "标题", "標題", "曲目", "タイトル",
        };

        private static readonly HashSet<string> ArtistKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "아티스트", "artist", "composer", "작곡", "艺术家", "藝術家", "作曲", "曲师", "曲師", "曲目作者", "作者", "アーティスト",
        };

        private static readonly HashSet<string> BgaKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bga", "video", "movie", "cinema", "시네마", "배경영상", "영상", "背景视频", "视频", "影片",
        };

        private static readonly Dictionary<string, string> LevelKeyMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "cosmic", "cosmic" },
            { "코스믹", "cosmic" },
            { "宇宙", "cosmic" },
            { "星空", "cosmic" },
            { "stellar", "stellar" },
            { "스텔라", "stellar" },
            { "恒星", "stellar" },
            { "恆星", "stellar" },
            { "void", "void" },
            { "보이드", "void" },
            { "虚空", "void" },
            { "虛空", "void" },
        };

        private readonly Dictionary<string, string> _levels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string? Title { get; private set; }
        public string? Artist { get; private set; }
        public string? Bga { get; private set; }
        public IReadOnlyDictionary<string, string> Levels => _levels;

        public static CustomTrackInfo? TryParse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || SafeTextReader.IsTooLarge(filePath))
            {
                return null;
            }

            var info = new CustomTrackInfo();
            foreach (string rawLine in SafeTextReader.EnumerateLines(filePath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int sepIndex = line.IndexOfAny(InfoSeparators);
                if (sepIndex <= 0 || sepIndex >= line.Length - 1)
                {
                    continue;
                }

                string key = line.Substring(0, sepIndex).Trim();
                // 제목 = "곡" 처럼 따옴표로 감싼 값도 config.txt와 같은 규칙으로 벗긴다.
                string value = CustomConfig.StripSurroundingQuotes(line.Substring(sepIndex + 1).Trim());
                if (value.Length == 0)
                {
                    continue;
                }

                if (TitleKeys.Contains(key))
                {
                    info.Title = value;
                }
                else if (ArtistKeys.Contains(key))
                {
                    info.Artist = value;
                }
                else if (BgaKeys.Contains(key))
                {
                    info.Bga = value;
                }
                else if (LevelKeyMap.TryGetValue(key, out string? canonicalLevel))
                {
                    info._levels[canonicalLevel] = value;
                }
            }

            return info;
        }
    }
}
