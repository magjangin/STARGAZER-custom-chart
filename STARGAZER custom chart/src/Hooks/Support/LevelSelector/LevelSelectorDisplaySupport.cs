using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 난이도 표시는 메타데이터(levelString)가 아니라 UI에만 덮어쓴다.
        // levelString을 바꾸면 패턴 에셋 로딩이 멈추기 때문이다
        // (AGENTS.md Dead End 2: 2026-08-08 실측, 값을 바꾸면 인게임 진입 시 무한 로딩).
        // 게임 자체의 세터인 LevelItem.FetchLevelText(string)를 호출해 원본 서식을 그대로 유지한다.

        // ELevels 선언 순서. 이름으로 난이도를 못 알아낼 때의 폴백.
        private static readonly string[] LevelOrderFallback = { "Cosmic", "Stellar", "Void" };

        // 지금 난이도 선택 화면에 떠 있는 앨범(없으면 공식 곡). FocusedTrackViewer 판정 결과를 재사용한다.
        private static CustomAlbum? LevelSelectorAlbum;

        // 플레이 중인 앨범과 난이도("Cosmic"/"Stellar"/"Void"). PlayerBase.Play 훅에서 TravelArgs로 채운다.
        internal static CustomAlbum? CurrentPlayAlbum;
        private static string? CustomChartPlayLevelKey;

        // 로그 1회 판정용(메인 스레드 전용). LogOnce($"…{applied}") 형태는 호출마다 키 문자열을 할당했다.
        private static readonly HashSet<int> LoggedLevelDisplayCounts = new HashSet<int>();
        private static readonly HashSet<int> LoggedFocusedLevelDisplayCounts = new HashSet<int>();

        // TryGetMemberByType의 params 후보 배열을 호출마다 만들지 않도록 커서 이동 경로의 후보를 정적으로 둔다.
        private static readonly string[] FocusedCurrentTrackNames = { "currentTrack", "CurrentFocused", "selectedTrack", "focusedTrack" };
        private static readonly string[] FocusedLevelUnitListNames = { "levelItems", "LevelItems", "_levelItems", "levels", "Levels" };
        private static readonly string[] LevelUnitTargetLevelNames = { "targetLevel", "TargetLevel", "level", "Level" };
        private static readonly string[] LevelSelectorLevelsNames = { "levels", "Levels", "_levels", "levelItems", "LevelItems" };
        private static readonly string[] SelectionLevelItemNames = { "item", "Item", "_item", "levelItem", "LevelItem" };

        private static void HandleLevelSelectorRefresh(object? instance)
        {
            // 게임이 표시를 다시 채운 뒤 불리는 훅에서 매번 재적용한다.
            if (LevelSelectorAlbum is not null)
            {
                ApplyCustomLevelDisplay(instance);
            }
        }

        private static void ApplyCustomLevelDisplay(object? levelSelector)
        {
            try
            {
                if (levelSelector is null)
                {
                    return;
                }

                CustomTrackInfo? info = LevelSelectorAlbum?.Info;
                if (info is null || info.Levels.Count == 0)
                {
                    return;
                }

                object? levels = TryGetMemberByType(levelSelector, "List<SelectionLevel>", LevelSelectorLevelsNames);
                if (levels is null)
                {
                    if (LogOnce("CustomLevelDisplay.noLevels"))
                    {
                        MelonLogger.Warning("[CustomLevel][LevelSelector] levels 목록을 찾지 못했습니다.");
                    }
                    return;
                }

                int applied = 0;
                int seen = 0;
                foreach (object? selectionLevel in EnumerateCollectionItems(levels, 12))
                {
                    if (selectionLevel is null)
                    {
                        continue;
                    }

                    object? levelItem = TryGetMemberByType(selectionLevel, "LevelItem", SelectionLevelItemNames);
                    if (levelItem is null)
                    {
                        seen++;
                        continue;
                    }

                    // SelectionItem<ELevels>.selectedValue는 제네릭이라 리플렉션으로 읽으면 enum이 아닌
                    // 포인터성 정수가 나온다(실측: 847634592). LevelItem의 오브젝트 이름이
                    // "Cosmic"/"Stellar"/"Void"로 정확히 들어있어 그걸 키로 쓰고, 실패 시 순서로 폴백한다.
                    string? levelKey = TryGetMemberValue(levelItem, levelItem.GetType(), "name")?.ToString()?.Trim();
                    if (levelKey is null || !info.Levels.ContainsKey(levelKey))
                    {
                        levelKey = seen < LevelOrderFallback.Length ? LevelOrderFallback[seen] : null;
                    }

                    seen++;

                    if (levelKey is null || !info.Levels.TryGetValue(levelKey, out string? levelValue))
                    {
                        if (LogOnce("CustomLevelDisplay.miss"))
                        {
                            MelonLogger.Warning($"[CustomLevel][LevelSelector] 항목 해석 실패: name={levelKey ?? "<null>"}");
                        }
                        continue;
                    }

                    if (TryInvokeFetchLevelText(levelItem, levelValue))
                    {
                        applied++;
                    }
                }

                // 리프레시마다 불리는 경로라 문자열 키를 만들지 않고 (적용, 본 수) 조합별로 1회만 남긴다.
                if (LoggedLevelDisplayCounts.Add((applied << 8) | (seen & 0xFF)))
                {
                    string summary = string.Join(", ", info.Levels.Select(kvp => $"{kvp.Key}={kvp.Value}"));
                    MelonLogger.Msg($"[CustomLevel][LevelSelector] 난이도 표시 덮어쓰기: 적용={applied}/{seen} ({summary})");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomLevel] 난이도 표시 덮어쓰기 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        // 곡 선택 화면(SELECT MUSIC)의 COSMIC/STELLAR/VOID 배지는 LevelSelector가 아니라
        // FocusedTrackViewer가 그린다. LevelUnit.Set(string)이 게임 자체 세터라 그대로 호출한다.
        // 호출 지점은 FocusedTrackViewerProbe의 Postfix(이미 SetTrack/Refresh 전부 후킹 중이고 안정적).
        private static void ApplyCustomLevelDisplayToFocusedViewer(object viewer)
        {
            try
            {
                object? currentTrack = TryGetMemberByType(viewer, "ITrackData", FocusedCurrentTrackNames);
                CustomAlbum? album = TryGetAlbumForTrack(currentTrack);

                // 난이도 선택 화면(LevelSelector)은 지금 포커스된 곡으로만 열리므로, 여기서 확정된 판정을
                // 그대로 재사용한다. LevelSelector.SetTrack은 실제로 호출되지 않아 신뢰할 수 없었다.
                LevelSelectorAlbum = album;

                CustomTrackInfo? info = album?.Info;
                if (info is null || info.Levels.Count == 0)
                {
                    return;
                }

                object? levelUnits = TryGetMemberByType(viewer, "List<LevelUnit>", FocusedLevelUnitListNames);
                if (levelUnits is null)
                {
                    return;
                }

                int applied = 0;
                int seen = 0;
                foreach (object? levelUnit in EnumerateCollectionItems(levelUnits, 12))
                {
                    if (levelUnit is null)
                    {
                        continue;
                    }

                    string? levelKey = TryGetMemberByType(levelUnit, "ELevels", LevelUnitTargetLevelNames)?.ToString();
                    if (levelKey is null || !info.Levels.ContainsKey(levelKey))
                    {
                        levelKey = TryGetMemberValue(levelUnit, levelUnit.GetType(), "name")?.ToString()?.Trim();
                    }

                    if (levelKey is null || !info.Levels.ContainsKey(levelKey))
                    {
                        levelKey = seen < LevelOrderFallback.Length ? LevelOrderFallback[seen] : null;
                    }

                    seen++;

                    if (levelKey is null || !info.Levels.TryGetValue(levelKey, out string? levelValue))
                    {
                        continue;
                    }

                    if (TryInvokeLevelUnitSet(levelUnit, levelValue))
                    {
                        applied++;
                    }
                }

                // 곡 선택 커서 이동마다 불리는 경로라 문자열 키를 만들지 않는다.
                if (applied > 0 && LoggedFocusedLevelDisplayCounts.Add(applied))
                {
                    string summary = string.Join(", ", info.Levels.Select(kvp => $"{kvp.Key}={kvp.Value}"));
                    MelonLogger.Msg($"[CustomLevel] 곡 선택 화면 난이도 표시를 덮어썼습니다(표시 전용): {summary}");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomLevel] 곡 선택 화면 난이도 덮어쓰기 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static readonly string[] LevelUnitSetterCandidates = { "Set", "SetLevel", "FetchLevelText", "SetText" };
        private static readonly string[] LevelItemSetterCandidates = { "FetchLevelText", "SetLevelText", "Set", "SetText" };
        private static readonly string[] TextProviderSetterCandidates = { "DoTextSetter", "SetText", "Set" };

        private static MethodInfo? _cachedLevelUnitSetMethod;
        private static Type? _cachedLevelUnitType;
        private static MethodInfo? _cachedFetchLevelTextMethod;
        private static Type? _cachedLevelItemType;
        private static MethodInfo? _cachedDoTextSetterMethod;
        private static PropertyInfo? _cachedTextProviderTextProp;
        private static Type? _cachedTextProviderType;

        // 곡 선택 커서 이동마다 불리는 UI 세터 호출에서 매번 object[1]을 할당하지 않도록 재사용한다(메인 스레드 전용).
        private static readonly object?[] LevelDisplayArgBuffer = new object?[1];

        private static void InvokeSingleStringSetter(MethodInfo method, object target, string value)
        {
            LevelDisplayArgBuffer[0] = value;
            try
            {
                method.Invoke(target, LevelDisplayArgBuffer);
            }
            finally
            {
                LevelDisplayArgBuffer[0] = null;
            }
        }

        private static MethodInfo? ResolveSingleStringSetterMethod(Type type, IReadOnlyList<string> candidates)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type[] stringParam = { typeof(string) };

            for (int i = 0; i < candidates.Count; i++)
            {
                string candidate = candidates[i];
                MethodInfo? found = type.GetMethod(candidate, flags, null, stringParam, null);
                if (found is not null)
                {
                    if (i > 0 && LogOnce($"setter.resolve.{type.FullName}.{candidates[0]}"))
                    {
                        MelonLogger.Warning($"[HookPatch][resolve] {type.FullName}.{candidates[0]}(string) 대신 대체 세터 '{found.Name}(string)' 으로 연결합니다.");
                    }

                    return found;
                }
            }

            return null;
        }

        private static bool TryInvokeLevelUnitSet(object levelUnit, string levelValue)
        {
            try
            {
                Type type = levelUnit.GetType();
                if (_cachedLevelUnitType != type)
                {
                    _cachedLevelUnitType = type;
                    _cachedLevelUnitSetMethod = ResolveSingleStringSetterMethod(type, LevelUnitSetterCandidates);
                }

                if (_cachedLevelUnitSetMethod is null)
                {
                    return false;
                }

                InvokeSingleStringSetter(_cachedLevelUnitSetMethod, levelUnit, levelValue);
                return true;
            }
            catch (Exception ex)
            {
                // 곡 선택 커서 이동마다 불리는 경로라 같은 실패를 반복해 찍지 않는다.
                if (LogOnce($"CustomLevel.LevelUnitSetFail.{levelUnit.GetType().FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel] LevelUnit.Set 호출 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
                return false;
            }
        }

        // 플레이 화면(Play.Widgets.CurrentTrackViewer). 여기 levelText는 LevelItem이 아니라
        // TextProvider라서 DoTextSetter(string)로 직접 쓴다.
        private static void ApplyCustomLevelDisplayToPlayScene(object? viewer)
        {
            try
            {
                if (viewer is null || CurrentPlayAlbum is null || CustomChartPlayLevelKey is null)
                {
                    return;
                }

                CustomTrackInfo? info = CurrentPlayAlbum.Info;
                if (info is null || !info.Levels.TryGetValue(CustomChartPlayLevelKey, out string? levelValue))
                {
                    return;
                }

                object? levelText = TryGetMemberByType(viewer, "TextProvider", "levelText", "LevelText");
                if (levelText is null)
                {
                    return;
                }

                if (TrySetTextProviderText(levelText, levelValue)
                    && LogOnce($"CustomLevelDisplay.Play.{CustomChartPlayLevelKey}.{levelValue}"))
                {
                    MelonLogger.Msg($"[CustomLevel][Play] 플레이 화면 난이도 표시를 덮어썼습니다: {CustomChartPlayLevelKey}={levelValue}");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomLevel][Play] 난이도 표시 덮어쓰기 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static bool TrySetTextProviderText(object textProvider, string value)
        {
            Type type = textProvider.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (_cachedTextProviderType != type)
            {
                _cachedTextProviderType = type;
                _cachedDoTextSetterMethod = ResolveSingleStringSetterMethod(type, TextProviderSetterCandidates);
                _cachedTextProviderTextProp = type.GetProperty("Text", flags) ?? type.GetProperty("text", flags);
            }

            // textChain까지 전파하는 게임 자체 세터를 우선 사용한다.
            try
            {
                if (_cachedDoTextSetterMethod is not null)
                {
                    InvokeSingleStringSetter(_cachedDoTextSetterMethod, textProvider, value);
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (LogOnce($"CustomLevel.DoTextSetterFail.{type.FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel][Play] DoTextSetter 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
            }

            try
            {
                if (_cachedTextProviderTextProp is not null && _cachedTextProviderTextProp.CanWrite)
                {
                    _cachedTextProviderTextProp.SetValue(textProvider, value);
                    return true;
                }
            }
            catch (Exception ex)
            {
                if (LogOnce($"CustomLevel.TextPropFail.{type.FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel][Play] Text 프로퍼티 쓰기 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
            }

            return false;
        }

        // 결과 씬(PlayInfoViewer.ShowPlayInfo). 여기 levelText는 리스트가 아니라 LevelItem 하나이고,
        // 어떤 난이도로 플레이했는지는 ITravelResultData.PlayData(TravelArgs)의 PlayLevel/PlayTrack에서 얻는다.
        private static void HandleResultPlayInfoLevelDisplay(object? instance, object[] args)
        {
            try
            {
                object? resultData = args.Length > 0 ? args[0] : null;
                if (instance is null || resultData is null)
                {
                    return;
                }

                object? playData = TryGetMemberByType(resultData, "TravelArgs", "PlayData", "playData");
                object? playTrack = playData is null ? null : TryGetMemberByType(playData, "ITrackData", "PlayTrack", "playTrack");
                CustomAlbum? album = (playTrack is not null ? TryGetAlbumForTrack(playTrack) : null)
                    ?? (IsCustomChartPlayActive ? CurrentPlayAlbum : null);
                CustomTrackInfo? info = album?.Info;
                if (info is null || info.Levels.Count == 0)
                {
                    return;
                }

                string? levelKey = (playData is not null ? TryGetMemberByType(playData, "ELevels", "PlayLevel", "playLevel")?.ToString() : null)
                    ?? CustomChartPlayLevelKey;
                if (levelKey is null || !info.Levels.TryGetValue(levelKey, out string? levelValue))
                {
                    return;
                }

                object? levelItem = TryGetMemberByType(instance, "LevelItem", "levelText", "LevelText");
                if (levelItem is null)
                {
                    MelonLogger.Warning("[CustomLevel][Result] PlayInfoViewer.levelText를 찾지 못했습니다.");
                    return;
                }

                if (TryInvokeFetchLevelText(levelItem, levelValue))
                {
                    MelonLogger.Msg($"[CustomLevel][Result] 결과 씬 난이도 표시를 덮어썼습니다: {levelKey}={levelValue}");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CustomLevel][Result] 난이도 표시 덮어쓰기 실패: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static bool TryInvokeFetchLevelText(object levelItem, string levelValue)
        {
            try
            {
                Type type = levelItem.GetType();
                if (_cachedLevelItemType != type)
                {
                    _cachedLevelItemType = type;
                    _cachedFetchLevelTextMethod = ResolveSingleStringSetterMethod(type, LevelItemSetterCandidates);
                }

                if (_cachedFetchLevelTextMethod is null)
                {
                    return false;
                }

                InvokeSingleStringSetter(_cachedFetchLevelTextMethod, levelItem, levelValue);
                return true;
            }
            catch (Exception ex)
            {
                if (LogOnce($"CustomLevel.FetchLevelTextFail.{levelItem.GetType().FullName}"))
                {
                    MelonLogger.Warning($"[CustomLevel] FetchLevelText 호출 실패(이후 같은 실패는 로그 생략): {ex.Message}");
                }
                return false;
            }
        }
    }
}
