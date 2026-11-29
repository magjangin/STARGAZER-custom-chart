using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// UTF-8(BOM 포함/미포함), UTF-16, 중국어(GB18030/GBK/GB2312/Big5), 한국어(CP949/EUC-KR), 일본어(Shift-JIS) 등
    /// 다국어 인코딩 환경에서 텍스트 파일을 안전하고 무결하게 읽어오는 리더 유틸리티입니다.
    /// </summary>
    internal static class SafeTextReader
    {
        private static readonly Encoding Utf8Strict = new UTF8Encoding(false, true);
        private static Encoding? _chineseEncoding;

        static SafeTextReader()
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                _chineseEncoding = Encoding.GetEncoding("GB18030");
            }
            catch
            {
                try { _chineseEncoding = Encoding.GetEncoding("gb2312"); }
                catch { _chineseEncoding = null; }
            }
        }

        public static void EnsureInitialized()
        {
            // 정적 생성자 호출 유도
        }

        /// <summary>
        /// info.txt / config.txt / .bms 같은 텍스트 설정·차트 파일의 상한. 폴더에 엉뚱한 대용량 .txt가 섞여 있어도
        /// 통째로 메모리에 올려 시작이 느려지거나 메모리를 쓰지 않도록 이 크기를 넘으면 읽지 않는다.
        /// (실제 BMS 차트는 수백 KB 수준이라 16MB면 충분히 넉넉하다.)
        /// </summary>
        public const long MaxTextFileBytes = 16L * 1024 * 1024;

        /// <summary>파일이 <see cref="MaxTextFileBytes"/>를 넘으면 true. 파일이 없거나 길이를 못 읽으면 false.</summary>
        public static bool IsTooLarge(string filePath)
        {
            try
            {
                var info = new FileInfo(filePath);
                return info.Exists && info.Length > MaxTextFileBytes;
            }
            catch
            {
                return false;
            }
        }

        private static string DecodeBytes(byte[] bytes)
        {
            string content;

            // 1. UTF-8 BOM 감지
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                content = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            // 2. UTF-16 LE BOM 감지
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                content = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            // 3. UTF-16 BE BOM 감지
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                content = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }
            else
            {
                // 4. 엄격한 UTF-8 디코딩 시도 (잘못된 바이트 시 예외 발생)
                try
                {
                    content = Utf8Strict.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    // 5. UTF-8이 아닌 ANSI(중국어 GB18030/GBK 또는 시스템 기본 인코딩) 폴백
                    if (_chineseEncoding != null)
                    {
                        content = _chineseEncoding.GetString(bytes);
                    }
                    else
                    {
                        content = Encoding.Default.GetString(bytes);
                    }
                }
            }

            return content.TrimStart('\uFEFF');
        }

        /// <summary>
        /// 파일의 바이트와 BOM을 분석하여 최적의 인코딩으로 전체 라인을 읽어옵니다.
        /// 첫 줄의 UTF-8 BOM(\uFEFF)은 자동으로 제거되어 #WAV, #BPM, 제목 등의 헤더 파싱이 누락되지 않습니다.
        /// </summary>
        public static string[] ReadAllLines(string filePath)
        {
            if (!File.Exists(filePath) || IsTooLarge(filePath))
            {
                return Array.Empty<string>();
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                if (bytes.Length == 0)
                {
                    return Array.Empty<string>();
                }

                string content = DecodeBytes(bytes);

                var lines = new List<string>();
                using (var reader = new StringReader(content))
                {
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lines.Add(line);
                    }
                }

                return lines.ToArray();
            }
            catch
            {
                try
                {
                    return File.ReadAllLines(filePath);
                }
                catch
                {
                    return Array.Empty<string>();
                }
            }
        }

        private const int StreamProbeBytes = 8192;

        // 스트림 앞부분(최대 8KB)만 검사해 BOM 및 UTF-8 유효성을 판별한다.
        // 대용량 파일에서 헤더 몇 줄만 읽고 break할 때 파일 전체를 메모리에 올리지 않기 위함이다.
        private static Encoding DetectStreamEncoding(FileStream stream, out int bomLength)
        {
            byte[] probe = new byte[Math.Min(StreamProbeBytes, (int)Math.Min(stream.Length, StreamProbeBytes))];
            int read = 0;
            while (read < probe.Length)
            {
                int chunk = stream.Read(probe, read, probe.Length - read);
                if (chunk <= 0)
                {
                    break;
                }
                read += chunk;
            }

            if (read >= 3 && probe[0] == 0xEF && probe[1] == 0xBB && probe[2] == 0xBF)
            {
                bomLength = 3;
                return Encoding.UTF8;
            }

            if (read >= 2 && probe[0] == 0xFF && probe[1] == 0xFE)
            {
                bomLength = 2;
                return Encoding.Unicode;
            }

            if (read >= 2 && probe[0] == 0xFE && probe[1] == 0xFF)
            {
                bomLength = 2;
                return Encoding.BigEndianUnicode;
            }

            bomLength = 0;
            int validateLen = read;
            // 스트림이 프리뷰 버퍼보다 길면 마지막 최대 3바이트가 UTF-8 멀티바이트 중간에서 잘렸을 수 있으므로
            // 잘린 꼬리 바이트를 제외하고 UTF-8 유효성을 판별한다.
            if (stream.Length > read)
            {
                validateLen = TrimIncompleteUtf8Tail(probe, read);
            }

            try
            {
                Utf8Strict.GetCharCount(probe, 0, validateLen);
                return Encoding.UTF8;
            }
            catch (DecoderFallbackException)
            {
                return _chineseEncoding ?? Encoding.Default;
            }
        }

        private static int TrimIncompleteUtf8Tail(byte[] buffer, int length)
        {
            int checkStart = Math.Max(0, length - 3);
            for (int i = length - 1; i >= checkStart; i--)
            {
                byte b = buffer[i];
                if ((b & 0x80) == 0)
                {
                    // ASCII 바이트를 만나면 그 이전까지 완전함
                    return length;
                }

                if ((b & 0xC0) == 0xC0)
                {
                    // 멀티바이트 시작 바이트: 필요한 총 바이트 수 계산
                    int expectedLen = (b & 0xE0) == 0xC0 ? 2
                        : (b & 0xF0) == 0xE0 ? 3
                        : (b & 0xF8) == 0xF0 ? 4 : 1;
                    int available = length - i;
                    return available < expectedLen ? i : length;
                }
            }

            return length;
        }

        /// <summary>
        /// 텍스트 파일을 한 줄씩 지연 스트리밍으로 열거합니다. 헤더만 읽고 중간에 break할 때
        /// 파일 전체를 메모리에 올리지 않고 앞부분 청크만 읽어 대용량 BMS 메타데이터 조회 비용을 최소화합니다.
        /// </summary>
        public static IEnumerable<string> EnumerateLines(string filePath)
        {
            if (!File.Exists(filePath) || IsTooLarge(filePath))
            {
                yield break;
            }

            FileStream? stream = null;
            StreamReader? reader = null;
            try
            {
                stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (stream.Length == 0)
                {
                    stream.Dispose();
                    stream = null;
                    yield break;
                }

                Encoding encoding = DetectStreamEncoding(stream, out int bomLength);
                stream.Seek(bomLength, SeekOrigin.Begin);
                reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: false);
                stream = null; // reader가 소유권 인계
            }
            catch
            {
                reader?.Dispose();
                stream?.Dispose();
                reader = null;
            }

            if (reader is not null)
            {
                using (reader)
                {
                    bool firstLine = true;
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (firstLine)
                        {
                            firstLine = false;
                            line = line.TrimStart('\uFEFF');
                        }

                        yield return line;
                    }
                }
                yield break;
            }

            IEnumerable<string>? fallbackLines = null;
            try
            {
                fallbackLines = File.ReadLines(filePath);
            }
            catch
            {
                yield break;
            }

            if (fallbackLines is not null)
            {
                foreach (string fallbackLine in fallbackLines)
                {
                    yield return fallbackLine;
                }
            }
        }
    }
}
