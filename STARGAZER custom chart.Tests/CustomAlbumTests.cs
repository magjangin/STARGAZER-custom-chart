using System;
using System.IO;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class CustomAlbumTests : IDisposable
    {
        private readonly string _tempDir;

        public CustomAlbumTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sgz_test_album_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void TryLoad_NormalizesPathsOnce()
        {
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "music.ogg"), "dummy");
            File.WriteAllText(Path.Combine(_tempDir, "jacket.png"), "dummy");

            // 작업 디렉터리를 바꾸면 병렬 테스트에 영향을 주므로 ".." 세그먼트로 정규화 여부를 본다.
            string unnormalized = Path.Combine(_tempDir, "..", Path.GetFileName(_tempDir));
            CustomAlbum? album = CustomAlbum.TryLoad(unnormalized);

            Assert.NotNull(album);
            Assert.Equal(Path.GetFullPath(_tempDir), album!.DirectoryPath);
            foreach (string? path in new[] { album.MusicPath, album.PreviewPath, album.JacketPath, album.BmsPath })
            {
                Assert.NotNull(path);
                Assert.Equal(Path.GetFullPath(path!), path);
                Assert.DoesNotContain("..", path!, StringComparison.Ordinal);
            }
        }

        // 맥에서 USB로 옮긴 곡 폴더에는 파일마다 "._이름"이 붙는다. 이름순 맨 앞이라 진짜 대신 골라졌다(v1.8.4).
        [Fact]
        public void TryLoad_IgnoresMacSidecarFiles()
        {
            foreach (string name in new[] { "a_cosmic.bms", "track.ogg", "art.png", "readme2.txt" })
            {
                File.WriteAllText(Path.Combine(_tempDir, name), name.EndsWith(".txt", StringComparison.Ordinal) ? "제목 : 진짜" : "x");
                File.WriteAllBytes(Path.Combine(_tempDir, "._" + name), new byte[4096]);
            }

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Equal("a_cosmic.bms", Path.GetFileName(album!.GetBmsPath("cosmic")));
            Assert.Equal("track.ogg", Path.GetFileName(album.MusicPath));
            Assert.Equal("art.png", Path.GetFileName(album.JacketPath));
            Assert.Equal("진짜", album.Info?.Title);
        }

        [Fact]
        public void TryLoad_WithoutMusicCandidate_PicksLargestOggOverKeysounds()
        {
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "a_kick.ogg"), "k");
            File.WriteAllText(Path.Combine(_tempDir, "full_song.ogg"), new string('x', 4096));
            File.WriteAllText(Path.Combine(_tempDir, "z_snare.ogg"), "s");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("full_song.ogg", album!.MusicPath);
            Assert.Contains(album.Warnings, w => w.Contains("가장 큰"));
        }

        [Theory]
        [InlineData("song cosmic.bms")]
        [InlineData("song (cosmic).bms")]
        [InlineData("song [COSMIC].bms")]
        public void TryLoad_LevelStemWithSpaceOrBrackets_IsRecognized(string fileName)
        {
            File.WriteAllText(Path.Combine(_tempDir, fileName), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "music.ogg"), "dummy");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.True(album!.LevelBmsPaths.ContainsKey("cosmic"));
            Assert.EndsWith(fileName, album.GetBmsPath("cosmic"));
        }

        [Fact]
        public void TryLoad_ResolvesDifficultySpecificBmsWithFallback()
        {
            File.WriteAllText(Path.Combine(_tempDir, "default.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "cosmic.bms"), "#BPM 100");
            File.WriteAllText(Path.Combine(_tempDir, "song_void.bms"), "#BPM 200");
            File.WriteAllText(Path.Combine(_tempDir, "music.ogg"), "dummy");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("cosmic.bms", album!.GetBmsPath("Cosmic"));
            Assert.EndsWith("song_void.bms", album.GetBmsPath("Void"));
            Assert.EndsWith("default.bms", album.GetBmsPath("Stellar"));
        }

        [Fact]
        public void TryLoad_ExcludesReadmeTxtAndBackgroundImagesFromFallbacks()
        {
            File.WriteAllText(Path.Combine(_tempDir, "readme.txt"), "not info");
            File.WriteAllText(Path.Combine(_tempDir, "bg.png"), "bg");
            File.WriteAllText(Path.Combine(_tempDir, "art.png"), "art");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Null(album!.Info);
            Assert.EndsWith("art.png", album.JacketPath);
            Assert.Single(album.Warnings);
        }

        [Fact]
        public void TryLoad_RecognizesExtendedJacketAndAudioCandidates()
        {
            File.WriteAllText(Path.Combine(_tempDir, "illust.png"), "illust");
            File.WriteAllText(Path.Combine(_tempDir, "음원.ogg"), "music");
            File.WriteAllText(Path.Combine(_tempDir, "미리듣기.ogg"), "preview");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 130");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("illust.png", album!.JacketPath);
            Assert.EndsWith("음원.ogg", album.MusicPath);
            Assert.EndsWith("미리듣기.ogg", album.PreviewPath);
        }

        [Fact]
        public void TryLoad_DoesNotPickPreviewOggAsMainMusicWhenNonStandardMp3Exists()
        {
            File.WriteAllText(Path.Combine(_tempDir, "preview.ogg"), "preview");
            File.WriteAllText(Path.Combine(_tempDir, "custom_audio_file.mp3"), "music");
            File.WriteAllText(Path.Combine(_tempDir, "자켓.jpg"), "jacket");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("custom_audio_file.mp3", album!.MusicPath);
            Assert.EndsWith("preview.ogg", album.PreviewPath);
            Assert.EndsWith("자켓.jpg", album.JacketPath);
        }

        [Fact]
        public void TryLoad_WarnsOnceForOggOpusMusic_AndNotForVorbis()
        {
            // 이름 후보 music.ogg가 음원 겸 프리뷰가 된다 — 같은 파일이라 경고는 한 번만.
            byte[] opusPage = new byte[64];
            System.Text.Encoding.ASCII.GetBytes("OggS").CopyTo(opusPage, 0);
            System.Text.Encoding.ASCII.GetBytes("OpusHead").CopyTo(opusPage, 28);
            File.WriteAllBytes(Path.Combine(_tempDir, "music.ogg"), opusPage);

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Equal(1, System.Linq.Enumerable.Count(album!.Warnings, w => w.Contains("Opus")));

            byte[] vorbisPage = new byte[64];
            System.Text.Encoding.ASCII.GetBytes("OggS").CopyTo(vorbisPage, 0);
            vorbisPage[28] = 0x01;
            System.Text.Encoding.ASCII.GetBytes("vorbis").CopyTo(vorbisPage, 29);
            File.WriteAllBytes(Path.Combine(_tempDir, "music.ogg"), vorbisPage);

            CustomAlbum? vorbisAlbum = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(vorbisAlbum);
            Assert.DoesNotContain(vorbisAlbum!.Warnings, w => w.Contains("Opus"));
        }

        [Fact]
        public void TryLoad_SingleOversizedLevelBms_DoesNotEmitDuplicateSizeWarning()
        {
            string bmsPath = Path.Combine(_tempDir, "stellar.bms");
            using (var stream = new FileStream(bmsPath, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(SafeTextReader.MaxTextFileBytes + 1);
            }

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Equal(1, System.Linq.Enumerable.Count(album!.Warnings, w => w.Contains("상한")));
        }

        [Fact]
        public void TryLoad_NormalizesTrailingDirectorySeparator_AndWarnsDuplicateLevelBms()
        {
            File.WriteAllText(Path.Combine(_tempDir, "a_cosmic.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "b_cosmic.bms"), "#BPM 130");
            File.WriteAllText(Path.Combine(_tempDir, "music.ogg"), "dummy");

            string withSlash = _tempDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            CustomAlbum? album = CustomAlbum.TryLoad(withSlash);

            Assert.NotNull(album);
            Assert.False(album!.DirectoryPath.EndsWith(Path.DirectorySeparatorChar));
            Assert.Contains(album.Warnings, w => w.Contains("cosmic 난이도 차트 파일이 2개"));
        }

        [Fact]
        public void TryLoad_RecognizesBmeAndBmlCharts()
        {
            File.WriteAllText(Path.Combine(_tempDir, "song.bme"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "song_void.bml"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.True(album!.IsPlayable);
            Assert.EndsWith("song.bme", album.BmsPath);
            Assert.EndsWith("song_void.bml", album.GetBmsPath("void"));
        }

        [Fact]
        public void TryLoad_PrefersBmsOverBmeForSameRole()
        {
            // 이름순으로는 .bme가 .bms보다 앞이지만 같은 역할이면 .bms를 고른다.
            File.WriteAllText(Path.Combine(_tempDir, "song.bme"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "song.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "x_cosmic.bme"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "x_cosmic.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "stellar.bme"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "y_stellar.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("song.bms", album!.BmsPath);
            Assert.EndsWith("x_cosmic.bms", album.GetBmsPath("cosmic"));
            // 정확한 난이도 이름(stellar.bme)은 확장자 순위보다 우선한다.
            Assert.EndsWith("stellar.bme", album.GetBmsPath("stellar"));
            Assert.Contains(album.Warnings, w => w.Contains("기본 차트(.bms/.bme/.bml) 파일이 2개") && w.Contains("song.bms"));
        }

        [Fact]
        public void TryLoad_SkipsZeroByteOggInFindLargestAudio_AndFallsBackToMp3()
        {
            File.WriteAllBytes(Path.Combine(_tempDir, "empty.ogg"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(_tempDir, "track.mp3"), "valid-mp3");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("track.mp3", album!.MusicPath);
        }

        [Fact]
        public void TryLoad_SkipsZeroByteNamedMusicAndJacketCandidates()
        {
            File.WriteAllBytes(Path.Combine(_tempDir, "music.ogg"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(_tempDir, "music.mp3"), "valid-mp3");
            File.WriteAllBytes(Path.Combine(_tempDir, "jacket.png"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(_tempDir, "cover.jpg"), "valid-jpg");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("music.mp3", album!.MusicPath);
            Assert.EndsWith("cover.jpg", album.JacketPath);
        }

        [Fact]
        public void TryLoad_SkipsZeroByteInfoBga_AndFallsBackToNonEmptyCandidate()
        {
            File.WriteAllBytes(Path.Combine(_tempDir, "empty.mp4"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(_tempDir, "bga.mp4"), "valid-mp4");
            File.WriteAllText(Path.Combine(_tempDir, "info.txt"), "title = Test\nbga = empty.mp4\n");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("bga.mp4", album!.BgaPath);
        }

        [Fact]
        public void TryLoad_SkipsZeroByteFallbackJacketImage()
        {
            File.WriteAllBytes(Path.Combine(_tempDir, "a_empty.png"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(_tempDir, "b_valid.png"), "valid-png");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("b_valid.png", album!.JacketPath);
        }

        [Fact]
        public void TryLoad_SkipsAppleDoubleInfoBga_AndFallsBackToCandidate()
        {
            File.WriteAllText(Path.Combine(_tempDir, "._video.mp4"), "appledouble");
            File.WriteAllText(Path.Combine(_tempDir, "bga.mp4"), "valid-mp4");
            File.WriteAllText(Path.Combine(_tempDir, "info.txt"), "title = Test\nbga = ._video.mp4\n");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("bga.mp4", album!.BgaPath);
        }

        [Fact]
        public void TryLoad_RejectsBgaPathTraversal_AndFallsBackToCandidate()
        {
            string outsideBga = Path.Combine(Path.GetDirectoryName(_tempDir)!, "sgz_outside_" + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                File.WriteAllText(outsideBga, "outside-video");
                File.WriteAllText(Path.Combine(_tempDir, "bga.mp4"), "local-video");
                File.WriteAllText(Path.Combine(_tempDir, "info.txt"), "title = Test\nbga = ../" + Path.GetFileName(outsideBga) + "\n");
                File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

                CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

                Assert.NotNull(album);
                Assert.EndsWith("bga.mp4", album!.BgaPath);
            }
            finally
            {
                if (File.Exists(outsideBga))
                {
                    File.Delete(outsideBga);
                }
            }
        }

        [Fact]
        public void TryLoad_RejectsReservedDeviceNameInInfoBga_AndFallsBackToCandidate()
        {
            File.WriteAllText(Path.Combine(_tempDir, "bga.mp4"), "valid-mp4");
            File.WriteAllText(Path.Combine(_tempDir, "info.txt"), "title = Test\nbga = CON.mp4\n");
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#BPM 120");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.EndsWith("bga.mp4", album!.BgaPath);
        }

        [Fact]
        public void TryLoad_UsesBmsHeaderFallback_WhenInfoTitleOrArtistMissing()
        {
            File.WriteAllText(Path.Combine(_tempDir, "chart.bms"), "#TITLE BmsTitle\n#ARTIST BmsArtist\n#BPM 120\n");
            File.WriteAllText(Path.Combine(_tempDir, "info.txt"), "title = InfoTitle\n");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Equal("InfoTitle", album!.DisplayName);
            Assert.Equal("BmsArtist", album.Artist);
        }

        [Fact]
        public void TryLoad_WithoutGeneralChart_FallsBackStellarThenCosmicThenVoid()
        {
            File.WriteAllText(Path.Combine(_tempDir, "void.bms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "cosmic.bms"), "#BPM 120");
            CustomAlbum? albumCosmic = CustomAlbum.TryLoad(_tempDir);
            Assert.NotNull(albumCosmic);
            Assert.EndsWith("cosmic.bms", albumCosmic!.BmsPath);

            File.WriteAllText(Path.Combine(_tempDir, "stellar.bms"), "#BPM 120");
            CustomAlbum? albumStellar = CustomAlbum.TryLoad(_tempDir);
            Assert.NotNull(albumStellar);
            Assert.EndsWith("stellar.bms", albumStellar!.BmsPath);
        }

        [Fact]
        public void TryLoad_IgnoresPmsChartExtension()
        {
            File.WriteAllText(Path.Combine(_tempDir, "chart.pms"), "#BPM 120");
            File.WriteAllText(Path.Combine(_tempDir, "music.ogg"), "dummy");

            CustomAlbum? album = CustomAlbum.TryLoad(_tempDir);

            Assert.NotNull(album);
            Assert.Null(album!.BmsPath);
            Assert.True(album.IsPlayable);
        }
    }
}
