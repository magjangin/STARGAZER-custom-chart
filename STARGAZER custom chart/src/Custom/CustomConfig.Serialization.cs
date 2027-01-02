using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace STARGAZER_custom_chart
{
    internal static partial class CustomConfig
    {
        private static string BuildDefaultContents()
        {
            var builder = new StringBuilder();
            builder.Append(HeaderText);
            AppendEntries(builder, Entries);
            return builder.ToString();
        }

        // 항목 사이에 빈 줄을 넣되, 앞 항목과 설명을 공유하는 항목(Min/Max 짝)은 붙여 쓴다.
        private static void AppendEntries(StringBuilder builder, IReadOnlyList<ConfigEntry> entries)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                ConfigEntry entry = entries[i];
                if (i == 0 || !entry.GroupWithPrevious)
                {
                    builder.Append('\n');
                }

                entry.AppendTo(builder);
            }
        }

        // 오타 난 키(예: "AllPerfet")는 조용히 무시되고 AppendMissingEntries가 기본값 줄을 따로 덧붙여,
        // 사용자는 켰다고 생각하는데 기본값으로 도는 상태가 된다. 모르는 키를 가까운 키 제안과 함께 알린다.
        // 예전 버전이 만들던 설정. 사용자 파일에 남아 있어도 오타가 아니므로 경고 대신 안내만 한다.
        private static readonly HashSet<string> RetiredKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "EnableNoiseSuppression", // BmsChart의 미사용 노이즈 억제 옵션(2026-11 제거)
        };

        private static void WarnUnknownKeys(IEnumerable<string> keys)
        {
            foreach (string key in keys)
            {
                if (RetiredKeys.Contains(key))
                {
                    LogInfo($"[Config] '{key}' 은(는) 더 이상 쓰지 않는 설정입니다(무시됨, 지워도 됩니다).");
                }
            }

            foreach ((string key, string? suggestion) in FindUnknownKeys(keys))
            {
                LogWarning(suggestion is null
                    ? $"[Config] 알 수 없는 설정 '{key}' 은(는) 무시합니다."
                    : $"[Config] 알 수 없는 설정 '{key}' 은(는) 무시합니다 — '{suggestion}' 의 오타인지 확인하세요.");
            }
        }

        // 순수 로직(xUnit 대상). 키 비교는 대소문자를 무시하고(ParseFile과 동일), 제안은 밑줄/공백/하이픈을 뺀
        // 소문자 이름의 편집 거리 2 이하인 알려진 키 중 가장 가까운 것.
        internal static List<(string Key, string? Suggestion)> FindUnknownKeys(IEnumerable<string> keys)
        {
            var result = new List<(string, string?)>();
            foreach (string key in keys)
            {
                if (DefaultsByKey.ContainsKey(key) || RetiredKeys.Contains(key))
                {
                    continue;
                }

                string normalized = NormalizeKey(key);
                string? best = null;
                int bestDistance = int.MaxValue;
                foreach (ConfigEntry entry in Entries)
                {
                    int distance = EditDistance(normalized, entry.NormalizedKey, 2);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = entry.Key;
                    }
                }

                result.Add((key, bestDistance <= 2 ? best : null));
            }

            return result;
        }

        private static string NormalizeKey(string key)
        {
            var builder = new StringBuilder(key.Length);
            foreach (char c in key)
            {
                if (c != '_' && c != '-' && !char.IsWhiteSpace(c))
                {
                    builder.Append(char.ToLowerInvariant(c));
                }
            }

            return builder.ToString();
        }

        // 레벤슈타인 거리. limit를 넘으면 limit + 1을 돌려준다(키가 짧아 단순 구현으로 충분).
        private static int EditDistance(string a, string b, int limit)
        {
            if (Math.Abs(a.Length - b.Length) > limit)
            {
                return limit + 1;
            }

            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++)
            {
                previous[j] = j;
            }

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                int rowMin = current[0];
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                    rowMin = Math.Min(rowMin, current[j]);
                }

                if (rowMin > limit)
                {
                    return limit + 1;
                }

                (previous, current) = (current, previous);
            }

            return Math.Min(previous[b.Length], limit + 1);
        }

        // 모드를 업데이트해서 설정이 늘어나도 사용자가 파일을 지웠다 다시 만들지 않아도 되게 한다.
        private static void AppendMissingEntries(string filePath, HashSet<string> presentKeys)
        {
            var missing = new List<ConfigEntry>();
            foreach (ConfigEntry entry in Entries)
            {
                if (!presentKeys.Contains(entry.Key))
                {
                    missing.Add(entry);
                }
            }

            if (missing.Count == 0)
            {
                return;
            }

            var builder = new StringBuilder();
            builder.Append("\n# --- 아래 항목은 모드가 업데이트되면서 추가됐습니다 ---\n");
            AppendEntries(builder, missing);
            foreach (ConfigEntry entry in missing)
            {
                presentKeys.Add(entry.Key);
            }

            try
            {
                Encoding fileEncoding = SafeTextReader.DetectFileEncoding(filePath);
                Encoding appendEncoding = ResolveAppendEncoding(fileEncoding);
                bool endsWithNewLine = EndsWithNewLine(filePath, fileEncoding);
                string prefix = endsWithNewLine ? string.Empty : "\n";

                using (var stream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                using (var writer = new StreamWriter(stream, appendEncoding))
                {
                    writer.Write(prefix);
                    writer.Write(builder.ToString());
                }
                LogInfo($"[Config] 새로 생긴 설정 {missing.Count}개를 config.txt에 추가했습니다.");
            }
            catch (Exception ex)
            {
                // 파일에 못 써도 기본값으로 계속 돌아가면 되므로 치명적이지 않다.
                LogWarning($"[Config] 새 설정을 파일에 추가하지 못했습니다: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static Encoding ResolveAppendEncoding(Encoding fileEncoding)
        {
            return fileEncoding.CodePage switch
            {
                1200 => new UnicodeEncoding(bigEndian: false, byteOrderMark: false),
                1201 => new UnicodeEncoding(bigEndian: true, byteOrderMark: false),
                12000 => new UTF32Encoding(bigEndian: false, byteOrderMark: false),
                12001 => new UTF32Encoding(bigEndian: true, byteOrderMark: false),
                65001 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                _ => fileEncoding,
            };
        }

        private static bool EndsWithNewLine(string path, Encoding encoding)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            if (length == 0)
            {
                return true;
            }

            int tailCount = encoding.CodePage is 12000 or 12001 ? 4
                : (encoding.CodePage is 1200 or 1201 ? 2 : 1);
            if (length < tailCount)
            {
                return false;
            }

            stream.Seek(-tailCount, SeekOrigin.End);
            Span<byte> tail = stackalloc byte[4];
            int read = stream.Read(tail.Slice(0, tailCount));
            return read >= tailCount && BufferEndsWithNewLine(tail.Slice(0, tailCount), encoding.CodePage);
        }

        // 순수 로직(xUnit 대상): 파일 끝 바이트가 인코딩별 개행(\n / \r)인지 판별한다.
        internal static bool BufferEndsWithNewLine(ReadOnlySpan<byte> tail, int codePage)
        {
            switch (codePage)
            {
                case 12000:
                    if (tail.Length < 4) return false;
                    uint le32 = (uint)(tail[0] | (tail[1] << 8) | (tail[2] << 16) | (tail[3] << 24));
                    return le32 == '\n' || le32 == '\r';
                case 12001:
                    if (tail.Length < 4) return false;
                    uint be32 = (uint)((tail[0] << 24) | (tail[1] << 16) | (tail[2] << 8) | tail[3]);
                    return be32 == '\n' || be32 == '\r';
                case 1200:
                    if (tail.Length < 2) return false;
                    char le16 = (char)(tail[0] | (tail[1] << 8));
                    return le16 == '\n' || le16 == '\r';
                case 1201:
                    if (tail.Length < 2) return false;
                    char be16 = (char)((tail[0] << 8) | tail[1]);
                    return be16 == '\n' || be16 == '\r';
                default:
                    return tail.Length >= 1 && (tail[0] == (byte)'\n' || tail[0] == (byte)'\r');
            }
        }

        private static readonly char[] ConfigSeparators = { '=', ':', '＝', '：' };
        private static Dictionary<string, string> ParseFile(string path, HashSet<string> presentKeys)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawLine in SafeTextReader.EnumerateLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                int sepIndex = line.IndexOfAny(ConfigSeparators);
                if (sepIndex <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, sepIndex).Trim();
                if (key.Length == 0)
                {
                    continue;
                }

                presentKeys.Add(key);
                string rawValue = sepIndex >= line.Length - 1 ? string.Empty : line.Substring(sepIndex + 1);
                int inlineCommentIndex = rawValue.IndexOf('#');
                if (inlineCommentIndex >= 0)
                {
                    rawValue = rawValue.Substring(0, inlineCommentIndex);
                }

                // 다른 모드의 config.txt처럼 "1 // 메모"도 주석으로 본다. 값에 "//"가 들어가는 설정은 없다.
                inlineCommentIndex = rawValue.IndexOf("//", StringComparison.Ordinal);
                if (inlineCommentIndex >= 0)
                {
                    rawValue = rawValue.Substring(0, inlineCommentIndex);
                }

                string value = StripSurroundingQuotes(rawValue.Trim());
                if (value.Length == 0)
                {
                    // "autoplay =" 처럼 값이 빈 줄은 기본값으로 돈다. 사용자는 켰다고 착각하기 쉬우므로 알린다.
                    LogWarning($"[Config] {key} 값이 비어 있어 기본값을 씁니다.");
                    continue;
                }

                if (result.TryGetValue(key, out string? previous)
                    && !string.Equals(previous, value, StringComparison.OrdinalIgnoreCase))
                {
                    // 파일 위쪽 값을 고쳐도 아래쪽 중복 줄이 이겨서 "설정이 안 먹는" 상황이 된다. 어느 값이 쓰이는지 알린다.
                    LogWarning($"[Config] {key} 이(가) 여러 번 적혀 있습니다. 마지막 값({value})을 쓰고 앞의 값({previous})은 무시합니다.");
                }

                result[key] = value;
            }

            return result;
        }

        // "true" / 'true' / “true” 처럼 따옴표로 감싼 값도 받아 준다(설정 예시를 그대로 복사해 오는 경우).
        internal static string StripSurroundingQuotes(string value)
        {
            if (value.Length >= 2)
            {
                char first = value[0];
                char last = value[value.Length - 1];
                if ((first == '"' && last == '"')
                    || (first == '\'' && last == '\'')
                    || (first == '“' && last == '”')
                    || (first == '‘' && last == '’'))
                {
                    return value.Substring(1, value.Length - 2).Trim();
                }
            }

            return value;
        }

        private static int ReadNonNegativeCacheLimit(Dictionary<string, string> values, string key, int fallback)
        {
            int parsed = ReadInt(values, key, fallback);
            if (parsed < 0)
            {
                LogWarning($"[Config] {key} 값은 0 이상이어야 합니다(0=무제한). 음수({parsed})는 무시하고 기본값({fallback})을 씁니다.");
                return fallback;
            }

            return parsed;
        }

        private static int ReadInt(Dictionary<string, string> values, string key, int fallback)
        {
            return values.TryGetValue(key, out string? text) ? ParseInt(text, key, fallback) : fallback;
        }

        // 한글 IME 전각 입력("３２", "０．６")을 ASCII 숫자·기호로 바꾼다. v1.8.3까지는 string.Normalize(FormKC)를 썼는데,
        // 게임 안의 .NET(Invariant)에서는 아무것도 바꾸지 않아 테스트만 통과하고 실제로는 기본값으로 떨어졌다.
        internal static string NormalizeNumberText(string text) => TextNormalizer.ToHalfWidth(text).Trim();

        // 소수점 대신 쉼표를 쓰는 로캘 표기("0,6")를 받아 준다. 점이 없고 쉼표가 정확히 하나일 때만 바꾼다
        // ("1,000"처럼 천 단위 구분으로 쓴 경우도 1.000이 되므로 바꿨다는 경고를 남긴다).
        internal static bool TryParseLenientFloat(string text, out float value, out bool usedCommaDecimal)
        {
            usedCommaDecimal = false;
            string normalized = NormalizeNumberText(text);
            if (TryParseFiniteFloat(normalized, out value))
            {
                return true;
            }

            int comma = normalized.IndexOf(',');
            if (comma >= 0 && comma == normalized.LastIndexOf(',') && normalized.IndexOf('.') < 0
                && TryParseFiniteFloat(normalized.Replace(',', '.'), out value))
            {
                usedCommaDecimal = true;
                return true;
            }

            value = 0f;
            return false;
        }

        private static bool TryParseFiniteFloat(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !float.IsNaN(value)
            && !float.IsInfinity(value);

        private static int ParseInt(string text, string key, int fallback)
        {
            if (int.TryParse(NormalizeNumberText(text), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                return value;
            }

            LogWarning($"[Config] {key} 값을 정수로 읽지 못해 기본값({fallback})을 씁니다: {text}");
            return fallback;
        }

        private static bool ReadBool(Dictionary<string, string> values, string key, bool fallback)
        {
            return values.TryGetValue(key, out string? text) ? ParseBool(text, key, fallback) : fallback;
        }

        private static float ReadFloat(Dictionary<string, string> values, string key, float fallback)
        {
            return values.TryGetValue(key, out string? text) ? ParseFloat(text, key, fallback) : fallback;
        }

        /// <summary>커스텀 모드들이 같은 뜻으로 읽는 낱말. 한 모드의 config.txt에서 되던 낱말이 다른 모드에서 "알 수 없는 값"이 되지 않게 목록을 맞춘다.</summary>
        private static readonly HashSet<string> TrueWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "1", "true", "t", "on", "yes", "y", "enable", "enabled", "켜기", "켜짐", "켬", "사용", "활성", "활성화", "참", "트루", "예", "是", "开", "开启", "启用", "对", "オン", "有効"
        };

        private static readonly HashSet<string> FalseWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "0", "false", "f", "off", "no", "n", "disable", "disabled", "끄기", "꺼짐", "끔", "미사용", "사용안함", "사용 안함", "사용 안 함", "비활성", "비활성화", "거짓", "폴스", "아니오", "아니요", "否", "关", "关闭", "禁用", "错", "オフ", "無効"
        };

        private static bool ParseBool(string text, string key, bool fallback)
        {
            string word = NormalizeNumberText(text);
            if (TrueWords.Contains(word))
            {
                return true;
            }

            if (!FalseWords.Contains(word))
            {
                LogWarning($"[Config] {key} 값을 해석하지 못해 기본값({fallback})을 씁니다: {text}");
                return fallback;
            }

            return false;
        }

        // 사용자가 어느 지역 설정을 쓰든 "0.8"이 그대로 읽히도록 InvariantCulture로 고정한다.
        private static float ParseFloat(string text, string key, float fallback)
        {
            if (TryParseLenientFloat(text, out float value, out bool usedCommaDecimal))
            {
                if (usedCommaDecimal)
                {
                    LogWarning($"[Config] {key} 값의 쉼표(,)를 소수점으로 읽었습니다: {text.Trim()} -> {value.ToString(CultureInfo.InvariantCulture)} (점(.)을 쓰면 이 경고가 사라집니다)");
                }

                return value;
            }

            LogWarning($"[Config] {key} 값을 숫자로 읽지 못해 기본값({fallback})을 씁니다: {text}");
            return fallback;
        }
    }
}
