using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace STARGAZER_custom_chart
{
    internal sealed partial class BmsChart
    {
        // BMS 헤더의 #TITLE / #ARTIST만 가볍게 읽는다. info.txt가 없는 앨범이 곡 제목·아티스트를 BMS 파일에서
        // 폴백으로 얻는 데 쓴다. 노트 데이터는 파싱하지 않으므로 앨범 스캔 시점에 불러도 부담이 없다.
        // "#TITLE"만 인정하고 "#SUBTITLE" 같은 접두 변형은 무시한다(대소문자 무시, 키 뒤에 공백/탭 필요).
        // 지연 열거(EnumerateLines)를 사용하고 마디 데이터(#mmmcc:)가 시작되면 즉시 탈출해 대용량 차트 스캔 비용을 최소화한다.
        public static (string? Title, string? Artist) ReadHeaderMetadata(string filePath)
        {
            string? title = null;
            string? artist = null;

            foreach (string rawLine in SafeTextReader.EnumerateLines(filePath))
            {
                ReadOnlySpan<char> line = rawLine.AsSpan().Trim();
                if (line.Length < 7 || line[0] != '#')
                {
                    continue;
                }

                // 마디 데이터(#mmmcc:)가 시작되면 헤더 영역이 끝난 것이므로 조기 탈출.
                // char.IsDigit은 전각·아랍 숫자 등 유니코드 Nd도 참이라, 본 파서(NumberStyles.None)가 마디로 보지 않는 줄에서
                // 헤더 스캔이 먼저 끊길 수 있다. 마디 번호와 같은 ASCII 0~9만 인정한다(char.IsAsciiDigit은 .NET 7+ — Dead End 17).
                if (line.Length >= 7 && line[6] == ':' && IsAsciiDigit(line[1]) && IsAsciiDigit(line[2]) && IsAsciiDigit(line[3]))
                {
                    break;
                }

                if (title is null && TryReadHeaderValue(line, "#TITLE", out string? titleValue))
                {
                    title = titleValue;
                }
                else if (artist is null && TryReadHeaderValue(line, "#ARTIST", out string? artistValue))
                {
                    artist = artistValue;
                }

                if (title is not null && artist is not null)
                {
                    break;
                }
            }

            return (title, artist);
        }

        private static bool IsAsciiDigit(char c) => (uint)(c - '0') <= 9u;

        // 극대 BPM(1e308 등)은 double 나눗셈 60000.0 / bpm이 0에 수렴해 노트가 t=0에 뭉치고 float 변환 시 Infinity가 된다.
        // 순간 변속 기믹을 허용할 만큼 넉넉한 상한(1e12)을 둔다.
        private const double MaxValidBpm = 1e12;

        private static bool IsValidBpm(double bpm)
        {
            if (!double.IsFinite(bpm) || bpm <= 0 || bpm > MaxValidBpm)
            {
                return false;
            }

            double beatMs = 60000.0 / bpm;
            return double.IsFinite(beatMs) && beatMs > 0;
        }

        private static bool TryReadHeaderValue(ReadOnlySpan<char> line, string key, out string? value)
        {
            value = null;
            if (line.Length <= key.Length
                || !line.Slice(0, key.Length).Equals(key.AsSpan(), StringComparison.OrdinalIgnoreCase)
                || !char.IsWhiteSpace(line[key.Length]))
            {
                return false;
            }

            string text = line.Slice(key.Length).Trim().ToString();
            if (text.Length == 0)
            {
                return false;
            }

            value = text;
            return true;
        }

        private static BmsChart? TryParseInternal(string filePath, bool sizeAlreadyChecked)
        {
            // 상한을 넘는 파일은 읽지 않는다(엉뚱한 대용량 파일을 .bms로 두었을 때의 메모리/시간 낭비 방지).
            if (!sizeAlreadyChecked && (!File.Exists(filePath) || SafeTextReader.IsTooLarge(filePath)))
            {
                return null;
            }

            // #RANDOM/#IF 갈래를 풀지 않으면 모든 갈래의 노트가 겹쳐 들어간다(v1.8.6).
            string[] rawLines = BmsControlFlow.Apply(SafeTextReader.ReadAllLines(filePath), out BmsControlFlow.Report branches);
            if (rawLines.Length == 0)
            {
                return new BmsChart();
            }

            ChartDefinitions definitions = ReadDefinitions(rawLines);
            if (branches.HasControlFlow)
            {
                definitions.Warnings.Add(branches.Describe() + ".");
            }

            var ids = new SoundIdTable(definitions);
            var chart = new BmsChart { Bpm = definitions.Bpm, SoundKinds = ids.KindBySoundId };
            chart.Warnings.AddRange(definitions.Warnings);

            MeasureData measures = ReadMeasureData(rawLines, definitions.DataLineIndices, ids, chart.Warnings);
            Dictionary<int, BmsMeasure> measuresByIndex = ReadNotes(rawLines, measures, ids, definitions.Bpm, chart.Warnings);

            if (measures.UndefinedStops > 0)
            {
                chart.Warnings.Add($"#STOPxx 정의가 없는 정지(채널 09) {measures.UndefinedStops}개를 무시했습니다.");
            }

            // 노트가 하나도 없는 빈/주석 전용 파일은 Measures를 비워 둬서 주입부가 0노트 차트로 덮어쓰지 않게 한다.
            if (measuresByIndex.Count == 0)
            {
                return chart;
            }

            PopulateTimelineMeasures(chart, measuresByIndex, measures.LengthRatios, measures.BpmChanges, measures.Stops, definitions.Bpm);
            return chart;
        }
    }
}
