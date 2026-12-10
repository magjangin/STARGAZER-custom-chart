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
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly Encoding Utf32BeNoBom = new UTF32Encoding(bigEndian: true, byteOrderMark: false);
        private static readonly Encoding? Gb18030Encoding;
        private static readonly Encoding? Gb18030Strict;
        private static readonly Encoding? Cp949Encoding;
        private static readonly Encoding? Cp949Strict;
        private static readonly Encoding? ShiftJisEncoding;
        private static readonly Encoding? ShiftJisStrict;

        static SafeTextReader()
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            }
            catch
            {
            }

            (Gb18030Encoding, Gb18030Strict) = TryGetEncodingPair("GB18030");
            if (Gb18030Encoding is null)
            {
                (Gb18030Encoding, Gb18030Strict) = TryGetEncodingPair("gb2312");
            }

            (Cp949Encoding, Cp949Strict) = TryGetEncodingPair(949);
            (ShiftJisEncoding, ShiftJisStrict) = TryGetEncodingPair(932);
        }

        private static (Encoding? Standard, Encoding? Strict) TryGetEncodingPair(string name)
        {
            try
            {
                return (
                    Encoding.GetEncoding(name),
                    Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));
            }
            catch
            {
                return (null, null);
            }
        }

        private static (Encoding? Standard, Encoding? Strict) TryGetEncodingPair(int codePage)
        {
            try
            {
                return (
                    Encoding.GetEncoding(codePage),
                    Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));
            }
            catch
            {
                return (null, null);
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
            // 2. UTF-32 LE BOM 감지 (FF FE 00 00은 UTF-16 LE FF FE와 앞 2바이트가 겹치므로 먼저 본다)
            else if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            {
                content = Encoding.UTF32.GetString(bytes, 4, bytes.Length - 4);
            }
            // 2b. UTF-32 BE BOM 감지 (00 00 FE FF)
            else if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            {
                content = Utf32BeNoBom.GetString(bytes, 4, bytes.Length - 4);
            }
            // 3. UTF-16 LE BOM 감지
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                content = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            // 4. UTF-16 BE BOM 감지
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                content = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }
            else
            {
                // 5. 엄격한 UTF-8 디코딩 시도 (잘못된 바이트 시 예외 발생)
                try
                {
                    content = Utf8Strict.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    // 6. UTF-8이 아닌 레거시 인코딩(CP949 / Shift-JIS / GB18030) 판별 폴백
                    Encoding fallback = DetectLegacyEncoding(bytes, 0, bytes.Length, hasMoreBytes: false, out string? preDecodedShiftJis);
                    content = (preDecodedShiftJis is not null && ReferenceEquals(fallback, ShiftJisEncoding))
                        ? preDecodedShiftJis
                        : fallback.GetString(bytes);
                }
            }

            return content.TrimStart('\uFEFF');
        }

        private static bool TryCheckStrict(Encoding? strictEncoding, byte[] bytes, int offset, int length, bool hasMoreBytes)
        {
            if (strictEncoding is null || length <= 0)
            {
                return false;
            }

            int maxTrim = hasMoreBytes ? Math.Min(3, length - 1) : 0;
            for (int trim = 0; trim <= maxTrim; trim++)
            {
                int testLen = length - trim;
                try
                {
                    strictEncoding.GetCharCount(bytes, offset, testLen);
                    return true;
                }
                catch (DecoderFallbackException)
                {
                }
            }

            return false;
        }

        private static bool TryDecodeStrict(Encoding? strictEncoding, byte[] bytes, int offset, int length, bool hasMoreBytes, out string? decoded)
        {
            decoded = null;
            if (strictEncoding is null || length <= 0)
            {
                return false;
            }

            int maxTrim = hasMoreBytes ? Math.Min(3, length - 1) : 0;
            for (int trim = 0; trim <= maxTrim; trim++)
            {
                int testLen = length - trim;
                try
                {
                    decoded = strictEncoding.GetString(bytes, offset, testLen);
                    return true;
                }
                catch (DecoderFallbackException)
                {
                }
            }

            return false;
        }

        private static Encoding DetectLegacyEncoding(
            byte[] bytes,
            int offset,
            int length,
            bool hasMoreBytes,
            out string? decodedShiftJis)
        {
            decodedShiftJis = null;

            bool gbOk = TryCheckStrict(Gb18030Strict, bytes, offset, length, hasMoreBytes);
            bool koOk = TryCheckStrict(Cp949Strict, bytes, offset, length, hasMoreBytes);
            bool jaOk = TryDecodeStrict(ShiftJisStrict, bytes, offset, length, hasMoreBytes, out decodedShiftJis);

            int okCount = (gbOk ? 1 : 0) + (koOk ? 1 : 0) + (jaOk ? 1 : 0);
            if (okCount == 1)
            {
                if (koOk && Cp949Encoding is not null) return Cp949Encoding;
                if (jaOk && ShiftJisEncoding is not null) return ShiftJisEncoding;
                if (gbOk && Gb18030Encoding is not null) return Gb18030Encoding;
            }

            // 2개 이상이거나 모두 손상 바이트로 strict 실패(okCount == 0)인 경우 바이트/문자 휴리스틱 점수로 최적 인코딩을 고른다.
            int bestScore = int.MinValue;
            Encoding? bestEncoding = null;

            if ((koOk || okCount == 0) && Cp949Encoding is not null)
            {
                int score = ScoreCp949(bytes, offset, length);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestEncoding = Cp949Encoding;
                }
            }

            if ((jaOk || okCount == 0) && ShiftJisEncoding is not null)
            {
                string? sjisText = decodedShiftJis;
                if (sjisText is null)
                {
                    try
                    {
                        sjisText = ShiftJisEncoding.GetString(bytes, offset, length);
                    }
                    catch
                    {
                    }
                }

                if (sjisText is not null)
                {
                    int score = ScoreShiftJis(bytes, offset, length, sjisText);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestEncoding = ShiftJisEncoding;
                    }
                }
            }

            if ((gbOk || okCount == 0) && Gb18030Encoding is not null)
            {
                int score = ScoreGb18030(bytes, offset, length);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestEncoding = Gb18030Encoding;
                }
            }

            return bestEncoding ?? Gb18030Encoding ?? Cp949Encoding ?? ShiftJisEncoding ?? Encoding.Default;
        }

        private static int ScoreShiftJis(byte[] bytes, int offset, int length, string decoded)
        {
            int score = 0;
            for (int i = 0; i < decoded.Length; i++)
            {
                char ch = decoded[i];
                if (ch is >= '\u3040' and <= '\u30FF')
                {
                    score += 6;
                }
                else if (ch is >= '\uFF65' and <= '\uFF9F')
                {
                    score += 1;
                }
                else if (ch is >= '\u4E00' and <= '\u9FFF')
                {
                    score += 2;
                }
            }

            int end = offset + length;
            for (int i = offset; i < end;)
            {
                byte b = bytes[i];
                if (b < 0x80 || b is >= 0xA1 and <= 0xDF)
                {
                    i++;
                }
                else if (i + 1 < end)
                {
                    if (b is >= 0x81 and <= 0x9F)
                    {
                        score += 2;
                    }
                    i += 2;
                }
                else
                {
                    i++;
                }
            }

            return score;
        }

        private static int ScoreCp949(byte[] bytes, int offset, int length)
        {
            int hangulKs = 0;
            int hangulUhc = 0;
            int hanja = 0;
            int end = offset + length;
            for (int i = offset; i < end;)
            {
                byte b = bytes[i];
                if (b < 0x80)
                {
                    i++;
                }
                else if (i + 1 < end)
                {
                    byte b2 = bytes[i + 1];
                    if (b is >= 0xB0 and <= 0xC8 && b2 is >= 0xA1 and <= 0xFE)
                    {
                        hangulKs++;
                    }
                    else if (b is >= 0xCA and <= 0xFD && b2 is >= 0xA1 and <= 0xFE)
                    {
                        hanja++;
                    }
                    else if (b is >= 0x81 and <= 0xC6
                        && (b2 is >= 0x41 and <= 0x5A or >= 0x61 and <= 0x7A or >= 0x81 and <= 0xFE)
                        && !(b is >= 0xA1 and <= 0xAF && b2 >= 0xA1))
                    {
                        hangulUhc++;
                    }
                    i += 2;
                }
                else
                {
                    i++;
                }
            }

            return hangulKs * 5 + hangulUhc * 2 - hanja * 2;
        }

        private static int ScoreGb18030(byte[] bytes, int offset, int length)
        {
            int gb2312 = 0;
            int gbkExt = 0;
            int end = offset + length;
            for (int i = offset; i < end;)
            {
                byte b = bytes[i];
                if (b < 0x80)
                {
                    i++;
                }
                else if (i + 1 < end)
                {
                    byte b2 = bytes[i + 1];
                    if (b is >= 0xB0 and <= 0xF7 && b2 is >= 0xA1 and <= 0xFE)
                    {
                        gb2312++;
                    }
                    else if (b >= 0x81 && b <= 0xFE)
                    {
                        if (i + 3 < end && b2 is >= 0x30 and <= 0x39 && bytes[i + 2] is >= 0x81 and <= 0xFE && bytes[i + 3] is >= 0x30 and <= 0x39)
                        {
                            gbkExt += 4;
                            i += 4;
                            continue;
                        }
                        gbkExt++;
                    }
                    i += 2;
                }
                else
                {
                    i++;
                }
            }

            return gb2312 * 3 + gbkExt;
        }

        /// <summary>
        /// 파일의 바이트와 BOM을 분석하여 최적의 인코딩으로 전체 라인을 읽어옵니다.
        /// 첫 줄의 UTF-8 BOM(\uFEFF)은 자동으로 제거되어 #WAV, #BPM, 제목 등의 헤더 파싱이 누락되지 않습니다.
        /// </summary>
        public static string[] ReadAllLines(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Array.Empty<string>();
            }

            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length == 0 || length > MaxTextFileBytes)
                {
                    return Array.Empty<string>();
                }

                byte[] bytes = new byte[(int)length];
                int totalRead = 0;
                while (totalRead < bytes.Length)
                {
                    int chunk = stream.Read(bytes, totalRead, bytes.Length - totalRead);
                    if (chunk <= 0)
                    {
                        break;
                    }
                    totalRead += chunk;
                }

                if (totalRead == 0)
                {
                    return Array.Empty<string>();
                }

                if (totalRead < bytes.Length)
                {
                    Array.Resize(ref bytes, totalRead);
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
                return Array.Empty<string>();
            }
        }

        private const int StreamProbeBytes = 8192;

        internal static Encoding DetectFileEncoding(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Utf8NoBom;
            }

            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length == 0 || length > MaxTextFileBytes)
                {
                    return Utf8NoBom;
                }

                return DetectStreamEncoding(stream, out _);
            }
            catch
            {
                return Utf8NoBom;
            }
        }

        // 스트림을 8KB 청크로 검사해 BOM 및 인코딩을 판별한다.
        // 앞 8KB가 순수 ASCII여도 뒤에 비-ASCII(CP949/Shift-JIS/GB18030) 바이트가 나오면 거짓 UTF-8로 확정하지 않고
        // 첫 비-ASCII 청크가 나올 때까지 스캔한 뒤 판별한다.
        private static Encoding DetectStreamEncoding(FileStream stream, out int bomLength)
        {
            byte[] probe = new byte[StreamProbeBytes + 64];
            int read = ReadStreamChunk(stream, probe, 0, StreamProbeBytes);

            if (read >= 3 && probe[0] == 0xEF && probe[1] == 0xBB && probe[2] == 0xBF)
            {
                bomLength = 3;
                return Encoding.UTF8;
            }

            if (read >= 4 && probe[0] == 0xFF && probe[1] == 0xFE && probe[2] == 0x00 && probe[3] == 0x00)
            {
                bomLength = 4;
                return Encoding.UTF32;
            }

            if (read >= 4 && probe[0] == 0x00 && probe[1] == 0x00 && probe[2] == 0xFE && probe[3] == 0xFF)
            {
                bomLength = 4;
                return Utf32BeNoBom;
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

            while (read > 0)
            {
                int firstNonAscii = IndexOfNonAscii(probe, read);
                if (firstNonAscii < 0)
                {
                    if (stream.Position >= stream.Length)
                    {
                        return Utf8NoBom;
                    }

                    read = ReadStreamChunk(stream, probe, 0, StreamProbeBytes);
                    continue;
                }

                bool hasMoreBytes = stream.Position < stream.Length;
                // 첫 비-ASCII 문자가 8KB 경계 끝자락에 걸렸을 때 멀티바이트 완성 + 후속 문맥 확보를 위해 최대 64바이트를 더 읽는다.
                if (hasMoreBytes && read - firstNonAscii < 32 && probe.Length > read)
                {
                    int extra = ReadStreamChunk(stream, probe, read, probe.Length - read);
                    read += extra;
                    hasMoreBytes = stream.Position < stream.Length;
                }

                int validateLen = hasMoreBytes ? TrimIncompleteUtf8Tail(probe, read) : read;
                if (validateLen <= firstNonAscii && hasMoreBytes && probe.Length > read)
                {
                    int extra = ReadStreamChunk(stream, probe, read, probe.Length - read);
                    read += extra;
                    hasMoreBytes = stream.Position < stream.Length;
                    validateLen = hasMoreBytes ? TrimIncompleteUtf8Tail(probe, read) : read;
                }

                if (validateLen <= firstNonAscii)
                {
                    return DetectLegacyEncoding(probe, 0, read, hasMoreBytes, out _);
                }

                try
                {
                    Utf8Strict.GetCharCount(probe, 0, validateLen);
                    return Utf8NoBom;
                }
                catch (DecoderFallbackException)
                {
                    return DetectLegacyEncoding(probe, 0, read, hasMoreBytes, out _);
                }
            }

            return Utf8NoBom;
        }

        private static int IndexOfNonAscii(byte[] buffer, int length)
        {
            for (int i = 0; i < length; i++)
            {
                if (buffer[i] >= 0x80)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int ReadStreamChunk(FileStream stream, byte[] buffer, int offset, int maxCount)
        {
            int total = 0;
            while (total < maxCount)
            {
                int chunk = stream.Read(buffer, offset + total, maxCount - total);
                if (chunk <= 0)
                {
                    break;
                }
                total += chunk;
            }

            return total;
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
            if (string.IsNullOrWhiteSpace(filePath))
            {
                yield break;
            }

            FileStream? stream = null;
            StreamReader? reader = null;
            try
            {
                stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length == 0 || length > MaxTextFileBytes)
                {
                    stream.Dispose();
                    stream = null;
                }
                else
                {
                    Encoding encoding = DetectStreamEncoding(stream, out int bomLength);
                    stream.Seek(bomLength, SeekOrigin.Begin);
                    reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: false);
                    stream = null; // reader가 소유권 인계
                }
            }
            catch
            {
                reader?.Dispose();
                stream?.Dispose();
                reader = null;
            }

            if (reader is null)
            {
                yield break;
            }

            using (reader)
            {
                bool firstLine = true;
                while (TryReadNextLine(reader, out string? line) && line is not null)
                {
                    if (firstLine)
                    {
                        firstLine = false;
                        line = line.TrimStart('\uFEFF');
                    }

                    yield return line;
                }
            }
        }

        private static bool TryReadNextLine(StreamReader reader, out string? line)
        {
            try
            {
                line = reader.ReadLine();
                return line is not null;
            }
            catch
            {
                line = null;
                return false;
            }
        }
    }
}
