using System;
using System.Text;

namespace STARGAZER_custom_chart
{
    // 서빙 경로 정규화 판별용 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class FileStampPathLogic
    {
        internal static bool NeedsFullPathNormalization(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !IsWindowsFullyQualifiedPath(path))
            {
                return true;
            }

            if (path.IndexOf('/') >= 0)
            {
                return true;
            }

            // UNC prefix(\\) 이후 중복 역슬래시(\\ )가 있으면 정규화한다.
            int doubleSlashStart = path.StartsWith(@"\\", StringComparison.Ordinal) ? 2 : 0;
            if (path.IndexOf(@"\\", doubleSlashStart, StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            // 파일명 안의 ".." (예: "song...ogg")은 건드리지 않고 실제 경로 세그먼트(\..\, \.., \.\, \.)만 본다.
            return path.IndexOf(@"\..\", StringComparison.Ordinal) >= 0
                || path.EndsWith(@"\..", StringComparison.Ordinal)
                || path.IndexOf(@"\.\", StringComparison.Ordinal) >= 0
                || path.EndsWith(@"\.", StringComparison.Ordinal);
        }

        // UnityWebRequest용 file:// URI. new Uri(path).AbsoluteUri는 경로의 "%41" 같은 조각을 이스케이프로 풀어 버린다
        // (.NET 8 실측: H:\hwa\a%41b\c.ogg → file:///H:/hwa/aAb/c.ogg — 없는 파일을 열어 BGM 로드 실패).
        // 세그먼트마다 EscapeDataString으로 직접 만들어 '%'·'#'·'?' 등이 든 폴더·파일 이름도 그대로 전달한다.
        // 드라이브(C:)와 UNC 호스트는 이스케이프하지 않는다. 한글·공백은 기존 AbsoluteUri와 같은 UTF-8 퍼센트 인코딩이 된다.
        internal static string ToFileUri(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
            {
                return string.Empty;
            }

            string normalized = fullPath.Replace('\\', '/');
            var builder = new StringBuilder("file://", normalized.Length + 16);
            int restStart;
            if (normalized.StartsWith("//", StringComparison.Ordinal))
            {
                int hostEnd = normalized.IndexOf('/', 2);
                if (hostEnd < 0)
                {
                    hostEnd = normalized.Length;
                }

                builder.Append(normalized, 2, hostEnd - 2);
                restStart = hostEnd;
            }
            else if (normalized.Length >= 2 && normalized[1] == ':' && IsAsciiLetter(normalized[0]))
            {
                builder.Append('/').Append(normalized, 0, 2);
                restStart = 2;
            }
            else
            {
                restStart = 0;
            }

            int pos = restStart;
            while (pos < normalized.Length)
            {
                int slash = normalized.IndexOf('/', pos);
                int end = slash >= 0 ? slash : normalized.Length;
                if (end > pos)
                {
                    builder.Append('/').Append(Uri.EscapeDataString(normalized.Substring(pos, end - pos)));
                }

                if (slash < 0)
                {
                    break;
                }

                pos = slash + 1;
            }

            return builder.ToString();
        }

        // Windows 예약 장치 이름(CON, PRN, AUX, NUL, COM1~9, LPT1~9) 여부.
        // 확장자를 붙인 형태("nul.mp4", "CON.bms")와 후행 공백/점("com1 .txt")도 장치로 해석되므로 함께 거른다.
        internal static bool IsWindowsReservedDeviceName(string? fileName)
            => !string.IsNullOrWhiteSpace(fileName) && IsWindowsReservedDeviceName(fileName.AsSpan());

        internal static bool IsWindowsReservedDeviceName(ReadOnlySpan<char> fileName)
        {
            ReadOnlySpan<char> span = fileName.Trim();
            if (span.IsEmpty)
            {
                return false;
            }
            int dotIndex = span.IndexOf('.');
            ReadOnlySpan<char> stem = (dotIndex >= 0 ? span.Slice(0, dotIndex) : span).TrimEnd(' ');
            if (stem.Length is not (3 or 4))
            {
                return false;
            }

            if (stem.Length == 3)
            {
                return stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase);
            }

            char digit = stem[3];
            if (!((digit >= '0' && digit <= '9') || digit == (char)0x00B9 || digit == (char)0x00B2 || digit == (char)0x00B3))
            {
                return false;
            }

            ReadOnlySpan<char> prefix = stem.Slice(0, 3);
            return prefix.Equals("COM", StringComparison.OrdinalIgnoreCase)
                || prefix.Equals("LPT", StringComparison.OrdinalIgnoreCase);
        }

        // macOS AppleDouble("._*") 또는 Windows 예약 장치 이름(CON/NUL/COM1 등) 여부.
        internal static bool IsDisallowedFileName(string? fileName)
            => !string.IsNullOrWhiteSpace(fileName) && IsDisallowedFileName(fileName.AsSpan());

        internal static bool IsDisallowedFileName(ReadOnlySpan<char> fileName)
        {
            ReadOnlySpan<char> trimmed = fileName.Trim();
            return trimmed.Length > 0
                && (trimmed.StartsWith("._", StringComparison.Ordinal) || IsWindowsReservedDeviceName(trimmed));
        }

        // 상대 경로(info.txt의 bga= 등)의 각 세그먼트에 macOS AppleDouble("._*") 또는 Windows 예약 장치 이름이 포함됐는지 검사한다.
        internal static bool HasDisallowedRelativePathSegment(string? relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return false;
            }

            ReadOnlySpan<char> span = relativePath.AsSpan();
            int start = 0;
            while (start < span.Length)
            {
                int sep = span.Slice(start).IndexOfAny('/', '\\');
                ReadOnlySpan<char> segment = sep < 0 ? span.Slice(start) : span.Slice(start, sep);
                if (IsDisallowedFileName(segment))
                {
                    return true;
                }

                if (sep < 0)
                {
                    break;
                }

                start += sep + 1;
            }

            return false;
        }

        // Linux CI 환경에서도 Windows 경로 규칙(드라이브/UNC 절대 경로)을 동일하게 판별한다.
        private static bool IsWindowsFullyQualifiedPath(string path)
        {
            if (path.Length >= 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && path[2] == '\\')
            {
                return true;
            }

            return path.Length >= 5
                && path[0] == '\\'
                && path[1] == '\\'
                && path[2] != '\\'
                && path.IndexOf('\\', 3) > 3;
        }

        private static bool IsAsciiLetter(char c)
            => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }
}
