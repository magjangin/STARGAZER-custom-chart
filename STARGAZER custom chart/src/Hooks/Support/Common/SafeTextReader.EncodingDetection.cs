using System;
using System.Text;

namespace STARGAZER_custom_chart
{
    internal static partial class SafeTextReader
    {
        private static bool TryCheckStrict(Encoding? strictEncoding, byte[] bytes, int offset, int length, bool hasMoreBytes)
        {
            return TryValidateStrict(strictEncoding, bytes, offset, length, hasMoreBytes, decode: false, out _);
        }

        private static bool TryDecodeStrict(Encoding? strictEncoding, byte[] bytes, int offset, int length, bool hasMoreBytes, out string? decoded)
        {
            return TryValidateStrict(strictEncoding, bytes, offset, length, hasMoreBytes, decode: true, out decoded);
        }

        private static bool TryValidateStrict(
            Encoding? strictEncoding,
            byte[] bytes,
            int offset,
            int length,
            bool hasMoreBytes,
            bool decode,
            out string? decoded)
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
                    if (decode)
                    {
                        decoded = strictEncoding.GetString(bytes, offset, testLen);
                    }
                    else
                    {
                        strictEncoding.GetCharCount(bytes, offset, testLen);
                    }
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

            return bestEncoding ?? Gb18030Encoding ?? Cp949Encoding ?? ShiftJisEncoding ?? Utf8NoBom;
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
    }
}
