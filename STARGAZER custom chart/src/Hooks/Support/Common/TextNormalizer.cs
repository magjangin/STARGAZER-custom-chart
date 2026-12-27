using System.Collections.Generic;
using System.Text;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// 글자 표기 차이를 맞추는 규칙(순수 .NET, 단위 테스트 대상). DEFLATE 모드의 같은 이름 파일에서 옮겼다.
    /// <para>
    /// <see cref="string.Normalize()"/>를 쓰지 말 것: MelonLoader가 게임 안에서 띄우는 .NET은 <c>System.Globalization.Invariant = true</c>라
    /// <c>Normalize</c>가 예외도 없이 원문을 그대로 돌려준다. 보통 환경의 테스트는 통과하고 게임 안에서만 동작하지 않는다.
    /// </para>
    /// </summary>
    internal static class TextNormalizer
    {
        private const int HangulBase = 0xAC00, LeadBase = 0x1100, VowelBase = 0x1161, TailBase = 0x11A7;
        private const int LeadCount = 19, VowelCount = 21, TailCount = 28;

        /// <summary>결합 부호 → (바탕 글자, 합친 글자) 쌍을 이어 붙인 문자열. 유니코드 정준 분해표에서 U+0460 앞까지 뽑았다.</summary>
        private static readonly Dictionary<char, string> MarkPairs = new Dictionary<char, string>
        {
            { '\u0300', "AÀEÈIÌOÒUÙaàeèiìoòuùÜǛüǜNǸnǹЕЀИЍеѐиѝ" },
            { '\u0301', "AÁEÉIÍOÓUÚYÝaáeéiíoóuúyýCĆcćLĹlĺNŃnńRŔrŕSŚsśZŹzźÜǗüǘGǴgǵÅǺåǻÆǼæǽØǾøǿ¨΅ΑΆΕΈΗΉΙΊΟΌΥΎΩΏϊΐαάεέηήιίϋΰοόυύωώϒϓГЃКЌгѓкќ" },
            { '\u0302', "AÂEÊIÎOÔUÛaâeêiîoôuûCĈcĉGĜgĝHĤhĥJĴjĵSŜsŝWŴwŵYŶyŷ" },
            { '\u0303', "AÃNÑOÕaãnñoõIĨiĩUŨuũ" },
            { '\u0304', "AĀaāEĒeēIĪiīOŌoōUŪuūÜǕüǖÄǞäǟȦǠȧǡÆǢæǣǪǬǫǭÖȪöȫÕȬõȭȮȰȯȱYȲyȳ" },
            { '\u0306', "AĂaăEĔeĕGĞgğIĬiĭOŎoŏUŬuŭУЎИЙийуў" },
            { '\u0307', "CĊcċEĖeėGĠgġIİZŻzżAȦaȧOȮoȯ" },
            { '\u0308', "AÄEËIÏOÖUÜaäeëiïoöuüyÿYŸΙΪΥΫιϊυϋϒϔЕЁІЇеёії" },
            { '\u030A', "AÅaåUŮuů" },
            { '\u030B', "OŐoőUŰuű" },
            { '\u030C', "CČcčDĎdďEĚeěLĽlľNŇnňRŘrřSŠsšTŤtťZŽzžAǍaǎIǏiǐOǑoǒUǓuǔÜǙüǚGǦgǧKǨkǩƷǮʒǯjǰHȞhȟ" },
            { '\u030F', "AȀaȁEȄeȅIȈiȉOȌoȍRȐrȑUȔuȕ" },
            { '\u0311', "AȂaȃEȆeȇIȊiȋOȎoȏRȒrȓUȖuȗ" },
            { '\u031B', "OƠoơUƯuư" },
            { '\u0326', "SȘsșTȚtț" },
            { '\u0327', "CÇcçGĢgģKĶkķLĻlļNŅnņRŖrŗSŞsşTŢtţEȨeȩ" },
            { '\u0328', "AĄaąEĘeęIĮiįUŲuųOǪoǫ" },
        };

        /// <summary>
        /// macOS가 풀어 쓴 글자(NFD: <c>킥</c> → <c>ㅋ+ㅣ+ㄱ</c> 조합용 자모 3개)를 한 글자로 합칩니다.
        /// 맥에서 만든 곡은 파일 이름도 내용도 이렇게 되어 있어 <c>킥</c>·<c>홀드 시작</c>·<c>제목</c> 같은 판정이 모두 빗나가고 화면 글자도 깨집니다.
        /// 합칠 것이 없는 글은 같은 문자열을 그대로 돌려줍니다.
        /// </summary>
        public static string Compose(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder? composed = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (composed == null)
                {
                    if (i == 0 || !TryComposePair(text[i - 1], c, out char first)) continue;
                    composed = new StringBuilder(text, 0, i, text.Length);
                    composed[i - 1] = first;
                }
                else if (TryComposePair(composed[composed.Length - 1], c, out char merged))
                {
                    composed[composed.Length - 1] = merged;
                }
                else
                {
                    composed.Append(c);
                }
            }
            return composed == null ? text : composed.ToString();
        }

        /// <summary>
        /// 한글·일본어 입력 상태에서 전각으로 들어간 영문·숫자·기호(<c>ｅａｓｙ＝３</c>, <c>：</c>, 전각 공백)를 보통 글자로 바꾸고 자모도 합칩니다.
        /// 사람이 고른 글자 모양을 바꾸므로 설정 키·숫자처럼 <b>판정에만 쓰는 글</b>에 쓰세요.
        /// </summary>
        public static string ToHalfWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder? changed = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char half = c >= '\uFF01' && c <= '\uFF5E' ? (char)(c - 0xFEE0) : c == '\u3000' ? ' ' : c;
                if (half == c) continue;
                changed ??= new StringBuilder(text);
                changed[i] = half;
            }
            return Compose(changed == null ? text : changed.ToString());
        }

        private static bool TryComposePair(char previous, char c, out char composed)
        {
            composed = '\0';
            // 결합 가능 문자(결합 부호 U+0300~036F, 한글 중·종성 자모 U+1161~11C2, 가나 탁점 U+3099/309A) 외
            // 일반 ASCII·완성형 한글·한자·가나는 즉시 반환한다.
            if (c < 0x0300) return false;
            if (c > 0x309A) return false;

            if (c >= VowelBase && c < VowelBase + VowelCount)
            {
                int lead = previous - LeadBase;
                if (lead < 0 || lead >= LeadCount) return false;
                composed = (char)(HangulBase + (lead * VowelCount + (c - VowelBase)) * TailCount);
                return true;
            }

            if (c > TailBase && c < TailBase + TailCount)
            {
                int syllable = previous - HangulBase;
                if (syllable < 0 || syllable >= LeadCount * VowelCount * TailCount || syllable % TailCount != 0) return false;
                composed = (char)(previous + (c - TailBase));
                return true;
            }

            if (c == '\u3099' || c == '\u309A') return TryComposeKana(previous, c == '\u3099', out composed);

            if (c > 0x036F || !MarkPairs.TryGetValue(c, out string? pairs)) return false;
            for (int i = 0; i < pairs.Length; i += 2)
            {
                if (pairs[i] != previous) continue;
                composed = pairs[i + 1];
                return true;
            }
            return false;
        }

        private const string VoicedKana = "かきくけこさしすせそたちつてとはひふへほ", SemiVoicedKana = "はひふへほ";

        /// <summary>탁점(が)·반탁점(ぱ). 히라가나와 가타카나는 같은 순서로 0x60 떨어져 있고, 합친 글자는 바로 뒤(+1, +2)에 온다.</summary>
        private static bool TryComposeKana(char previous, bool voiced, out char composed)
        {
            composed = '\0';
            bool katakana = previous >= '\u30A1' && previous <= '\u30FE';
            char hiragana = katakana ? (char)(previous - 0x60) : previous;
            if (voiced && hiragana == 'う') composed = katakana ? 'ヴ' : 'ゔ';
            else if (voiced && (hiragana == 'ゝ' || VoicedKana.IndexOf(hiragana) >= 0)) composed = (char)(previous + 1);
            else if (!voiced && SemiVoicedKana.IndexOf(hiragana) >= 0) composed = (char)(previous + 2);
            return composed != '\0';
        }
    }
}
