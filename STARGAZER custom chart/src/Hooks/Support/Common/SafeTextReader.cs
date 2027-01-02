using System;
using System.IO;
using System.Text;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// UTF-8(BOM 포함/미포함), UTF-16, 중국어(GB18030/GBK/GB2312/Big5), 한국어(CP949/EUC-KR), 일본어(Shift-JIS) 등
    /// 다국어 인코딩 환경에서 텍스트 파일을 안전하고 무결하게 읽어오는 리더 유틸리티입니다.
    /// </summary>
    internal static partial class SafeTextReader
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
            => TryCreateEncodingPair(
                () => Encoding.GetEncoding(name),
                () => Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));

        private static (Encoding? Standard, Encoding? Strict) TryGetEncodingPair(int codePage)
            => TryCreateEncodingPair(
                () => Encoding.GetEncoding(codePage),
                () => Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));

        private static (Encoding? Standard, Encoding? Strict) TryCreateEncodingPair(Func<Encoding> standardFactory, Func<Encoding> strictFactory)
        {
            try
            {
                return (standardFactory(), strictFactory());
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

        private static string DecodeBytes(byte[] bytes, int length)
        {
            string content;
            if (TryDetectBomEncoding(bytes, length, out int bomLength, out Encoding bomEncoding))
            {
                content = bomEncoding.GetString(bytes, bomLength, length - bomLength);
            }
            else
            {
                // 5. 엄격한 UTF-8 디코딩 시도 (잘못된 바이트 시 예외 발생)
                try
                {
                    content = Utf8Strict.GetString(bytes, 0, length);
                }
                catch (DecoderFallbackException)
                {
                    // 6. UTF-8이 아닌 레거시 인코딩(CP949 / Shift-JIS / GB18030) 판별 폴백
                    Encoding fallback = DetectLegacyEncoding(bytes, 0, length, hasMoreBytes: false, out string? preDecodedShiftJis);
                    content = (preDecodedShiftJis is not null && ReferenceEquals(fallback, ShiftJisEncoding))
                        ? preDecodedShiftJis
                        : fallback.GetString(bytes, 0, length);
                }
            }

            return TextNormalizer.Compose(content.TrimStart('\uFEFF')); // 맥에서 만든 파일의 자모 분리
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
            int probeCapacity = (int)Math.Clamp(stream.Length, 1L, StreamProbeBytes + 64);
            byte[] probe = System.Buffers.ArrayPool<byte>.Shared.Rent(probeCapacity);
            try
            {
                int chunkTarget = Math.Min(StreamProbeBytes, probeCapacity);
                int read = ReadStreamChunk(stream, probe, 0, chunkTarget);

                if (TryDetectBomEncoding(probe, read, out bomLength, out Encoding bomEncoding))
                {
                    return bomEncoding;
                }

                bomLength = 0;

                while (read > 0)
                {
                    Encoding? detected = DetectEncodingFromNonAsciiChunk(stream, probe, ref read, probeCapacity);
                    if (detected is not null)
                    {
                        return detected;
                    }

                    if (stream.Position >= stream.Length)
                    {
                        return Utf8NoBom;
                    }

                    read = ReadStreamChunk(stream, probe, 0, chunkTarget);
                }

                return Utf8NoBom;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(probe);
            }
        }

        private static Encoding? DetectEncodingFromNonAsciiChunk(FileStream stream, byte[] probe, ref int read, int probeCapacity)
        {
            int firstNonAscii = IndexOfNonAscii(probe, read);
            if (firstNonAscii < 0)
            {
                return null;
            }

            bool hasMoreBytes = stream.Position < stream.Length;
            // 첫 비-ASCII 문자가 8KB 경계 끝자락에 걸렸을 때 멀티바이트 완성 + 후속 문맥 확보를 위해 최대 64바이트를 더 읽는다.
            if (hasMoreBytes && read - firstNonAscii < 32 && probeCapacity > read)
            {
                read += ReadStreamChunk(stream, probe, read, probeCapacity - read);
                hasMoreBytes = stream.Position < stream.Length;
            }

            int validateLen = hasMoreBytes ? TrimIncompleteUtf8Tail(probe, read) : read;
            if (validateLen <= firstNonAscii && hasMoreBytes && probeCapacity > read)
            {
                read += ReadStreamChunk(stream, probe, read, probeCapacity - read);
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

        // 순서가 뜻이다: UTF-16 LE의 표식(FF FE)은 UTF-32 LE 표식의 앞부분이라 UTF-32를 먼저 본다.
        private static readonly (byte[] Mark, Encoding Encoding)[] ByteOrderMarks =
        {
            (new byte[] { 0xEF, 0xBB, 0xBF }, Encoding.UTF8),
            (new byte[] { 0xFF, 0xFE, 0x00, 0x00 }, Encoding.UTF32),
            (new byte[] { 0x00, 0x00, 0xFE, 0xFF }, Utf32BeNoBom),
            (new byte[] { 0xFF, 0xFE }, Encoding.Unicode),
            (new byte[] { 0xFE, 0xFF }, Encoding.BigEndianUnicode),
        };

        private static bool TryDetectBomEncoding(byte[] probe, int read, out int bomLength, out Encoding encoding)
        {
            foreach (var (mark, candidate) in ByteOrderMarks)
            {
                if (probe.AsSpan(0, read).StartsWith(mark))
                {
                    bomLength = mark.Length;
                    encoding = candidate;
                    return true;
                }
            }

            bomLength = 0;
            encoding = Utf8NoBom;
            return false;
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
    }
}
