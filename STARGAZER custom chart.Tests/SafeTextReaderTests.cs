using System;
using System.IO;
using System.Text;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class SafeTextReaderTests : IDisposable
    {
        private readonly string _tempDir;

        public SafeTextReaderTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sgz_test_str_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            SafeTextReader.EnsureInitialized();
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void ReadAllLines_Utf8Bom_StripsBomFromFirstLine()
        {
            string path = Path.Combine(_tempDir, "bom.bms");
            byte[] utf8Bytes = Encoding.UTF8.GetBytes("#BPM 150\n#WAV01 kick.wav");
            byte[] withBom = new byte[3 + utf8Bytes.Length];
            withBom[0] = 0xEF;
            withBom[1] = 0xBB;
            withBom[2] = 0xBF;
            Buffer.BlockCopy(utf8Bytes, 0, withBom, 3, utf8Bytes.Length);
            File.WriteAllBytes(path, withBom);

            string[] lines = SafeTextReader.ReadAllLines(path);

            Assert.Equal(2, lines.Length);
            Assert.Equal("#BPM 150", lines[0]);
            Assert.Equal("#WAV01 kick.wav", lines[1]);
        }

        [Fact]
        public void ReadAllLines_Utf16LeBom_DecodesCorrectly()
        {
            string path = Path.Combine(_tempDir, "utf16le.txt");
            File.WriteAllText(path, "제목 : 별빛\nartist = Star", Encoding.Unicode);

            string[] lines = SafeTextReader.ReadAllLines(path);

            Assert.Equal(2, lines.Length);
            Assert.Equal("제목 : 별빛", lines[0]);
            Assert.Equal("artist = Star", lines[1]);
        }

        [Fact]
        public void ReadAllLines_Gb18030Fallback_DecodesSimplifiedChinese()
        {
            string path = Path.Combine(_tempDir, "gb18030.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding gb18030 = Encoding.GetEncoding("GB18030");
            File.WriteAllBytes(path, gb18030.GetBytes("曲名 : 星海\n艺术家 : 华英王"));

            string[] lines = SafeTextReader.ReadAllLines(path);

            Assert.Equal(2, lines.Length);
            Assert.Equal("曲名 : 星海", lines[0]);
            Assert.Equal("艺术家 : 华英王", lines[1]);
        }

        [Fact]
        public void ReadAllLines_MissingFile_ReturnsEmpty()
        {
            string[] lines = SafeTextReader.ReadAllLines(Path.Combine(_tempDir, "missing.txt"));
            Assert.Empty(lines);
        }

        [Fact]
        public void EnumerateLines_YieldsLinesLazilyAndStopsEarly()
        {
            string path = Path.Combine(_tempDir, "lazy.txt");
            File.WriteAllText(path, "line1\nline2\nline3\nline4\nline5");

            var read = new System.Collections.Generic.List<string>();
            foreach (string line in SafeTextReader.EnumerateLines(path))
            {
                read.Add(line);
                if (read.Count >= 2)
                {
                    break;
                }
            }

            Assert.Equal(2, read.Count);
            Assert.Equal("line1", read[0]);
            Assert.Equal("line2", read[1]);
        }

        [Fact]
        public void EnumerateLines_Utf8Bom_StripsBomFromFirstLine()
        {
            string path = Path.Combine(_tempDir, "lazy_bom.bms");
            byte[] utf8Bytes = Encoding.UTF8.GetBytes("#TITLE Star\n#ARTIST Hwa");
            byte[] withBom = new byte[3 + utf8Bytes.Length];
            withBom[0] = 0xEF;
            withBom[1] = 0xBB;
            withBom[2] = 0xBF;
            Buffer.BlockCopy(utf8Bytes, 0, withBom, 3, utf8Bytes.Length);
            File.WriteAllBytes(path, withBom);

            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.Equal("#TITLE Star", lines[0]);
            Assert.Equal("#ARTIST Hwa", lines[1]);
        }

        [Fact]
        public void EnumerateLines_AllowsConcurrentWriteAndDeleteShare()
        {
            string path = Path.Combine(_tempDir, "shared_delete.txt");
            File.WriteAllText(path, "alpha\nbeta");

            using var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.Equal("alpha", lines[0]);
            Assert.Equal("beta", lines[1]);
        }

        [Fact]
        public void EnumerateLines_Gb18030Fallback_StreamsDecodedLines()
        {
            string path = Path.Combine(_tempDir, "lazy_gb18030.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding gb18030 = Encoding.GetEncoding("GB18030");
            File.WriteAllBytes(path, gb18030.GetBytes("曲名 : 星海\n艺术家 : 华英王"));

            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.Equal("曲名 : 星海", lines[0]);
            Assert.Equal("艺术家 : 华英王", lines[1]);
        }

        [Fact]
        public void EnumerateLines_Utf8MultibyteAcrossProbeBoundary_DecodesCorrectly()
        {
            string path = Path.Combine(_tempDir, "utf8_boundary.bms");
            // 8192바이트 프리뷰 경계에 3바이트 UTF-8 한글 문자가 걸치도록 구성
            string padding = new string('a', 8190);
            string content = padding + "별빛\n#TITLE 별빛";
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(content));

            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.EndsWith("별빛", lines[0]);
            Assert.Equal("#TITLE 별빛", lines[1]);
        }

        [Fact]
        public void ReadAllLinesAndEnumerateLines_Cp949Fallback_DecodesKorean()
        {
            string path = Path.Combine(_tempDir, "cp949.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding cp949 = Encoding.GetEncoding(949);
            File.WriteAllBytes(path, cp949.GetBytes("제목 : 별빛 노래\n아티스트 : 화영왕"));

            string[] readLines = SafeTextReader.ReadAllLines(path);
            var enumLines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(new[] { "제목 : 별빛 노래", "아티스트 : 화영왕" }, readLines);
            Assert.Equal(readLines, enumLines);
        }

        [Fact]
        public void ReadAllLinesAndEnumerateLines_ShiftJisFallback_DecodesJapanese()
        {
            string path = Path.Combine(_tempDir, "sjis.bms");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding shiftJis = Encoding.GetEncoding(932);
            File.WriteAllBytes(path, shiftJis.GetBytes("#TITLE 夢と星\n#ARTIST テスト"));

            string[] readLines = SafeTextReader.ReadAllLines(path);
            var enumLines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(new[] { "#TITLE 夢と星", "#ARTIST テスト" }, readLines);
            Assert.Equal(readLines, enumLines);
        }

        [Fact]
        public void EnumerateLines_LateNonAsciiAfter8Kb_DetectsCp949WithoutCorruption()
        {
            string path = Path.Combine(_tempDir, "late_cp949.bms");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding cp949 = Encoding.GetEncoding(949);
            string asciiPrefix = new string('a', 9000) + "\n";
            byte[] prefixBytes = Encoding.ASCII.GetBytes(asciiPrefix);
            byte[] koreanBytes = cp949.GetBytes("#TITLE 별빛 노래");
            byte[] combined = new byte[prefixBytes.Length + koreanBytes.Length];
            Buffer.BlockCopy(prefixBytes, 0, combined, 0, prefixBytes.Length);
            Buffer.BlockCopy(koreanBytes, 0, combined, prefixBytes.Length, koreanBytes.Length);
            File.WriteAllBytes(path, combined);

            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.Equal("#TITLE 별빛 노래", lines[1]);
        }

        [Fact]
        public void ReadAllLinesAndEnumerateLines_Utf32LeBom_DecodesCorrectly()
        {
            string path = Path.Combine(_tempDir, "utf32le.txt");
            File.WriteAllText(path, "제목 : 별빛\nartist = Star", Encoding.UTF32);

            string[] readLines = SafeTextReader.ReadAllLines(path);
            var enumLines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(new[] { "제목 : 별빛", "artist = Star" }, readLines);
            Assert.Equal(readLines, enumLines);
        }

        [Fact]
        public void ReadAllLines_CorruptedByteInCp949_UsesHeuristicInsteadOfForcedGb18030()
        {
            string path = Path.Combine(_tempDir, "corrupt_cp949.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding cp949 = Encoding.GetEncoding(949);
            byte[] koBytes = cp949.GetBytes("#TITLE 별빛 노래 가나다라마바사 아자차카타파하\n");
            byte[] combined = new byte[koBytes.Length + 1];
            Buffer.BlockCopy(koBytes, 0, combined, 0, koBytes.Length);
            // 끝부분에 유효하지 않은 단독 선행 바이트(0xFF) 1개 추가해 strict 디코딩 모두 실패 유도
            combined[koBytes.Length] = 0xFF;
            File.WriteAllBytes(path, combined);

            string[] lines = SafeTextReader.ReadAllLines(path);

            Assert.Equal(2, lines.Length);
            Assert.Equal("#TITLE 별빛 노래 가나다라마바사 아자차카타파하", lines[0]);
        }

        [Fact]
        public void EnumerateLines_Gb18030FourByteBoundary_StreamsWithoutCorruption()
        {
            string path = Path.Combine(_tempDir, "gb18030_4byte_boundary.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Encoding gb18030 = Encoding.GetEncoding("GB18030");
            // 8192바이트 경계에 GB18030 4바이트 문자(𠀀 U+20000)가 걸치도록 구성
            string padding = new string('a', 8190);
            string content = padding + "𠀀\n#TITLE 星海";
            File.WriteAllBytes(path, gb18030.GetBytes(content));

            var lines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(2, lines.Count);
            Assert.EndsWith("𠀀", lines[0]);
            Assert.Equal("#TITLE 星海", lines[1]);
        }

        [Fact]
        public void ReadAllLinesAndEnumerateLines_Utf32BeBom_DecodesCorrectly()
        {
            string path = Path.Combine(_tempDir, "utf32be.txt");
            var utf32BeWithBom = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
            File.WriteAllText(path, "제목 : 별빛\nartist = Star", utf32BeWithBom);

            string[] readLines = SafeTextReader.ReadAllLines(path);
            var enumLines = new System.Collections.Generic.List<string>(SafeTextReader.EnumerateLines(path));

            Assert.Equal(new[] { "제목 : 별빛", "artist = Star" }, readLines);
            Assert.Equal(readLines, enumLines);
        }

        [Fact]
        public void EnumerateLines_OversizedOrMissingFile_ReturnsEmptyWithoutThrowing()
        {
            Assert.Empty(SafeTextReader.EnumerateLines(Path.Combine(_tempDir, "does_not_exist.txt")));

            string bigPath = Path.Combine(_tempDir, "too_big.txt");
            using (var stream = new FileStream(bigPath, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            Assert.Empty(SafeTextReader.EnumerateLines(bigPath));
        }

        [Fact]
        public void WriteAllTextAtomic_WritesUtf8WithoutBom_OverwritesAndLeavesNoTempFile()
        {
            string path = Path.Combine(_tempDir, "atomic_config.txt");
            SafeTextReader.WriteAllTextAtomic(path, "첫 줄=값");

            byte[] firstBytes = File.ReadAllBytes(path);
            Assert.False(firstBytes.Length >= 3 && firstBytes[0] == 0xEF && firstBytes[1] == 0xBB && firstBytes[2] == 0xBF);
            Assert.Equal("첫 줄=값", Encoding.UTF8.GetString(firstBytes));
            Assert.False(File.Exists(path + ".tmp"));

            SafeTextReader.WriteAllTextAtomic(path, "새 내용");
            Assert.Equal("새 내용", File.ReadAllText(path, Encoding.UTF8));
            Assert.False(File.Exists(path + ".tmp"));
        }

        [Fact]
        public void WriteAllTextAtomic_CreatesMissingParentDir_AndLeavesNoTmpFiles()
        {
            string nestedDir = Path.Combine(_tempDir, "nested", "sub");
            string path = Path.Combine(nestedDir, "stamp.txt");
            SafeTextReader.WriteAllTextAtomic(path, "ok");

            Assert.Equal("ok", File.ReadAllText(path, Encoding.UTF8));
            Assert.Empty(Directory.GetFiles(nestedDir, "*.tmp"));
        }

        [Fact]
        public void ReadAllTextShared_ReadsWithWriteHandleOpen_AndRejectsOversizedFile()
        {
            string path = Path.Combine(_tempDir, "shared.txt");
            using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] bytes = Encoding.UTF8.GetBytes("hello");
                writer.Write(bytes, 0, bytes.Length);
                writer.Flush();

                Assert.Equal("hello", SafeTextReader.ReadAllTextShared(path));
            }

            string bigPath = Path.Combine(_tempDir, "shared_big.txt");
            using (var stream = new FileStream(bigPath, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            Assert.Throws<InvalidDataException>(() => SafeTextReader.ReadAllTextShared(bigPath));
        }

        [Fact]
        public void ReadStreamChunk_ReadsOffsetAndStopsAtEof()
        {
            string path = Path.Combine(_tempDir, "chunk.bin");
            byte[] payload = { 1, 2, 3, 4, 5 };
            File.WriteAllBytes(path, payload);

            var buffer = new byte[10];
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int read = SafeTextReader.ReadStreamChunk(stream, buffer, offset: 2, maxCount: 8);
                Assert.Equal(5, read);
                Assert.Equal(new byte[] { 0, 0, 1, 2, 3, 4, 5, 0, 0, 0 }, buffer);
            }
        }
    }
}
