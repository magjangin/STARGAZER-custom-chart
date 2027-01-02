using System;
using System.Collections.Generic;
using System.Globalization;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
        // 채널 02의 MaxMeasureLengthRatio(1000)와 동일하게 상한을 두어 극대 값(#STOP01 1e308 등)으로 인한 비정상 정지 구간을 막는다.
        /// <summary>이름과 값 사이의 빈칸. 전각 공백(일본어·한국어 입력)과 줄바꿈 없는 공백(웹에서 복사)도 빈칸이다.</summary>
        private static readonly char[] Blanks = { ' ', '\t', '\u3000', '\u00A0' };

        private const double MaxStopUnits = 192.0 * MaxMeasureLengthRatio;

        /// <summary>마디 데이터보다 먼저 모두 읽어야 하는 헤더 정의(#WAV·#BPM·#STOP·#LNOBJ)와 마디 데이터 줄 위치.</summary>
        private sealed class ChartDefinitions
        {
            public readonly List<int> DataLineIndices;
            public readonly List<(string RawId, string FileName)> Wavs = new List<(string, string)>();
            public readonly List<(string RawId, double Bpm)> Bpms = new List<(string, double)>();
            public readonly List<(string RawId, double Units)> Stops = new List<(string, double)>();
            public readonly List<string> LnObjIds = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public double Bpm = 120;
            public bool WarnedNoSpaceBpm;

            public ChartDefinitions(int lineCount) => DataLineIndices = new List<int>(lineCount);
        }

        private static ChartDefinitions ReadDefinitions(string[] rawLines)
        {
            var definitions = new ChartDefinitions(rawLines.Length);
            for (int lineIdx = 0; lineIdx < rawLines.Length; lineIdx++)
            {
                ReadOnlySpan<char> line = rawLines[lineIdx].AsSpan().Trim();
                if (line.Length == 0 || line[0] != '#')
                {
                    continue;
                }

                if (HasKey(line, "#WAV") && !IsIgnoredWavExtensionDirective(line))
                {
                    ReadWavDefinition(line.Slice(4), definitions);
                }
                else if (HasKey(line, "#LNOBJ") && char.IsWhiteSpace(line[6]))
                {
                    ReadOnlySpan<char> id = line.Slice(6).Trim();
                    if (!id.IsEmpty)
                    {
                        definitions.LnObjIds.Add(id.ToString());
                    }
                }
                else if (HasKey(line, "#BPM") && !IsIgnoredBpmExtensionDirective(line))
                {
                    ReadBpmDefinition(line.Slice(4), definitions);
                }
                else if (line.Length > 7 && HasKey(line, "#STOP") && !char.IsWhiteSpace(line[5]))
                {
                    ReadStopDefinition(line.Slice(5), definitions);
                }
                // "#mmmcc:data" 최소 길이: # + 3자리 마디 + 2자리 채널 + ':' = 7글자
                else if (line.Length >= 7 && line[6] == ':')
                {
                    definitions.DataLineIndices.Add(lineIdx);
                }
            }

            return definitions;
        }

        /// <summary>줄이 이 지시어로 시작하고 뒤에 글자가 더 있는가.</summary>
        private static bool HasKey(ReadOnlySpan<char> line, string key)
            => line.Length > key.Length && line.Slice(0, key.Length).Equals(key.AsSpan(), StringComparison.OrdinalIgnoreCase);

        private static void ReadWavDefinition(ReadOnlySpan<char> rest, ChartDefinitions definitions)
        {
            int spaceIndex = rest.IndexOfAny(Blanks);
            if (spaceIndex <= 0 || char.IsWhiteSpace(rest[0]))
            {
                return;
            }

            ReadOnlySpan<char> id = rest.Slice(0, spaceIndex).Trim();
            string fileName = rest.Slice(spaceIndex + 1).Trim().ToString();
            if (id.Length is >= 2 and <= 3 && IsAsciiAlphaNumeric(id) && fileName.Length > 0)
            {
                definitions.Wavs.Add((id.ToString(), fileName));
            }
        }

        // 곡 BPM 헤더(#BPM 140) 및 채널 08용 인덱스 BPM 정의(#BPM01 180 / #BPM001 180) 파싱
        private static void ReadBpmDefinition(ReadOnlySpan<char> rest, ChartDefinitions definitions)
        {
            if (char.IsWhiteSpace(rest[0]))
            {
                if (TryParseNumber(rest.Trim(), out double songBpm) && IsValidBpm(songBpm))
                {
                    definitions.Bpm = songBpm;
                }
                return;
            }

            int spaceIndex = rest.IndexOfAny(Blanks);
            if (spaceIndex > 0)
            {
                ReadOnlySpan<char> id = rest.Slice(0, spaceIndex).Trim();
                if (id.Length is >= 2 and <= 3
                    && IsAsciiAlphaNumeric(id)
                    && TryParseNumber(rest.Slice(spaceIndex + 1).Trim(), out double indexedBpm)
                    && IsValidBpm(indexedBpm))
                {
                    definitions.Bpms.Add((id.ToString(), indexedBpm));
                }
                return;
            }

            if (!definitions.WarnedNoSpaceBpm && TryParseNumber(rest, out double spacelessBpm) && double.IsFinite(spacelessBpm))
            {
                definitions.WarnedNoSpaceBpm = true;
                definitions.Warnings.Add("#BPM 헤더에 공백이 없어 무시되었습니다('#BPM 140' 형식만 지원).");
            }
        }

        // 정지 정의(#STOP01 48 / #STOP001 48). 채널 09가 참조하며 1 = 4/4 마디의 1/192이다.
        private static void ReadStopDefinition(ReadOnlySpan<char> rest, ChartDefinitions definitions)
        {
            int spaceIndex = rest.IndexOfAny(Blanks);
            if (spaceIndex is not (2 or 3)
                || !IsAsciiAlphaNumeric(rest.Slice(0, spaceIndex))
                || !TryParseNumber(rest.Slice(spaceIndex + 1).Trim(), out double units)
                || !double.IsFinite(units)
                || units <= 0)
            {
                return;
            }

            string id = rest.Slice(0, spaceIndex).ToString();
            if (units <= MaxStopUnits)
            {
                definitions.Stops.Add((id, units));
            }
            else
            {
                definitions.Warnings.Add($"#STOP{id} 값({units})이 상한({MaxStopUnits})을 넘어 무시했습니다.");
            }
        }

        private static bool TryParseNumber(ReadOnlySpan<char> text, out double value)
            => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        /// <summary>정의에 적힌 ID를 이 차트의 자릿수(2 또는 3글자)로 맞춘 조회표.</summary>
        private sealed class SoundIdTable
        {
            private readonly Dictionary<long, string> _pool = new Dictionary<long, string>();

            // 사용자 규칙: #WAV 헤더의 ID 부분이 3글자면 확장(3자리) 사운드ID 포맷으로 판단한다.
            public readonly bool Extended;
            public readonly bool Prefer2DigitBpm;
            public readonly bool Prefer2DigitStop;
            public readonly Dictionary<string, double> Bpms;
            public readonly Dictionary<string, double> Stops;
            public readonly HashSet<string> LnObjIds;

            // 사운드 ID -> 노트 종류. 롱노트 여부는 ID 번호가 아니라 #WAV 파일명으로 판단한다
            // (예: "hold 시작.wav" / "hold 끝.wav"). 번호를 바꿔도 의미가 유지되도록.
            public readonly Dictionary<string, BmsNoteKind> KindBySoundId;

            public int ChunkWidth => Extended ? 3 : 2;

            public SoundIdTable(ChartDefinitions definitions)
            {
                foreach ((string rawId, _) in definitions.Wavs)
                {
                    Extended |= rawId.Length == 3;
                }

                Prefer2DigitBpm = Extended && HasOnlyTwoCharIds(definitions.Bpms);
                Prefer2DigitStop = Extended && HasOnlyTwoCharIds(definitions.Stops);

                LnObjIds = new HashSet<string>(definitions.LnObjIds.Count, StringComparer.OrdinalIgnoreCase);
                foreach (string rawId in definitions.LnObjIds)
                {
                    LnObjIds.Add(NormalizeSoundId(rawId.AsSpan(), Extended));
                }

                Bpms = new Dictionary<string, double>(definitions.Bpms.Count, StringComparer.OrdinalIgnoreCase);
                foreach ((string rawId, double bpm) in definitions.Bpms)
                {
                    Bpms[NormalizeSoundId(rawId.AsSpan(), Extended)] = bpm;
                }

                Stops = new Dictionary<string, double>(definitions.Stops.Count, StringComparer.OrdinalIgnoreCase);
                foreach ((string rawId, double units) in definitions.Stops)
                {
                    Stops[NormalizeSoundId(rawId.AsSpan(), Extended)] = units;
                }

                KindBySoundId = new Dictionary<string, BmsNoteKind>(definitions.Wavs.Count, StringComparer.OrdinalIgnoreCase);
                foreach ((string rawId, string fileName) in definitions.Wavs)
                {
                    KindBySoundId[Intern(rawId.AsSpan())] = ClassifyNoteKind(fileName);
                }
            }

            public string Intern(ReadOnlySpan<char> rawId) => GetOrInternSoundId(rawId, Extended, _pool);
        }
    }
}
