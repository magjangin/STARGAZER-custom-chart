using System;
using System.IO;
using System.Linq;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class BmsChartTests : IDisposable
    {
        private readonly string _tempDir;

        public BmsChartTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sgz_test_bms_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        private string WriteBms(string name, string content)
        {
            string path = Path.Combine(_tempDir, name);
            File.WriteAllText(path, content);
            return path;
        }

        [Fact]
        public void TryParse_ThreeDigitSoundIdsAndHoldClassification_Works()
        {
            string path = WriteBms("extended.bms", string.Join("\n",
                "#BPM 180",
                "#BPM01 240",
                "#WAV001 normal.wav",
                "#WAV002 hold 시작.wav",
                "#WAV003 hold 끝.wav",
                "#WAV004 hold 开始.wav",
                "#WAV005 hold 结束.wav",
                "#WAV006 hold 開始.wav",
                "#WAV007 hold 終了.wav",
                "#00016:001000000",
                "#00112:002003",
                "#00113:004005",
                "#00114:006007"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(180d, chart!.Bpm);
            Assert.Equal(BmsNoteKind.Normal, chart.SoundKinds["01"]);
            Assert.Equal(BmsNoteKind.HoldStart, chart.SoundKinds["02"]);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.SoundKinds["03"]);
            Assert.Equal(BmsNoteKind.HoldStart, chart.SoundKinds["04"]);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.SoundKinds["05"]);
            Assert.Equal(BmsNoteKind.HoldStart, chart.SoundKinds["06"]);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.SoundKinds["07"]);

            Assert.Equal(2, chart.Measures.Count);
            Assert.Single(chart.Measures[0].Notes);
            Assert.Equal("01", chart.Measures[0].Notes[0].SoundId);
            Assert.Equal(0, chart.Measures[0].Notes[0].BeatNumerator);
            Assert.Equal(6, chart.Measures[1].Notes.Count);
        }

        [Fact]
        public void TryParse_FillsEmptyMeasuresBetweenZeroAndMax()
        {
            string path = WriteBms("sparse.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 tap.wav",
                "#00316:0100"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(4, chart!.Measures.Count);
            Assert.Empty(chart.Measures[0].Notes);
            Assert.Empty(chart.Measures[1].Notes);
            Assert.Empty(chart.Measures[2].Notes);
            Assert.Single(chart.Measures[3].Notes);
        }

        [Fact]
        public void TryParse_Channel02MeasureLength_ScalesLengthRatioAndBeatPositions()
        {
            string path = WriteBms("time_sig.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 tap.wav",
                "#00002:0.75",
                "#00016:010101"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Empty(chart!.Warnings);
            Assert.Single(chart.Measures);
            Assert.Equal(0.75d, chart.Measures[0].LengthRatio, 6);
            Assert.Equal(3, chart.Measures[0].Notes.Count);
            // 3/4 마디(3비트)를 3등분하면 박자 위치는 0, 1, 2
            Assert.Equal(0, chart.Measures[0].Notes[0].BeatNumerator);
            Assert.Equal(1, chart.Measures[0].Notes[0].BeatDenominator);
            Assert.Equal(1, chart.Measures[0].Notes[1].BeatNumerator);
            Assert.Equal(1, chart.Measures[0].Notes[1].BeatDenominator);
            Assert.Equal(2, chart.Measures[0].Notes[2].BeatNumerator);
            Assert.Equal(1, chart.Measures[0].Notes[2].BeatDenominator);
        }

        [Fact]
        public void TryParse_UnsupportedChannelsAndSpacelessBpm_RecordWarnings()
        {
            string path = WriteBms("warn.bms", string.Join("\n",
                "#BPM140",
                "#WAV01 tap.wav",
                "#00009:01",
                "#00016:0100"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(120d, chart!.Bpm);
            Assert.Equal(2, chart.Warnings.Count);
        }

        [Fact]
        public void TryParse_LnObj_ConvertsToHoldStartAndEnd()
        {
            string path = WriteBms("lnobj.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 normal.wav",
                "#WAV02 dummy.wav",
                "#LNOBJ 02",
                "#00016:01000200"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(2, chart.Measures[0].Notes.Count);

            BmsNoteEvent startNote = chart.Measures[0].Notes[0];
            BmsNoteEvent endNote = chart.Measures[0].Notes[1];

            Assert.Equal(BmsNoteKind.HoldStart, startNote.Kind);
            Assert.Equal("01", startNote.SoundId);
            Assert.Equal(BmsNoteKind.HoldEnd, endNote.Kind);
            Assert.Equal("02", endNote.SoundId);
        }

        [Fact]
        public void TryParse_LnChannels_ConvertsToMappedChannelHoldPairs()
        {
            string path = WriteBms("lnchannels.bms", string.Join("\n",
                "#BPM 160",
                "#WAV01 tap.wav",
                "#00056:01000100")); // 56 -> 16 (4번 레인)

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(2, chart.Measures[0].Notes.Count);

            BmsNoteEvent startNote = chart.Measures[0].Notes[0];
            BmsNoteEvent endNote = chart.Measures[0].Notes[1];

            Assert.Equal(16, startNote.Channel);
            Assert.Equal(BmsNoteKind.HoldStart, startNote.Kind);
            Assert.Equal(16, endNote.Channel);
            Assert.Equal(BmsNoteKind.HoldEnd, endNote.Kind);
        }

        [Fact]
        public void TryParse_7KeyAnd2PChannels_NormalizesToCoreGameLanes()
        {
            string path = WriteBms("channels_7k_2p.bms", string.Join("\n",
                "#BPM 160",
                "#WAV01 tap.wav",
                "#00014:01",  // 1P 4번 건반 -> 16 (위)
                "#00015:01",  // 1P 5번 건반 -> 12 (오른쪽)
                "#00018:01",  // 1P 6번 건반 -> 11 (왼쪽)
                "#00019:01",  // 1P 7번 건반 -> 13 (아래)
                "#00026:01",  // 2P 스크래치 -> 16 (위)
                "#00022:01",  // 2P 2번 건반 -> 12 (오른쪽)
                "#00066:01000100")); // 2P LN 26 -> 16 홀드 페어

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(8, chart.Measures[0].Notes.Count);

            // 1P 확장 건반 검증
            Assert.Contains(chart.Measures[0].Notes, n => n.Channel == 16 && n.Kind == BmsNoteKind.Normal);
            Assert.Contains(chart.Measures[0].Notes, n => n.Channel == 12 && n.Kind == BmsNoteKind.Normal);
            Assert.Contains(chart.Measures[0].Notes, n => n.Channel == 11 && n.Kind == BmsNoteKind.Normal);
            Assert.Contains(chart.Measures[0].Notes, n => n.Channel == 13 && n.Kind == BmsNoteKind.Normal);

            // 2P LN 검증 (66 -> 26 -> 16)
            var lnNotes = chart.Measures[0].Notes.Where(n => n.Channel == 16 && n.Kind != BmsNoteKind.Normal).ToList();
            Assert.Equal(2, lnNotes.Count);
            Assert.Equal(BmsNoteKind.HoldStart, lnNotes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, lnNotes[1].Kind);
        }

        [Fact]
        public void TryParse_Channel03And08_AppliesMeasureBpm()
        {
            string path = WriteBms("bpm_changes.bms", string.Join("\n",
                "#BPM 120",
                "#BPM01 200",
                "#WAV01 tap.wav",
                "#00016:0100",
                "#00103:96",       // 0x96 = 150 BPM
                "#00116:0100",
                "#00208:01",       // #BPM01 = 200 BPM
                "#00216:0100",
                "#00316:0100"));    // 3번 마디는 2번 마디의 200 BPM 지속

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(4, chart!.Measures.Count);
            Assert.Equal(120.0, chart.Measures[0].Bpm);
            Assert.Equal(150.0, chart.Measures[1].Bpm);
            Assert.Equal(200.0, chart.Measures[2].Bpm);
            Assert.Equal(200.0, chart.Measures[3].Bpm);
        }

        [Fact]
        public void TryGetOrParse_HotReloadsWhenFileTimestampChanges()
        {
            string path = WriteBms("reload.bms", "#BPM 120\n#WAV01 a.wav\n#00016:01");
            BmsChart? first = BmsChart.TryGetOrParse(path);
            Assert.NotNull(first);
            Assert.Equal(120d, first!.Bpm);

            File.WriteAllText(path, "#BPM 175\n#WAV01 a.wav\n#00016:01");
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(2));

            BmsChart? second = BmsChart.TryGetOrParse(path);
            Assert.NotNull(second);
            Assert.Equal(175d, second!.Bpm);
        }

        [Fact]
        public void TryParse_EmptyOrHeaderOnlyChart_ReturnsNoMeasures()
        {
            string path = WriteBms("empty.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 tap.wav",
                "#00001:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Empty(chart!.Measures);
        }

        [Fact]
        public void TryParse_OutOfOrderLnMeasuresAndCollidingNormalizedLnChannels_PairsCorrectly()
        {
            // 마디 1이 마디 0보다 먼저 적혀 있고, 51(1P 1번)과 58(1P 6번) 모두 정규화 레인 11에 매핑되지만
            // 각 원본 LN 채널별로 독립적으로 마디·박자 순 HoldStart/HoldEnd가 짝지어져야 한다.
            string path = WriteBms("ln_order_and_collision.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 tap.wav",
                "#00151:0100",     // 채널 51 끝 (마디 1, beat 0)
                "#00051:0001",     // 채널 51 시작 (마디 0, beat 2)
                "#00058:01000100")); // 채널 58 시작/끝 (마디 0, beat 0 & 2)

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);

            var m0Notes = chart.Measures[0].Notes.OrderBy(n => (double)n.BeatNumerator / n.BeatDenominator).ToList();
            Assert.Equal(3, m0Notes.Count);
            // 마디 0 beat 0: 채널 58 시작
            Assert.Equal(BmsNoteKind.HoldStart, m0Notes[0].Kind);
            // 마디 0 beat 2: 채널 51 시작 + 채널 58 끝 (둘 다 레인 11)
            Assert.Contains(m0Notes.Skip(1), n => n.Kind == BmsNoteKind.HoldStart);
            Assert.Contains(m0Notes.Skip(1), n => n.Kind == BmsNoteKind.HoldEnd);

            // 마디 1 beat 0: 채널 51 끝
            Assert.Single(chart.Measures[1].Notes);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.Measures[1].Notes[0].Kind);
        }

        [Fact]
        public void TryParse_LnObj_ConsecutiveOrphan_DoesNotCorruptEarlierNormalNote()
        {
            // 01(일반), 01(일반), 02(LNOBJ 끝), 02(연속 고아 LNOBJ)
            // 두 번째 02가 첫 번째 01까지 거슬러 올라가 HoldStart로 바꾸면 안 된다.
            string path = WriteBms("lnobj_orphan.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 normal.wav",
                "#WAV02 end.wav",
                "#LNOBJ 02",
                "#00016:01010202"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var notes = chart!.Measures[0].Notes;
            Assert.Equal(4, notes.Count);
            Assert.Equal(BmsNoteKind.Normal, notes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldStart, notes[1].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, notes[2].Kind);
            Assert.Equal(BmsNoteKind.Normal, notes[3].Kind);
        }

        [Fact]
        public void TryGetOrParse_ClearCache_ForcesFreshParse()
        {
            string path = WriteBms("clear_cache.bms", "#BPM 130\n#WAV01 a.wav\n#00016:01");
            BmsChart? first = BmsChart.TryGetOrParse(path);
            BmsChart? cached = BmsChart.TryGetOrParse(path);
            Assert.NotNull(first);
            Assert.Same(first, cached);

            BmsChart.ClearCache();
            BmsChart? afterClear = BmsChart.TryGetOrParse(path);
            Assert.NotNull(afterClear);
            Assert.NotSame(first, afterClear);
        }

        [Fact]
        public void TryParse_LnObj_GroupsByOriginalChannelAndRequiresWhitespaceAfterDirective()
        {
            // 채널 11과 채널 18(모두 정규화 레인 11로 매핑)이 엇갈릴 때
            // 채널 18의 #LNOBJ 마커가 채널 11의 일반 노트를 HoldStart로 승격하면 안 된다.
            // 또한 #LNOBJFOO 같은 접두사 오인식을 무시해야 한다.
            string path = WriteBms("lnobj_cross_channel.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 normal.wav",
                "#WAV02 lnend.wav",
                "#WAV03 other.wav",
                "#LNOBJ 02",
                "#LNOBJFOO 03",
                "#00011:01000000",
                "#00018:00020000",
                "#00011:00000300"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var notes = chart!.Measures[0].Notes;
            Assert.Equal(3, notes.Count);
            Assert.All(notes, n => Assert.Equal(BmsNoteKind.Normal, n.Kind));
        }

        [Fact]
        public void TryParse_BeatSortedBpm_ExtendedCh08_AndNoTrailingEmptyMeasures()
        {
            // 마디 1에 박자 슬롯 0.5(#00103:0096 = 150)가 슬롯 0.0(#00108:001000 = 200)보다 파일상 먼저 적혀 있어도
            // 박자 순으로 정렬해 슬롯 0.5의 150 BPM이 최종 적용되어야 한다.
            // 또한 마지막 노트(마디 1) 뒤의 고아 ch 02/03/08 줄(#09902/#09903/#09908)이 빈 마디를 부풀리면 안 된다.
            string path = WriteBms("bpm_sort_extended_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM001 200",
                "#WAV001 tap.wav",
                "#00016:001",
                "#00103:0096",
                "#00108:001000",
                "#00116:001",
                "#09902:0.5",
                "#09903:78",
                "#09908:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(120.0, chart.Measures[0].Bpm);
            Assert.Equal(150.0, chart.Measures[1].Bpm);
        }

        [Fact]
        public void TryParse_RejectsNonFiniteBpmAndRatio_AndClampsTinyFraction()
        {
            string path = WriteBms("nonfinite_and_tiny.bms", string.Join("\n",
                "#BPM Infinity",
                "#BPM01 NaN",
                "#WAV01 tap.wav",
                "#00002:Infinity",
                "#00102:0.001",
                "#00116:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(120.0, chart!.Bpm);
            Assert.Equal(1.0, chart.Measures[0].LengthRatio);
            Assert.Equal(0.001, chart.Measures[1].LengthRatio, 6);

            (int tinyNum, int tinyDenom) = BmsChart.ToFraction(0.001);
            Assert.Equal((1, 192), (tinyNum, tinyDenom));
            Assert.Equal((1, 1), BmsChart.ToFraction(double.PositiveInfinity));
            Assert.Equal((1, 1), BmsChart.ToFraction(-1.0));
        }

        [Fact]
        public void TryParse_IgnoresWavCmdPrefixAndNonPlayableChannels()
        {
            string path = WriteBms("wavcmd_and_bga.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 tap.wav",
                "#WAVCMD 00 01 60",
                "#00016:0100",
                "#09904:01",
                "#09931:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            // #WAVCMD가 3자리 확장 포맷으로 오판되지 않아 2자리 노트가 정상 파싱되고,
            // 마디 99의 BGA(04)/비가시(31) 채널이 꼬리 빈 마디를 부풀리지 않아야 한다.
            Assert.Single(chart!.Measures);
            Assert.Single(chart.Measures[0].Notes);
        }

        [Fact]
        public void TryParse_BgaOnlyChart_ReturnsNoMeasures()
        {
            string path = WriteBms("bga_only.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 bg.bmp",
                "#00004:01",
                "#00031:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Empty(chart!.Measures);
        }

        [Fact]
        public void TryParse_ExtendedChartWith2DigitChannel08_ParsesSixCharLineAsTwoDigitSlots()
        {
            string path = WriteBms("ext_2digit_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM01 180",
                "#BPM02 210",
                "#WAV001 tap.wav",
                "#00008:010002",
                "#00016:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(210.0, chart.Measures[0].Bpm);
        }

        [Fact]
        public void TryGetOrParse_InvalidPath_ReturnsNullWithoutThrowing()
        {
            Assert.Null(BmsChart.TryGetOrParse(string.Empty));
            Assert.Null(BmsChart.TryGetOrParse("bad\0path.bms"));
        }

        [Fact]
        public void TryParse_WavExtensionDirectivesAndBpmMax_DoNotFlipExtendedMode()
        {
            string path = WriteBms("wavvol_bpmmax.bms", string.Join("\n",
                "#BPM 140",
                "#BPM01 180",
                "#BPMMAX 220",
                "#WAV01 tap.wav",
                "#WAVVOL 01 80",
                "#WAVPAN 01 0",
                "#WAVCMD 00 01 60",
                "#WAVBAR",
                "#00008:0100",
                "#00016:0100"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Single(chart.Measures[0].Notes);
            Assert.Equal("01", chart.Measures[0].Notes[0].SoundId);
            Assert.Equal(180.0, chart.Measures[0].Bpm);
        }

        [Fact]
        public void TryParse_MultipleLnObj_AndUnpairedLnChannelAndRandom_WorkWithWarnings()
        {
            string path = WriteBms("multi_lnobj_unpaired.bms", string.Join("\n",
                "#BPM 150",
                "#RANDOM 2",
                "#IF 1",
                "#WAV01 a.wav",
                "#WAV02 b.wav",
                "#WAV03 c.wav",
                "#LNOBJ 02",
                "#LNOBJ 03",
                "#00011:01020103",
                "#00052:01",
                "#ENDIF"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var ch11 = chart!.Measures[0].Notes.Where(n => n.Channel == 11).ToList();
            Assert.Equal(4, ch11.Count);
            Assert.Equal(BmsNoteKind.HoldStart, ch11[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, ch11[1].Kind);
            Assert.Equal(BmsNoteKind.HoldStart, ch11[2].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, ch11[3].Kind);

            // 홀수 개 LN 채널 노트는 마지막 홀드 시작이 일반 노트로 내려가고 경고가 남는다.
            var ch12 = chart.Measures[0].Notes.Where(n => n.Channel == 12).ToList();
            Assert.Single(ch12);
            Assert.Equal(BmsNoteKind.Normal, ch12[0].Kind);
            Assert.Contains(chart.Warnings, w => w.Contains("홀수"));
            Assert.Contains(chart.Warnings, w => w.Contains("#RANDOM"));
        }

        [Fact]
        public void TryParse_SimultaneousBeatLnObj_PreservesInsertionOrder()
        {
            string path = WriteBms("simultaneous_lnobj.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 normal.wav",
                "#WAV02 end.wav",
                "#LNOBJ 02",
                "#00016:0100",
                "#00016:0200"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            var notes = chart!.Measures[0].Notes;
            Assert.Equal(2, notes.Count);
            Assert.Equal(BmsNoteKind.HoldStart, notes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, notes[1].Kind);
        }

        [Fact]
        public void TryParse_ExcludesUnmappedChannels17And27_FromMeasures()
        {
            string path = WriteBms("unmapped_17_27.bms", string.Join("\n",
                "#BPM 140",
                "#WAV01 a.wav",
                "#00016:01",
                "#01017:01",
                "#01027:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
        }

        [Fact]
        public void TryGetOrParse_InvalidatesStaleCacheWhenReplacedWithOversizedFile()
        {
            string path = WriteBms("shrink_oversize.bms", "#BPM 140\n#WAV01 a.wav\n#00016:01");
            BmsChart? first = BmsChart.TryGetOrParse(path);
            Assert.NotNull(first);

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            Assert.Null(BmsChart.TryGetOrParse(path));
        }

        [Fact]
        public void TryParse_ExtendedChartWithBpmMaxAnd2DigitChannel08_PreservesTwoDigitWidth()
        {
            string path = WriteBms("ext_bpmmax_ch08.bms", string.Join("\n",
                "#BPM 120",
                "#BPM01 180",
                "#BPM02 210",
                "#BPMMAX 220",
                "#BPMMIN 100",
                "#WAV001 tap.wav",
                "#00008:010002",
                "#00016:001"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures);
            Assert.Equal(210.0, chart.Measures[0].Bpm);
        }

        [Fact]
        public void TryParse_WavHoldPairWithMatchingLnObj_PreservesValidHoldEnd()
        {
            string path = WriteBms("wav_hold_with_lnobj.bms", string.Join("\n",
                "#BPM 150",
                "#WAV01 hold 시작.wav",
                "#WAV02 hold 끝.wav",
                "#LNOBJ 02",
                "#00016:01020000",
                "#00116:02000000"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(2, chart!.Measures.Count);
            Assert.Equal(2, chart.Measures[0].Notes.Count);
            Assert.Equal(BmsNoteKind.HoldStart, chart.Measures[0].Notes[0].Kind);
            Assert.Equal(BmsNoteKind.HoldEnd, chart.Measures[0].Notes[1].Kind);
            // 마디 1의 단독 #WAV02 고아만 Normal로 정리되고, 마디 0의 유효 HoldStart-HoldEnd 쌍은 유지돼야 한다.
            Assert.Single(chart.Measures[1].Notes);
            Assert.Equal(BmsNoteKind.Normal, chart.Measures[1].Notes[0].Kind);
        }

        [Fact]
        public void TryParse_WidthMismatchedDataLine_IsWarnedNotSilentlyDropped()
        {
            string path = WriteBms("width_mismatch.bms", string.Join("\n",
                "#BPM 120",
                "#WAV001 a.wav",
                "#00016:001000",
                "#00112:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Single(chart!.Measures[0].Notes);
            Assert.Contains(chart.Warnings, w => w.Contains("배수가 아닌 줄 1개"));
        }

        [Fact]
        public void TryParse_SingleMidMeasureBpmChange_IsWarned()
        {
            string path = WriteBms("mid_bpm.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                "#00003:0096",
                "#00016:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Equal(150d, chart!.Measures[0].Bpm);
            Assert.Contains(chart.Warnings, w => w.Contains("마디 중간"));
        }

        [Theory]
        [InlineData("#SETRANDOM 1")]
        [InlineData("#SWITCH 2")]
        [InlineData("#ELSEIF 2")]
        [InlineData("#ENDRANDOM")]
        public void TryParse_ExtendedFlowControlDirectives_AreWarned(string directive)
        {
            string path = WriteBms("flow.bms", string.Join("\n",
                "#BPM 120",
                "#WAV01 a.wav",
                directive,
                "#00016:01"));

            BmsChart? chart = BmsChart.TryParse(path);

            Assert.NotNull(chart);
            Assert.Contains(chart!.Warnings, w => w.Contains("#RANDOM/#IF"));
        }
    }
}
