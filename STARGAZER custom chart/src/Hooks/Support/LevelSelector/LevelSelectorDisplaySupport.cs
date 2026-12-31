using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MelonLoader;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 난이도 표시는 메타데이터(levelString)가 아니라 UI에만 덮어쓴다.
        // levelString을 바꾸면 패턴 에셋 로딩이 멈추기 때문이다
        // (docs/handover/dead-ends.md Dead End 2: 2026-08-08 실측, 값을 바꾸면 인게임 진입 시 무한 로딩).
        // 게임 자체의 세터인 LevelItem.FetchLevelText(string)를 호출해 원본 서식을 그대로 유지한다.

        // 지금 난이도 선택 화면에 떠 있는 앨범(없으면 공식 곡). FocusedTrackViewer 판정 결과를 재사용한다.
        private static CustomAlbum? LevelSelectorAlbum;

        // 플레이 중인 앨범과 난이도("Cosmic"/"Stellar"/"Void"). PlayerBase.Play 훅에서 TravelArgs로 채운다.
        internal static CustomAlbum? CurrentPlayAlbum;
        private static string? CustomChartPlayLevelKey;

        // 로그 1회 판정용(메인 스레드 전용). LogOnce($"…{applied}") 형태는 호출마다 키 문자열을 할당했다.
        private static readonly HashSet<int> LoggedLevelDisplayCounts = new HashSet<int>();
        private static readonly HashSet<int> LoggedFocusedLevelDisplayCounts = new HashSet<int>();

        // TryGetMemberByType의 params 후보 배열을 호출마다 만들지 않도록 후보를 정적으로 둔다.
        private static readonly string[] FocusedCurrentTrackNames = { "currentTrack", "CurrentFocused", "selectedTrack", "focusedTrack" };
        private static readonly string[] FocusedLevelUnitListNames = { "levelItems", "LevelItems", "_levelItems", "levels", "Levels" };
        private static readonly string[] LevelUnitTargetLevelNames = { "targetLevel", "TargetLevel", "level", "Level" };
        private static readonly string[] LevelSelectorLevelsNames = { "levels", "Levels", "_levels", "levelItems", "LevelItems" };
        private static readonly string[] SelectionLevelItemNames = { "item", "Item", "_item", "levelItem", "LevelItem" };
        private static readonly string[] PlayCurrentLevelTextNames = { "levelText", "LevelText" };
        private static readonly string[] ResultPlayDataNames = { "PlayData", "playData", "Args", "args" };
        private static readonly string[] ResultPlayTrackNames = { "PlayTrack", "playTrack", "TrackData", "trackData" };
        private static readonly string[] ResultPlayLevelNames = { "PlayLevel", "playLevel" };
        private static readonly Type[] SingleStringParamTypes = { typeof(string) };

        [ThreadStatic]
        private static bool _isApplyingLevelSelectorDisplay;
        private static IntPtr _lastFocusedViewerPtr;
        private static IntPtr _lastFocusedTrackPtr;
        private static int _lastFocusedViewerFrame = -1;
        private static readonly Dictionary<IntPtr, (string? EnumText, string? UnitObjectName)> FocusedLevelUnitMetaCache =
            new Dictionary<IntPtr, (string?, string?)>(8);

        private static void ResetFocusedViewerDebounce()
        {
            _lastFocusedViewerPtr = IntPtr.Zero;
            _lastFocusedTrackPtr = IntPtr.Zero;
            _lastFocusedViewerFrame = -1;
            FocusedLevelUnitMetaCache.Clear();
        }

        private static void HandleLevelSelectorRefresh(object? instance)
        {
            if (_isApplyingLevelSelectorDisplay || LevelSelectorAlbum is null)
            {
                return;
            }

            _isApplyingLevelSelectorDisplay = true;
            try
            {
                // 게임이 표시를 다시 채운 뒤 불리는 훅에서 매번 재적용한다.
                ApplyCustomLevelDisplay(instance);
            }
            finally
            {
                _isApplyingLevelSelectorDisplay = false;
            }
        }

        private static void ApplyCustomLevelDisplay(object? levelSelector)
        {
            try
            {
                object? aliveSelector = UnwrapAliveIl2Cpp(levelSelector);
                if (aliveSelector is null)
                {
                    return;
                }
                levelSelector = aliveSelector;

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
                foreach (object? rawSelectionLevel in EnumerateCollectionItems(levels, 12))
                {
                    object? selectionLevel = UnwrapAliveIl2Cpp(rawSelectionLevel);
                    if (selectionLevel is null)
                    {
                        // 빈 칸도 자리를 차지한다. 건너뛰면 뒤 항목의 순서 폴백(Cosmic/Stellar/Void)이 한 칸씩 밀린다.
                        seen++;
                        continue;
                    }

                    object? levelItem = UnwrapAliveIl2Cpp(TryGetMemberByType(selectionLevel, "LevelItem", SelectionLevelItemNames));
                    if (levelItem is null)
                    {
                        seen++;
                        continue;
                    }

                    // SelectionItem<ELevels>.selectedValue는 제네릭이라 리플렉션으로 읽으면 enum이 아닌
                    // 포인터성 정수가 나온다(실측: 847634592). LevelItem의 오브젝트 이름이
                    // "Cosmic"/"Stellar"/"Void"로 정확히 들어있어 그걸 키로 쓰고, 실패 시 순서로 폴백한다.
                    string? rawObjectName = TryGetMemberValue(levelItem, levelItem.GetType(), "name")?.ToString();
                    string? levelKey = LevelKeyResolutionLogic.ResolveLevelKey(
                        enumText: null,
                        objectName: rawObjectName,
                        orderIndex: seen,
                        fallbackKey: null,
                        knownLevels: info.Levels);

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
                    MelonLogger.Msg($"[CustomLevel][LevelSelector] 난이도 표시 덮어쓰기: 적용={applied}/{seen} ({FormatLevelSummary(info.Levels)})");
                }
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure("[CustomLevel] 난이도 표시 덮어쓰기 실패", ex);
            }
        }

        // 곡 선택 화면(SELECT MUSIC)의 COSMIC/STELLAR/VOID 배지는 LevelSelector가 아니라
        // FocusedTrackViewer가 그린다. LevelUnit.Set(string)이 게임 자체 세터라 그대로 호출한다.
        // 호출 지점은 FocusedTrackViewerProbe의 Postfix(이미 SetTrack/Refresh 전부 후킹 중이고 안정적).
        private static void ApplyCustomLevelDisplayToFocusedViewer(object viewer, bool allowSameFrameSkip = false)
        {
            try
            {
                object? aliveViewer = UnwrapAliveIl2Cpp(viewer);
                if (aliveViewer is null)
                {
                    return;
                }
                viewer = aliveViewer;

                object? currentTrack = UnwrapAliveIl2Cpp(TryGetMemberByType(viewer, "ITrackData", FocusedCurrentTrackNames));
                CustomAlbum? album = currentTrack is not null ? TryGetAlbumForTrack(currentTrack) : null;

                // 난이도 선택 화면(LevelSelector)은 지금 포커스된 곡으로만 열리므로, 여기서 확정된 판정을
                // 그대로 재사용한다. LevelSelector.SetTrack은 실제로 호출되지 않아 신뢰할 수 없었다.
                if (currentTrack is not null)
                {
                    LevelSelectorAlbum = album;
                }
                else
                {
                    album = LevelSelectorAlbum;
                }

                CustomTrackInfo? info = album?.Info;
                if (info is null || info.Levels.Count == 0)
                {
                    // 공식 곡이나 레벨 정보 없는 커스텀 곡으로 전환했을 때 동일 프레임 내
                    // 커스텀 → 공식 → 커스텀 재방문 시 캐시된 디바운스로 덮어쓰기가 생략되지 않게 무효화한다.
                    _lastFocusedTrackPtr = IntPtr.Zero;
                    _lastFocusedViewerFrame = -1;
                    return;
                }

                IntPtr trackPtr = currentTrack is null ? IntPtr.Zero : TryGetIl2CppPointer(currentTrack);
                if (!RememberFocusedDisplay(TryGetIl2CppPointer(viewer), trackPtr, allowSameFrameSkip))
                {
                    return;
                }

                object? levelUnits = TryGetMemberByType(viewer, "List<LevelUnit>", FocusedLevelUnitListNames);
                if (levelUnits is null)
                {
                    return;
                }

                int applied = ApplyLevelsToFocusedUnits(levelUnits, info.Levels);

                // 곡 선택 커서 이동마다 불리는 경로라 문자열 키를 만들지 않는다.
                if (applied > 0 && LoggedFocusedLevelDisplayCounts.Add(applied))
                {
                    MelonLogger.Msg($"[CustomLevel] 곡 선택 화면 난이도 표시를 덮어썼습니다(표시 전용): {FormatLevelSummary(info.Levels)}");
                }
            }
            catch (Exception ex)
            {
                LogRepeatedHookFailure("[CustomLevel] 곡 선택 화면 난이도 덮어쓰기 실패", ex);
            }
        }

        // 이번 표시 대상을 기억한다. 다시 그리지 않아도 되면 false.
        // FetchJacketImage/LoadPreviewBGM 같은 보조 콜백이 같은 프레임에 연달아 불릴 때만 중복 UI 세팅을 건너뛴다.
        // SetTrack/Refresh는 게임이 방금 텍스트를 덮어썼을 수 있으므로 동일 프레임이어도 항상 재적용한다.
        private static bool RememberFocusedDisplay(IntPtr viewerPtr, IntPtr trackPtr, bool allowSameFrameSkip)
        {
            int frame = Time.frameCount;
            bool sameViewer = viewerPtr != IntPtr.Zero && viewerPtr == _lastFocusedViewerPtr;
            if (allowSameFrameSkip && sameViewer && trackPtr == _lastFocusedTrackPtr && frame == _lastFocusedViewerFrame)
            {
                return false;
            }

            if (viewerPtr != IntPtr.Zero && !sameViewer)
            {
                FocusedLevelUnitMetaCache.Clear();
            }

            _lastFocusedViewerPtr = viewerPtr;
            _lastFocusedTrackPtr = trackPtr;
            _lastFocusedViewerFrame = frame;
            return true;
        }

        // 난이도 칸마다 커스텀 곡의 난이도 글자를 넣고, 넣은 칸 수를 돌려준다.
        private static int ApplyLevelsToFocusedUnits(object levelUnits, IReadOnlyDictionary<string, string> levels)
        {
            int applied = 0;
            int orderIndex = -1;
            foreach (object? rawLevelUnit in EnumerateCollectionItems(levelUnits, 12))
            {
                orderIndex++; // LevelSelector 루프와 같이 빈 칸도 순서 폴백 자리를 차지한다.
                object? levelUnit = UnwrapAliveIl2Cpp(rawLevelUnit);
                if (levelUnit is null)
                {
                    continue;
                }

                (string? enumText, string? unitObjectName) = ReadFocusedLevelUnitMeta(levelUnit);
                string? levelKey = LevelKeyResolutionLogic.ResolveLevelKey(
                    enumText,
                    unitObjectName,
                    orderIndex,
                    fallbackKey: null,
                    knownLevels: levels);
                if (levelKey is not null && levels.TryGetValue(levelKey, out string? levelValue)
                    && TryInvokeLevelUnitSet(levelUnit, levelValue))
                {
                    applied++;
                }
            }

            return applied;
        }

        // 칸의 난이도 종류와 오브젝트 이름은 바뀌지 않으므로 포인터별로 기억한다.
        private static (string? EnumText, string? UnitObjectName) ReadFocusedLevelUnitMeta(object levelUnit)
        {
            IntPtr pointer = TryGetIl2CppPointer(levelUnit);
            if (pointer != IntPtr.Zero && FocusedLevelUnitMetaCache.TryGetValue(pointer, out var cached))
            {
                return cached;
            }

            (string? EnumText, string? UnitObjectName) meta = (
                TryGetMemberByType(levelUnit, "ELevels", LevelUnitTargetLevelNames)?.ToString(),
                TryGetMemberValue(levelUnit, levelUnit.GetType(), "name")?.ToString());
            if (pointer != IntPtr.Zero)
            {
                if (FocusedLevelUnitMetaCache.Count >= 32)
                {
                    FocusedLevelUnitMetaCache.Clear();
                }

                FocusedLevelUnitMetaCache[pointer] = meta;
            }

            return meta;
        }

        private static string FormatLevelSummary(IReadOnlyDictionary<string, string> levels)
        {
            if (levels.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            bool first = true;
            foreach (KeyValuePair<string, string> kvp in levels)
            {
                if (!first)
                {
                    sb.Append(", ");
                }

                first = false;
                sb.Append(kvp.Key);
                sb.Append('=');
                sb.Append(kvp.Value);
            }

            return sb.ToString();
        }

        private static readonly string[] LevelUnitSetterCandidates = { "Set", "SetLevel", "FetchLevelText", "SetText" };
        private static readonly string[] LevelItemSetterCandidates = { "FetchLevelText", "SetLevelText", "Set", "SetText" };
        private static readonly string[] TextProviderSetterCandidates = { "DoTextSetter", "SetText", "Set" };

        private static readonly ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, string>? FastInvoke)> LevelUnitSetterCache = new();
        private static readonly ConcurrentDictionary<Type, (MethodInfo? Method, Action<object, string>? FastInvoke)> LevelItemSetterCache = new();
        private static readonly ConcurrentDictionary<Type, (MethodInfo? Setter, Action<object, string>? FastSetter, PropertyInfo? TextProp, Action<object, object?>? FastTextPropSetter)> TextProviderSetterCache = new();

        [ThreadStatic]
        private static object?[]? _singleStringArgBuffer;

        private static void InvokeSingleStringSetter(MethodInfo? method, Action<object, string>? fastInvoke, object target, string value)
        {
            if (fastInvoke is not null)
            {
                fastInvoke(target, value);
                return;
            }

            object?[] buffer = _singleStringArgBuffer ??= new object?[1];
            buffer[0] = value;
            try
            {
                method!.Invoke(target, buffer);
            }
            finally
            {
                buffer[0] = null;
            }
        }

        private static MethodInfo? ResolveSingleStringSetterMethod(Type type, IReadOnlyList<string> candidates)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            for (int i = 0; i < candidates.Count; i++)
            {
                string candidate = candidates[i];
                MethodInfo? found;
                try
                {
                    found = type.GetMethod(candidate, flags, null, SingleStringParamTypes, null);
                }
                catch (AmbiguousMatchException)
                {
                    try
                    {
                        found = type.GetMethod(candidate, flags | BindingFlags.DeclaredOnly, null, SingleStringParamTypes, null);
                    }
                    catch
                    {
                        found = null;
                    }
                }
                catch
                {
                    found = null;
                }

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
                (MethodInfo? setter, Action<object, string>? fastInvoke) = LevelUnitSetterCache.GetOrAdd(
                    type,
                    static t =>
                    {
                        MethodInfo? method = ResolveSingleStringSetterMethod(t, LevelUnitSetterCandidates);
                        return (method, CompiledMemberHelper.BuildSingleStringMethod(method));
                    });

                if (setter is null && fastInvoke is null)
                {
                    return false;
                }

                InvokeSingleStringSetter(setter, fastInvoke, levelUnit, levelValue);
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
                object? aliveViewer = UnwrapAliveIl2Cpp(viewer);
                if (aliveViewer is null || CurrentPlayAlbum is null || CustomChartPlayLevelKey is null)
                {
                    return;
                }
                viewer = aliveViewer;

                CustomTrackInfo? info = CurrentPlayAlbum.Info;
                // 곡 선택·결과 화면과 같은 해석기를 거쳐 공백·숫자형 enum 문자열 같은 쓸 수 없는 키를 거른다.
                string? playLevelKey = info is null
                    ? null
                    : LevelKeyResolutionLogic.ResolveLevelKey(CustomChartPlayLevelKey, objectName: null, orderIndex: -1, fallbackKey: null, knownLevels: info.Levels);
                if (info is null || playLevelKey is null || !info.Levels.TryGetValue(playLevelKey, out string? levelValue))
                {
                    return;
                }

                object? levelText = UnwrapAliveIl2Cpp(TryGetMemberByType(viewer, "TextProvider", PlayCurrentLevelTextNames));
                if (levelText is null)
                {
                    return;
                }

                if (TrySetTextProviderText(levelText, levelValue)
                    && LogOnce($"CustomLevelDisplay.Play.{playLevelKey}.{levelValue}"))
                {
                    MelonLogger.Msg($"[CustomLevel][Play] 플레이 화면 난이도 표시를 덮어썼습니다: {playLevelKey}={levelValue}");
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
            (MethodInfo? setter, Action<object, string>? fastSetter, PropertyInfo? textProp, Action<object, object?>? fastTextPropSetter) =
                TextProviderSetterCache.GetOrAdd(
                    type,
                    static t =>
                    {
                        MethodInfo? resolvedSetter = ResolveSingleStringSetterMethod(t, TextProviderSetterCandidates);
                        PropertyInfo? resolvedProp = ResolveWritableProperty(t, "Text") ?? ResolveWritableProperty(t, "text");
                        return (
                            resolvedSetter,
                            CompiledMemberHelper.BuildSingleStringMethod(resolvedSetter),
                            resolvedProp,
                            CompiledMemberHelper.BuildObjectSetter(resolvedProp, null));
                    });

            // textChain까지 전파하는 게임 자체 세터를 우선 사용한다.
            try
            {
                if (setter is not null || fastSetter is not null)
                {
                    InvokeSingleStringSetter(setter, fastSetter, textProvider, value);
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
                if (fastTextPropSetter is not null)
                {
                    fastTextPropSetter(textProvider, value);
                    return true;
                }

                if (textProp is not null && textProp.CanWrite)
                {
                    textProp.SetValue(textProvider, value);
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
                object? aliveInstance = UnwrapAliveIl2Cpp(instance);
                object? resultData = UnwrapAliveIl2Cpp(args.Length > 0 ? args[0] : null);
                if (aliveInstance is null || resultData is null)
                {
                    return;
                }
                instance = aliveInstance;

                object? playData = UnwrapAliveIl2Cpp(TryGetMemberByType(resultData, "TravelArgs", ResultPlayDataNames));
                object? playTrack = UnwrapAliveIl2Cpp(playData is null ? null : TryGetMemberByType(playData, "ITrackData", ResultPlayTrackNames));
                CustomAlbum? album = playTrack is not null
                    ? TryGetAlbumForTrack(playTrack)
                    : (IsCustomChartPlayActive ? CurrentPlayAlbum : null);
                CustomTrackInfo? info = album?.Info;
                if (info is null || info.Levels.Count == 0)
                {
                    return;
                }

                string? enumText = playData is not null ? TryGetMemberByType(playData, "ELevels", ResultPlayLevelNames)?.ToString() : null;
                string? levelKey = LevelKeyResolutionLogic.ResolveLevelKey(
                    enumText,
                    objectName: null,
                    orderIndex: -1,
                    fallbackKey: CustomChartPlayLevelKey,
                    knownLevels: info.Levels);
                if (levelKey is null || !info.Levels.TryGetValue(levelKey, out string? levelValue))
                {
                    return;
                }

                object? levelItem = UnwrapAliveIl2Cpp(TryGetMemberByType(instance, "LevelItem", PlayCurrentLevelTextNames));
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
                (MethodInfo? setter, Action<object, string>? fastInvoke) = LevelItemSetterCache.GetOrAdd(
                    type,
                    static t =>
                    {
                        MethodInfo? method = ResolveSingleStringSetterMethod(t, LevelItemSetterCandidates);
                        return (method, CompiledMemberHelper.BuildSingleStringMethod(method));
                    });

                if (setter is null && fastInvoke is null)
                {
                    return false;
                }

                InvokeSingleStringSetter(setter, fastInvoke, levelItem, levelValue);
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
