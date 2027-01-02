using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Il2CppMikazuki.Player;
using Il2CppStargazer;
using Il2CppStargazer.Play;
using Il2CppStargazer.Title;
using Il2CppStargazer.Travel;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        // 무인 점검(config.txt SmokeTest=true, 기본 꺼짐). 타이틀 → 곡 선택 → 커스텀 곡 자동 연주 → 결과 화면까지 게임 함수로
        // 스스로 넘어가고 로그에 "[SmokeTest] PASS" 또는 "FAIL" 한 줄을 남긴다. 판정된 노트는 UserData\playtest-notes.txt에
        // "레인 시각(초) 판정" 줄로 남겨 tools/playtest/run.py가 따로 계산한 시각과 대조한다. 소리는 나지 않는다.
        // 자동 연주는 CustomConfig가 강제하고, 커스텀 곡과 자동 연주의 기록은 평소에도 SaveGuard가 저장하지 않는다.
        private static class SmokeTest
        {
            // run.py가 만드는 시험 곡. 없으면 hwa의 첫 곡으로 점검한다.
            private const string TestSongTitle = "000 playtest";
            private const float TickSeconds = 0.25f, SettleSeconds = 5f, ResultSeconds = 3f;
            private const float TrackListSeconds = 20f, ScreenTimeoutSeconds = 120f, PlayTimeoutSeconds = 900f;

            private enum Step { Title, MusicSelect, Playing, Done }

            private static readonly List<string> Notes = new List<string>();
            private static string _song = "";
            private static float _enteredAt, _nextTick;
            private static int _notBest;
            private static Step _step;
            private static bool _hooked;

            public static void OnSceneLoaded() => _enteredAt = Time.realtimeSinceStartup;

            public static void Tick()
            {
                AudioListener.volume = 0f;
                float now = Time.realtimeSinceStartup;
                if (now < _nextTick || _step == Step.Done)
                {
                    return;
                }

                _nextTick = now + TickSeconds;
                try
                {
                    Application.runInBackground = true;
                    Advance(now - _enteredAt);
                }
                catch (Exception ex)
                {
                    Finish(false, $"{_step} 단계에서 예외: {ex}");
                }
            }

            private static void Advance(float stayed)
            {
                if (_step == Step.Title && stayed > SettleSeconds && UnityEngine.Object.FindObjectOfType<TitleManager>() != null)
                {
                    MelonLogger.Msg("[SmokeTest] 무인 점검을 시작합니다. 소리 없이 커스텀 곡 하나를 자동 연주합니다. 창이 뒤로 가면 게임이 일시정지하니 끝날 때까지 앞에 두세요.");
                    _step = Step.MusicSelect;
                    StargazerGlobal.SceneLoadHandleFactory(EScenes.TravelMode).Load();
                }
                else if (_step == Step.MusicSelect && stayed > SettleSeconds)
                {
                    SelectSong(stayed);
                }
                else if (_step == Step.Playing)
                {
                    WatchPlay(stayed);
                }

                if (_step != Step.Done && stayed > (_hooked ? PlayTimeoutSeconds : ScreenTimeoutSeconds))
                {
                    Finish(false, $"{_step} 단계에서 더 나아가지 못함(창이 뒤로 가면 게임이 일시정지합니다)");
                }
            }

            private static void SelectSong(float stayed)
            {
                var manager = UnityEngine.Object.FindObjectOfType<MusicSelectManager>();
                var tracks = UnityEngine.Object.FindObjectOfType<TrackSelectLogic>()?._cachedTracks;
                if (manager == null || tracks == null)
                {
                    return;
                }

                int chosen = -1;
                for (int i = 0; i < tracks.Count; i++)
                {
                    var track = tracks[i];
                    if (track == null || track.Pointer == IntPtr.Zero)
                    {
                        continue;
                    }

                    if (track.TrackDisplayName == TestSongTitle)
                    {
                        chosen = i;
                        break;
                    }

                    if (chosen < 0 && TryGetAlbumForTrack(track) is not null)
                    {
                        chosen = i;
                    }
                }

                if (chosen < 0)
                {
                    // 곡 목록은 화면이 뜬 뒤에 채워진다.
                    if (stayed > TrackListSeconds)
                    {
                        Finish(false, "곡 목록에 커스텀 곡이 없음(hwa 폴더에 곡을 넣어 주세요)");
                    }

                    return;
                }

                _step = Step.Playing;
                _song = tracks[chosen].TrackDisplayName;
                var args = manager.currentHandle ?? new TravelArgs();
                args.PlayTrack = tracks[chosen];
                args.PlayLevel = ELevels.Cosmic;
                manager.StartRequest(args);
            }

            private static void WatchPlay(float stayed)
            {
                var player = UnityEngine.Object.FindObjectOfType<TravelPlayer>();
                if (player != null && !_hooked)
                {
                    _hooked = true;
                    player.add_TickJudged(new Action<TickEventData>(RecordTick));
                }

                if (!_hooked || player != null || stayed < ResultSeconds)
                {
                    return;
                }

                string notesPath = Path.Combine(MelonEnvironment.UserDataDirectory, "playtest-notes.txt");
                string payload = Notes.Count > 0 ? string.Join(Environment.NewLine, Notes) + Environment.NewLine : string.Empty;
                SafeTextReader.WriteAllTextAtomic(notesPath, payload);
                Finish(Notes.Count > 0 && _notBest == 0, $"'{_song}' 연주를 마침, 판정된 노트 {Notes.Count}개, 최고 판정이 아닌 노트 {_notBest}개");
            }

            private static void Finish(bool ok, string detail)
            {
                _step = Step.Done;
                string line = $"[SmokeTest] {(ok ? "PASS" : "FAIL")} — {detail}";
                if (ok)
                {
                    MelonLogger.Msg(line);
                }
                else
                {
                    MelonLogger.Error(line);
                }
            }

            private static void RecordTick(TickEventData data)
            {
                try
                {
                    // EJudgements의 최고 판정 값은 0이다.
                    var note = data?.noteObject?.Reference;
                    if (note == null || note.Pointer == IntPtr.Zero)
                    {
                        return;
                    }

                    int judge = (int)data!.judge;
                    if (judge != 0)
                    {
                        _notBest++;
                    }

                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"{(int)data.lane} {note.Timing:R} {judge}"));
                }
                catch (Exception ex)
                {
                    if (LogOnce("SmokeTest.RecordTick"))
                    {
                        MelonLogger.Warning($"[SmokeTest] 판정 기록 실패: {FormatExceptionMessage(ex)}");
                    }
                }
            }
        }
    }
}
