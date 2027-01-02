using System;
using System.Collections.Generic;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
        // 확장(3자리) 포맷이면 앞자리 0을 떼어 기존 2자리 체계로 맞춘다.
        private static string NormalizeSoundId(ReadOnlySpan<char> id, bool extended)
        {
            if (extended && id.Length == 3 && id[0] == '0')
            {
                id = id.Slice(1);
            }

            return id.ToString();
        }

        // 노트 수천 개를 파싱할 때 동일 사운드 ID("01" 등)를 매번 string으로 할당하지 않기 위한 Span 키 패킹.
        private static string GetOrInternSoundId(ReadOnlySpan<char> id, bool extended, Dictionary<long, string> pool)
        {
            if (extended && id.Length == 3 && id[0] == '0')
            {
                id = id.Slice(1);
            }

            if (id.Length is >= 1 and <= 3 && id[0] <= 0x7F && (id.Length < 2 || id[1] <= 0x7F) && (id.Length < 3 || id[2] <= 0x7F))
            {
                long key = id.Length;
                for (int i = 0; i < id.Length; i++)
                {
                    char c = id[i];
                    if (c is >= 'a' and <= 'z')
                    {
                        c = (char)(c - 'a' + 'A');
                    }

                    key = (key << 8) | c;
                }

                if (pool.TryGetValue(key, out string? existing))
                {
                    return existing;
                }

                string created = id.ToString();
                pool[key] = created;
                return created;
            }

            return id.ToString();
        }

        // 정의(#BPMxx / #STOPxx)의 ID가 전부 두 글자인가. iBMSC 계열 편집기는 #WAV001 차트에서도 채널 08/09를 두 글자로 저장한다.
        private static bool HasOnlyTwoCharIds(List<(string RawId, double Value)> definitions)
        {
            foreach ((string rawId, double _) in definitions)
            {
                if (rawId.Length != 2)
                {
                    return false;
                }
            }

            return definitions.Count > 0;
        }

        // 채널 08/09 줄의 값 하나가 몇 글자인가. 나눠떨어지지 않으면 0(줄을 무시).
        private static int ReferenceTokenWidth(int dataLength, int chunkWidth, bool preferTwoDigits)
        {
            if (dataLength == 0)
            {
                return 0;
            }

            if (preferTwoDigits && dataLength % 2 == 0)
            {
                return 2;
            }

            if (dataLength % chunkWidth == 0)
            {
                return chunkWidth;
            }

            return dataLength % 2 == 0 ? 2 : 0;
        }

        private static bool IsPlayableBmsChannel(int channel)
        {
            return (channel is (>= 11 and <= 16) or 18 or 19)
                || (channel is (>= 21 and <= 26) or 28 or 29)
                || (channel is (>= 51 and <= 56) or 58 or 59)
                || (channel is (>= 61 and <= 66) or 68 or 69);
        }

        private static bool IsAsciiAlphaNumeric(ReadOnlySpan<char> span)
        {
            if (span.IsEmpty)
            {
                return false;
            }

            for (int i = 0; i < span.Length; i++)
            {
                char c = span[i];
                bool ok = (c is >= '0' and <= '9') || (c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z');
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsZeroSoundChunk(ReadOnlySpan<char> chunk)
        {
            for (int i = 0; i < chunk.Length; i++)
            {
                if (chunk[i] != '0')
                {
                    return false;
                }
            }

            return true;
        }

        // 롱노트 마커는 #WAV 파일명으로 판단한다. 한국어/영어/중국어 키워드를 모두 지원:
        //   #WAV002 hold 시작.wav / #WAV003 hold 끝.wav / #WAV004 hold 开始.wav / #WAV005 hold 结束.wav
        // "홀드 시작"은 DEFLATE·PLATiNA LAB·PUMP IT UP RISE 차트의 표기다. 차트를 옮겨 와도 롱노트로 읽는다.
        private static readonly string[] HoldWords = { "hold", "long", "롱", "홀드", "长", "長" };
        private static readonly string[] HoldStartWords = { "시작", "start", "head", "开始", "開始", "起始", "起点", "头", "頭" };
        private static readonly string[] HoldEndWords = { "끝", "end", "tail", "结束", "終了", "终止", "终点", "尾" };

        private static BmsNoteKind ClassifyNoteKind(string fileName)
        {
            if (!ContainsAny(fileName, HoldWords))
            {
                return BmsNoteKind.Normal;
            }

            return ContainsAny(fileName, HoldStartWords) ? BmsNoteKind.HoldStart
                : ContainsAny(fileName, HoldEndWords) ? BmsNoteKind.HoldEnd
                : BmsNoteKind.Normal;
        }

        private static bool ContainsAny(string text, string[] words)
        {
            foreach (string word in words)
            {
                if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsIgnoredWavExtensionDirective(ReadOnlySpan<char> line)
        {
            return HasDirectivePrefix(line, "#WAVCMD")
                || HasDirectivePrefix(line, "#WAVVOL")
                || HasDirectivePrefix(line, "#WAVPAN");
        }

        private static bool IsIgnoredBpmExtensionDirective(ReadOnlySpan<char> line)
        {
            return HasDirectivePrefix(line, "#BPMMAX")
                || HasDirectivePrefix(line, "#BPMMIN")
                || HasDirectivePrefix(line, "#BPMINFO");
        }

        private static bool HasDirectivePrefix(ReadOnlySpan<char> line, string directive)
        {
            return line.Length >= directive.Length
                && line.Slice(0, directive.Length).Equals(directive.AsSpan(), StringComparison.OrdinalIgnoreCase)
                && (line.Length == directive.Length || char.IsWhiteSpace(line[directive.Length]));
        }

        /// <summary>
        /// 마디 길이·마디 안 위치용 분수. 분모 192 이하로 맞으면 <see cref="ToFraction"/>과 같은 값이고, 안 맞으면(짧은 변박 마디를
        /// 변속으로 다시 나눈 구간 등) 연분수로 더 정확한 값을 찾는다. 구간마다 조금씩 반올림하면 그 오차가 곡 끝까지 쌓인다.
        /// 게임은 BeatInfo를 실수로 나눠 쓰므로(BeatValue·GetTiming) 분모가 커도 된다.
        /// </summary>
        internal static (int Numerator, int Denominator) ToPreciseFraction(double value)
        {
            (int num, int denom) = ToFraction(value);
            const double MaxRatio = 10000.0;
            if (!double.IsFinite(value) || value <= 0 || value >= MaxRatio
                || Math.Abs(value - (double)num / denom) < 1e-7)
            {
                return (num, denom);
            }

            const int MaxDenominator = 50000;
            long prevNum = 1, prevDenom = 0;
            long curNum = (long)Math.Floor(value), curDenom = 1;
            double rest = value - curNum;
            while (rest > 1e-12)
            {
                double inverted = 1.0 / rest;
                double whole = Math.Floor(inverted);
                if (whole * curDenom + prevDenom > MaxDenominator)
                {
                    break;
                }

                long step = (long)whole;
                (prevNum, curNum) = (curNum, step * curNum + prevNum);
                (prevDenom, curDenom) = (curDenom, step * curDenom + prevDenom);
                rest = inverted - whole;
            }

            // 5만분의 1보다 짧은 값 등 연분수가 더 낫지 않으면 원래 값을 쓴다(0은 돌려주지 않는다).
            return curNum > 0 && Math.Abs(value - (double)curNum / curDenom) < Math.Abs(value - (double)num / denom)
                ? ((int)curNum, (int)curDenom)
                : (num, denom);
        }

        internal static (int Numerator, int Denominator) ToFraction(double value, int maxDenominator = 192)
        {
            if (!double.IsFinite(value) || value <= 0)
            {
                return (1, 1);
            }

            if (Math.Abs(value - 1.0) < 1e-6)
            {
                return (1, 1);
            }

            if (maxDenominator < 1)
            {
                maxDenominator = 1;
            }

            const double MaxRatio = 10000.0;
            if (value > MaxRatio)
            {
                value = MaxRatio;
            }

            double minThreshold = 0.5 / maxDenominator;
            if (value <= minThreshold)
            {
                // 경계값(0.5/분모)도 여기서 끝낸다. 아래 반올림은 0.5를 0으로 만들어 후보가 하나도 없게 되고, 그러면 (1, 1)이 되어 버린다.
                return (1, maxDenominator);
            }

            int bestNum = Math.Max(1, (int)Math.Round(value));
            int bestDenom = 1;
            double bestError = Math.Abs(value - bestNum);

            for (int denom = 1; denom <= maxDenominator; denom++)
            {
                long numLong = (long)Math.Round(value * denom);
                if (numLong <= 0 || numLong > int.MaxValue)
                {
                    continue;
                }

                int num = (int)numLong;
                double error = Math.Abs(value - (double)num / denom);
                if (error < bestError - 1e-9)
                {
                    bestError = error;
                    bestNum = num;
                    bestDenom = denom;
                    if (error < 1e-6)
                    {
                        break;
                    }
                }
            }

            int gcd = (int)Gcd(bestNum, bestDenom);
            return (bestNum / gcd, bestDenom / gcd);
        }

        private static long Gcd(long a, long b)
        {
            if (a == 0)
            {
                return Math.Max(b, 1);
            }

            while (b != 0)
            {
                (a, b) = (b, a % b);
            }

            return Math.Max(a, 1);
        }
    }
}
