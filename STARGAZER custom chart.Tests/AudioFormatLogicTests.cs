using System;
using System.IO;
using System.Text;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class AudioFormatLogicTests
    {
        // Ogg 첫 페이지: "OggS" + 버전/플래그/그래뉼/시리얼/순번/CRC(22바이트) + 세그먼트 수 1 + 세그먼트 길이 + 코덱 식별 패킷.
        private static byte[] OggFirstPage(byte[] identificationPacket)
        {
            var page = new byte[27 + 1 + identificationPacket.Length];
            Encoding.ASCII.GetBytes("OggS").CopyTo(page, 0);
            page[26] = 1;
            page[27] = (byte)identificationPacket.Length;
            identificationPacket.CopyTo(page, 28);
            return page;
        }

        private static byte[] Concat(byte[] prefix, string ascii)
        {
            byte[] tail = Encoding.ASCII.GetBytes(ascii);
            var result = new byte[prefix.Length + tail.Length];
            prefix.CopyTo(result, 0);
            tail.CopyTo(result, prefix.Length);
            return result;
        }

        [Fact]
        public void Sniff_DistinguishesOggVorbisOpusAndOther()
        {
            Assert.Equal(SniffedAudioFormat.OggVorbis, AudioFormatLogic.Sniff(OggFirstPage(Concat(new byte[] { 0x01 }, "vorbis\0\0\0\0"))));
            Assert.Equal(SniffedAudioFormat.OggOpus, AudioFormatLogic.Sniff(OggFirstPage(Encoding.ASCII.GetBytes("OpusHead\u0001\u0002"))));
            // "vorbis" 앞이 0x01(식별 헤더 형식 바이트)이 아니면 Vorbis로 단정하지 않는다.
            Assert.Equal(SniffedAudioFormat.OggOther, AudioFormatLogic.Sniff(OggFirstPage(Concat(new byte[] { 0x05 }, "vorbis"))));
            Assert.Equal(SniffedAudioFormat.OggOther, AudioFormatLogic.Sniff(OggFirstPage(Concat(new byte[] { 0x7F }, "FLAC"))));
        }

        [Fact]
        public void Sniff_RecognizesContainerMagics()
        {
            Assert.Equal(SniffedAudioFormat.Flac, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("fLaC\0\0\0\"")));
            Assert.Equal(SniffedAudioFormat.Wav, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("RIFF\0\0\0\0WAVEfmt ")));
            Assert.Equal(SniffedAudioFormat.Aiff, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("FORM\0\0\0\0AIFFCOMM")));
            Assert.Equal(SniffedAudioFormat.Aiff, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("FORM\0\0\0\0AIFCCOMM")));
            Assert.Equal(SniffedAudioFormat.Mpeg, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("ID3\u0004\0")));
            Assert.Equal(SniffedAudioFormat.Mpeg, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xFB, 0x90, 0x64 }));
        }

        [Fact]
        public void Sniff_SeparatesAacAndMp4FromMpegFrames()
        {
            // ADTS(레이어 00)는 11비트 동기만 보면 MPEG로 오인된다.
            Assert.Equal(SniffedAudioFormat.AacAdts, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xF1, 0x50, 0x80 }));
            Assert.Equal(SniffedAudioFormat.AacAdts, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xF9, 0x50, 0x80 }));
            Assert.Equal(SniffedAudioFormat.Mp4, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("\0\0\0 ftypM4A \0\0\0\0")));
            // MPEG 1/2/2.5 Layer III 프레임은 그대로 MPEG.
            Assert.Equal(SniffedAudioFormat.Mpeg, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xFB, 0x90, 0x64 }));
            Assert.Equal(SniffedAudioFormat.Mpeg, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xF3, 0x90, 0x64 }));
            Assert.Equal(SniffedAudioFormat.Mpeg, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xE3, 0x90, 0x64 }));
            // 예약 버전(01)은 프레임으로 보지 않는다.
            Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.Sniff(new byte[] { 0xFF, 0xEB, 0x90, 0x64 }));
        }

        [Fact]
        public void DescribeUncertain_OnlyForAacFamily()
        {
            Assert.NotNull(AudioFormatLogic.DescribeUncertain(SniffedAudioFormat.AacAdts));
            Assert.NotNull(AudioFormatLogic.DescribeUncertain(SniffedAudioFormat.Mp4));
            Assert.Null(AudioFormatLogic.DescribeUncertain(SniffedAudioFormat.Mpeg));
            Assert.Null(AudioFormatLogic.DescribeUncertain(SniffedAudioFormat.OggOpus));
            Assert.Null(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.Mp4));
        }

        [Fact]
        public void Sniff_ReturnsUnknownForShortOrUnrelatedData()
        {
            Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.Sniff(ReadOnlySpan<byte>.Empty));
            Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.Sniff(new byte[] { 0xFF }));
            Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("RIFF\0\0\0\0AVI LIST")));
            Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.Sniff(Encoding.ASCII.GetBytes("\u0089PNG\r\n")));
        }

        [Fact]
        public void DescribeUnsupported_OnlyForOpusAndFlac()
        {
            Assert.NotNull(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.OggOpus));
            Assert.NotNull(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.Flac));
            Assert.Null(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.OggVorbis));
            Assert.Null(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.Mpeg));
            Assert.Null(AudioFormatLogic.DescribeUnsupported(SniffedAudioFormat.Unknown));
        }

        [Theory]
        [InlineData("Mpeg", ".ogg", true)]
        [InlineData("Mpeg", ".MP3", false)]
        [InlineData("OggVorbis", ".ogg", false)]
        [InlineData("OggVorbis", ".mp3", true)]
        [InlineData("Wav", "wav", false)]
        [InlineData("Aiff", ".aif", false)]
        [InlineData("Unknown", ".ogg", false)]
        [InlineData("OggOther", ".mp3", false)]
        [InlineData("Mp4", ".mp3", true)]
        [InlineData("Mp4", ".m4a", false)]
        [InlineData("AacAdts", ".aac", false)]
        [InlineData("AacAdts", ".mp3", true)]
        public void ContradictsExtension_FlagsMismatchesOnly(string formatName, string extension, bool expected)
        {
            var format = Enum.Parse<SniffedAudioFormat>(formatName);
            Assert.Equal(expected, AudioFormatLogic.ContradictsExtension(format, extension));
        }

        [Fact]
        public void SniffFile_ReadsShortEmptyAndSharedWriteFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "sgz_sniff_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string emptyPath = Path.Combine(tempDir, "empty.ogg");
                File.WriteAllBytes(emptyPath, Array.Empty<byte>());
                Assert.Equal(SniffedAudioFormat.Unknown, AudioFormatLogic.SniffFile(emptyPath));

                string vorbisPath = Path.Combine(tempDir, "vorbis.ogg");
                byte[] vorbisHead = OggFirstPage(Concat(new byte[] { 0x01 }, "vorbis\0\0\0\0"));
                File.WriteAllBytes(vorbisPath, vorbisHead);
                Assert.Equal(SniffedAudioFormat.OggVorbis, AudioFormatLogic.SniffFile(vorbisPath));

                string flacSharedPath = Path.Combine(tempDir, "shared.flac");
                using (var writer = new FileStream(flacSharedPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] flacHead = Encoding.ASCII.GetBytes("fLaC\0\0\0\"");
                    writer.Write(flacHead, 0, flacHead.Length);
                    writer.Flush();

                    Assert.Equal(SniffedAudioFormat.Flac, AudioFormatLogic.SniffFile(flacSharedPath));
                }

                string paddedOpusPath = Path.Combine(tempDir, "opus_long.ogg");
                byte[] opusHead = OggFirstPage(Encoding.ASCII.GetBytes("OpusHead\u0001\u0002"));
                var padded = new byte[AudioFormatLogic.SniffLength + 128];
                opusHead.CopyTo(padded, 0);
                File.WriteAllBytes(paddedOpusPath, padded);
                Assert.Equal(SniffedAudioFormat.OggOpus, AudioFormatLogic.SniffFile(paddedOpusPath));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}
