using System;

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

            if (head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)
            {
                return SniffedAudioFormat.Mpeg;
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
