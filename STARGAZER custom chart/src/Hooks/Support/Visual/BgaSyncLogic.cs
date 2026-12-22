using System;

namespace STARGAZER_custom_chart
{
    // 커스텀 BGA와 BGM의 짝짓기·재개 판정(순수 함수). Unity 없이 단위 테스트로 고정한다.
    internal static class BgaSyncLogic
    {
        // 짧은 효과음·시스템 음원을 BGM으로 오인하지 않게 하는 최소 길이.
        internal const float MinMusicClipLength = 20f;
        // 커스텀 클립을 직접 알아보지 못할 때만 쓰는 길이 일치 허용 폭.
        internal const double LengthTolerance = 10.0;
        // 영상 끝에 붙은 시각으로 seek하면 곧바로 끝나므로 남겨 두는 여유.
        internal const double EndMargin = 0.1;

        // 길이 차이(작을수록 우선)를 돌려준다. 후보가 아니면 null.
        // 이 곡의 커스텀 음원 클립과 같은 객체면 영상 길이와 상관없이 최우선(-1)이다.
        internal static double? ScoreMusicCandidate(bool isCurrentCustomClip, float clipLength, double videoLength)
        {
            if (isCurrentCustomClip)
            {
                return -1.0;
            }

            if (!(clipLength >= MinMusicClipLength))
            {
                return null;
            }

            if (!(videoLength > EndMargin))
            {
                return 0.0;
            }

            double diff = Math.Abs(clipLength - videoLength);
            return diff <= LengthTolerance ? diff : null;
        }

        // 음악이 영상 끝을 이미 지났으면 다시 재생하지 않는다. 끝난 VideoPlayer에 Play()를 부르면 처음부터 다시 나온다.
        internal static bool IsPastVideoEnd(double musicTime, double videoLength) =>
            videoLength > EndMargin && musicTime >= videoLength - EndMargin;
    }
}
