using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 커스텀 트랙은 공식 "Starting Point"의 복제본이라 TrackID가 똑같다
        // (TrackSelectorCollectionSupport.GetTrackIdText 주석 참고). 커스텀 식별은 InjectedCustomTrackAlbums 포인터 등록표로만 한다.
        // 저장 기록은 trackID로 조회/저장되므로(UserDataLoader.PlayRecord[trackid]),
        // 막지 않으면 커스텀 곡을 플레이할 때마다 진짜 "Starting Point" 기록을 덮어쓴다.
        [HarmonyPatch]
        private static class TrackRecordSaveGuardPatch
        {
            private static readonly List<MethodBase> Targets = new List<MethodBase>();

            private static bool Prepare() => PrepareTargets(Targets, new[]
            {
                new PatchSpec("Il2CppStargazer.UserDataLoader+INNER_TrackRecordModule", "SaveTrackRecord", 1, "ITravelResultData")
                    .WithAlternates("SaveRecord", "UpdateTrackRecord", "RecordTrackResult")
                    // 저장 모듈 클래스 자체가 개명되면(FullName·짧은 이름 모두 실패) 게임 어셈블리 전체에서
                    // 같은 이름(대체 이름 포함)+ (ITravelResultData) 시그니처의 구체 메서드가 유일할 때만 건다.
                    // 기록 보호는 핵심 기능이라(HookHealth.CriticalFeatures) 다른 훅보다 한 단계 더 버틴다.
                    .WithTypeScanFallback(),
            }, HookHealth.SaveGuardFeature);

            private static IEnumerable<MethodBase> TargetMethods() => Targets;

            // false를 반환하면 원본 저장 로직을 건너뛴다. 공식 트랙으로 확실히 판정되면 항상 저장하고,
            // 트랙 객체 추출에 실패했지만 현재 커스텀 곡 플레이 중이면 기록 보호를 위해 방어적으로 차단한다.
            private static bool Prefix(object[]? __args)
            {
                CustomAlbum? activeAlbum = CurrentPlayAlbum;
                bool isCustomPlayActive = IsCustomChartPlayActive;
                string activeAlbumName = activeAlbum?.Name ?? "<unknown>";
                bool allPerfectEnabled = false;
                bool allPerfectCustomOnly = true;
                bool autoPlayEnabled = false;
                try
                {
                    allPerfectEnabled = CustomConfig.AllPerfect;
                    allPerfectCustomOnly = CustomConfig.AllPerfectCustomOnly;
                    autoPlayEnabled = CustomConfig.AutoPlay;
                    object? result = UnwrapAliveIl2Cpp(__args is { Length: > 0 } ? __args[0] : null);
                    object? playTrack = result is null ? null : ReadPlayTrack(result);
                    CustomAlbum? album = playTrack is null ? null : TryGetAlbumForTrack(playTrack);

                    SaveGuardDecision decision = SaveGuardLogic.Evaluate(
                        hasResult: result is not null,
                        hasPlayTrack: playTrack is not null,
                        isCustomTrack: album is not null,
                        isCustomPlayActive: isCustomPlayActive,
                        allPerfectEnabled: allPerfectEnabled,
                        allPerfectCustomOnly: allPerfectCustomOnly,
                        autoPlayEnabled: autoPlayEnabled);

                    return LogAndAllow(decision, activeAlbumName, album);
                }
                catch (Exception ex)
                {
                    SaveGuardDecision fallbackDecision = SaveGuardLogic.Evaluate(
                        hasResult: false,
                        hasPlayTrack: false,
                        isCustomTrack: false,
                        isCustomPlayActive: isCustomPlayActive,
                        allPerfectEnabled: allPerfectEnabled,
                        allPerfectCustomOnly: allPerfectCustomOnly,
                        autoPlayEnabled: autoPlayEnabled);

                    if (fallbackDecision != SaveGuardDecision.Allow)
                    {
                        MelonLogger.Warning($"[SaveGuard] 저장 차단 판정 중 예외가 발생해 방어적으로 차단({fallbackDecision}, album={activeAlbumName})합니다: {ex.GetType().Name}: {ex.Message}");
                        return false;
                    }

                    MelonLogger.Warning($"[SaveGuard] 저장 차단 판정 실패, 원본 동작을 따릅니다: {ex.GetType().Name}: {ex.Message}");
                    return true;
                }
            }

            private static object? ReadPlayTrack(object result)
            {
                object? playData = UnwrapAliveIl2Cpp(TryGetMemberByType(result, "TravelArgs", ResultPlayDataNames));
                return UnwrapAliveIl2Cpp(TryGetMemberByType(playData ?? result, "ITrackData", ResultPlayTrackNames));
            }

            /// <returns>원본 저장을 그대로 진행할지</returns>
            private static bool LogAndAllow(SaveGuardDecision decision, string activeAlbumName, CustomAlbum? album)
            {
                switch (decision)
                {
                    case SaveGuardDecision.BlockDefensiveNullResult:
                        MelonLogger.Warning($"[SaveGuard] 결과 인자가 비어 있지만 커스텀 곡({activeAlbumName}) 플레이 중이므로 저장을 방어적으로 차단합니다.");
                        return false;
                    case SaveGuardDecision.BlockDefensiveMissingTrack:
                        MelonLogger.Warning($"[SaveGuard] PlayTrack 추출에 실패했으나 커스텀 곡({activeAlbumName}) 플레이 중이므로 저장을 방어적으로 차단합니다.");
                        return false;
                    case SaveGuardDecision.BlockDefensiveTrackMismatch:
                        MelonLogger.Warning($"[SaveGuard] 결과의 PlayTrack이 주입한 커스텀 트랙으로 식별되지 않지만 커스텀 곡({activeAlbumName}) 플레이 중이므로 저장을 방어적으로 차단합니다 — 업데이트로 결과 트랙이 복사/래핑됐는지 확인하세요.");
                        return false;
                    case SaveGuardDecision.BlockCustomTrack:
                        MelonLogger.Msg($"[SaveGuard] 커스텀 트랙({album!.Name}) 저장을 막았습니다 — 공식 Starting Point 기록 보호.");
                        return false;
                    case SaveGuardDecision.BlockOfficialAllPerfect:
                        if (LogOnce("SaveGuard.OfficialAllPerfect"))
                        {
                            MelonLogger.Msg("[SaveGuard] AllPerfect가 공식 곡에도 활성화되어 있으므로 공식 기록 저장을 차단합니다 (이후 같은 로그는 생략).");
                        }
                        return false;
                    case SaveGuardDecision.BlockOfficialAutoPlay:
                        if (LogOnce("SaveGuard.OfficialAutoPlay"))
                        {
                            MelonLogger.Msg("[SaveGuard] autoplay=true라 공식 곡의 자동 연주 결과를 기록에 저장하지 않습니다 (이후 같은 로그는 생략).");
                        }
                        return false;
                    default:
                        return true;
                }
            }
        }
    }
}
