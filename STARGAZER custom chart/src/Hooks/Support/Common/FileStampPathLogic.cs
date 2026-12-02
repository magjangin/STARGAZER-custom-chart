using System;
using System.IO;

namespace STARGAZER_custom_chart
{
    // 서빙 경로 정규화 판별용 순수 로직(Unity/MelonLoader 의존 없음 → xUnit 테스트 대상).
    internal static class FileStampPathLogic
    {
        internal static bool NeedsFullPathNormalization(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                return true;
            }

            if (path.IndexOf('/') >= 0)
            {
                return true;
            }

            // UNC prefix(\\) 이후 중복 역슬래시(\\ )가 있으면 정규화한다.
            int doubleSlashStart = path.StartsWith(@"\\", StringComparison.Ordinal) ? 2 : 0;
            if (path.IndexOf(@"\\", doubleSlashStart, StringComparison.Ordinal) >= 0)
            {
                return true;
            }

            // 파일명 안의 ".." (예: "song...ogg")은 건드리지 않고 실제 경로 세그먼트(\..\, \.., \.\, \.)만 본다.
            return path.IndexOf(@"\..\", StringComparison.Ordinal) >= 0
                || path.EndsWith(@"\..", StringComparison.Ordinal)
                || path.IndexOf(@"\.\", StringComparison.Ordinal) >= 0
                || path.EndsWith(@"\.", StringComparison.Ordinal);
        }
    }
}
