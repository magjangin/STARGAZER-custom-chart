using System;
using System.IO;

namespace STARGAZER_custom_chart
{
    internal enum SniffedAudioFormat
    {
        Unknown,
        OggVorbis,
        OggOpus,
        OggOther,
        Mpeg,
        Wav,
        Aiff,
        Flac,
        // 아래 둘은 확장자를 .mp3/.ogg로 바꿔 넣는 일이 흔한 AAC 계열(유튜브 추출 .m4a 등). 디코딩은 시도하되 실패 원인을 안내한다.
        AacAdts,
        Mp4,
    }

    // 음원 파일 머리(첫 몇백 바이트)로 실제 형식을 판별하는 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    //
    // 왜 필요한가: 예전에는 확장자만 보고 UnityWebRequest의 AudioType을 골랐다.
    //  - 유튜브 추출기 등이 만든 .ogg는 Vorbis가 아니라 Opus인 경우가 흔한데, Unity(2022.3)는 Ogg Opus를 디코딩하지 못해
    //    "로드 실패"만 남고 원인을 알 수 없었다.
    //  - 확장자와 내용이 다른 파일(.ogg라고 이름 붙인 MP3 등)은 잘못된 AudioType으로 요청해 실패했다.
    // 이제 내용으로 형식을 정하고, Unity가 못 여는 형식(Ogg Opus·FLAC)은 디코딩을 시도하지 않고 변환 방법을 안내한다.
    internal static class AudioFormatLogic
    {
        // 판별에 필요한 머리 길이. Ogg 첫 페이지(27바이트 헤더 + 세그먼트 표 + 코덱 식별 패킷)까지 넉넉히 덮는다.
        internal const int SniffLength = 512;

        // 파일 머리(최대 SniffLength 바이트)를 읽어 실제 음원 형식을 판별한다.
        // 부분 읽기(read < SniffLength)가 발생해도 EOF나 상한까지 반복해 헤더가 잘리지 않게 한다.
        internal static SniffedAudioFormat SniffFile(string filePath)
        {
            Span<byte> head = stackalloc byte[SniffLength];
            int totalRead = 0;
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                while (totalRead < head.Length)
                {
                    int read = stream.Read(head.Slice(totalRead));
                    if (read <= 0)
                    {
                        break;
                    }
                    totalRead += read;
                }
            }

            return Sniff(head.Slice(0, totalRead));
        }

        internal static SniffedAudioFormat Sniff(ReadOnlySpan<byte> head)
        {
            if (head.Length >= 4 && StartsWithAscii(head, "OggS"))
            {
                if (IndexOfAscii(head, "OpusHead") >= 0)
                {
                    return SniffedAudioFormat.OggOpus;
                }

                // Vorbis 식별 헤더는 패킷 형식 바이트 0x01 + "vorbis".
                int vorbis = IndexOfAscii(head, "vorbis");
                if (vorbis > 0 && head[vorbis - 1] == 0x01)
                {
                    return SniffedAudioFormat.OggVorbis;
                }

                return SniffedAudioFormat.OggOther;
            }

            // ISO BMFF(MP4/M4A): 4바이트 상자 크기 뒤에 "ftyp".
            if (head.Length >= 12 && MatchesAsciiAt(head, 4, "ftyp"))
            {
                return SniffedAudioFormat.Mp4;
            }

            if (head.Length >= 4 && StartsWithAscii(head, "fLaC"))
            {
                return SniffedAudioFormat.Flac;
            }

            if (head.Length >= 12 && StartsWithAscii(head, "RIFF") && MatchesAsciiAt(head, 8, "WAVE"))
            {
                return SniffedAudioFormat.Wav;
            }

            if (head.Length >= 12 && StartsWithAscii(head, "FORM")
                && (MatchesAsciiAt(head, 8, "AIFF") || MatchesAsciiAt(head, 8, "AIFC")))
            {
                return SniffedAudioFormat.Aiff;
            }

            // MP3: ID3v2 태그 또는 MPEG 프레임 동기(11비트 1).
            if (head.Length >= 3 && StartsWithAscii(head, "ID3"))
            {
                return SniffedAudioFormat.Mpeg;
            }

            if (head.Length >= 2 && head[0] == 0xFF)
            {
                // AAC ADTS: 12비트 동기(0xFFF) + 레이어 00. 예전 11비트 검사((b1 & 0xE0) == 0xE0)는 이것도 MPEG로 봤다.
                if ((head[1] & 0xF6) == 0xF0)
                {
                    return SniffedAudioFormat.AacAdts;
                }

                // MPEG 오디오 프레임: 11비트 동기 + 버전 01(예약) 아님 + 레이어 00(예약) 아님.
                if ((head[1] & 0xE0) == 0xE0 && (head[1] & 0x18) != 0x08 && (head[1] & 0x06) != 0)
                {
                    return SniffedAudioFormat.Mpeg;
                }
            }

            return SniffedAudioFormat.Unknown;
        }

        // Unity가 UnityWebRequestMultimedia로 디코딩할 수 없는 형식이면 사용자 안내 문구를, 아니면 null을 돌려준다.
        internal static string? DescribeUnsupported(SniffedAudioFormat format) => format switch
        {
            SniffedAudioFormat.OggOpus => "Ogg Opus 코덱은 게임(Unity)이 재생하지 못합니다. Ogg Vorbis(.ogg)나 MP3로 다시 인코딩하세요 (예: ffmpeg -i 원본.ogg -c:a libvorbis -q:a 6 music.ogg).",
            SniffedAudioFormat.Flac => "FLAC은 게임(Unity)이 재생하지 못합니다. Ogg Vorbis(.ogg)나 MP3로 변환하세요 (예: ffmpeg -i 원본.flac -c:a libvorbis -q:a 6 music.ogg).",
            _ => null,
        };

        // Unity(Windows)에서 디코딩이 보장되지 않는 형식이면 안내 문구를 돌려준다. 막지는 않고(확장자대로 시도) 실패 원인만 알린다.
        // AAC 디코딩은 플랫폼 코덱에 달려 있어 단정할 수 없으므로 DescribeUnsupported(시도 자체를 생략)와 구분한다.
        internal static string? DescribeUncertain(SniffedAudioFormat format) => format switch
        {
            SniffedAudioFormat.AacAdts or SniffedAudioFormat.Mp4 => "내용이 AAC/M4A(MP4) 형식입니다. 게임(Unity)에서 재생되지 않을 수 있으니 소리가 안 나면 Ogg Vorbis(.ogg)나 MP3로 변환하세요 (예: ffmpeg -i 원본.m4a -c:a libvorbis -q:a 6 music.ogg).",
            _ => null,
        };

        // 판별 결과가 확장자와 다른 형식인지(로그로 알릴 가치가 있는지). Unknown/OggOther는 판단하지 않는다.
        internal static bool ContradictsExtension(SniffedAudioFormat format, string? extension)
        {
            string ext = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
            return format switch
            {
                SniffedAudioFormat.OggVorbis or SniffedAudioFormat.OggOpus => ext != "ogg" && ext != "oga",
                SniffedAudioFormat.Mpeg => ext != "mp3",
                SniffedAudioFormat.Wav => ext != "wav",
                SniffedAudioFormat.Aiff => ext != "aif" && ext != "aiff",
                SniffedAudioFormat.Flac => ext != "flac",
                SniffedAudioFormat.AacAdts => ext != "aac",
                SniffedAudioFormat.Mp4 => ext != "m4a" && ext != "mp4" && ext != "aac",
                _ => false,
            };
        }

        private static bool StartsWithAscii(ReadOnlySpan<byte> data, string ascii) => MatchesAsciiAt(data, 0, ascii);

        private static bool MatchesAsciiAt(ReadOnlySpan<byte> data, int offset, string ascii)
        {
            if (offset < 0 || data.Length - offset < ascii.Length)
            {
                return false;
            }

            for (int i = 0; i < ascii.Length; i++)
            {
                if (data[offset + i] != (byte)ascii[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static int IndexOfAscii(ReadOnlySpan<byte> data, string ascii)
        {
            for (int i = 0; i + ascii.Length <= data.Length; i++)
            {
                if (MatchesAsciiAt(data, i, ascii))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
