using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Il2CppMikazuki.Player;
using Il2CppStargazer;
using Il2CppStargazer.Play;
using Il2CppStargazer.Title;
using Il2CppStargazer.Travel;

[assembly: MelonInfo(typeof(Playtest.Driver), "playtest", "1.0", "화영왕")]
[assembly: MelonGame]

namespace Playtest;

/// <summary>
/// 타이틀 → 곡 선택 → 시험 곡 자동 연주 → 결과 화면까지 스스로 넘어가며, 게임이 만든 노트의 시각과 판정을
/// UserData\playtest-notes.txt 에 "레인 시각(초) 판정" 줄로 남긴다. 화면 전환은 모두 게임 함수로 한다(키 입력 없음).
/// </summary>
public class Driver : MelonMod
{
    private const string Title = "000 playtest";
    private static readonly List<string> Notes = new();
    private static float _enteredAt, _nextTick;
    private static int _step;
    private static bool _hooked;

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        _enteredAt = Time.realtimeSinceStartup;
        LoggerInstance.Msg($"SCENE {sceneName}");
    }

    public override void OnUpdate()
    {
        AudioListener.volume = 0f;
        float now = Time.realtimeSinceStartup;
        if (now < _nextTick) return;
        _nextTick = now + 0.25f;
        float stayed = now - _enteredAt;
        try
        {
            Application.runInBackground = true;
            if (_step == 0 && stayed > 4f && UnityEngine.Object.FindObjectOfType<TitleManager>() != null)
            {
                _step = 1;
                StargazerGlobal.SceneLoadHandleFactory(EScenes.TravelMode).Load();
            }
            else if (_step == 1 && stayed > 5f)
            {
                var manager = UnityEngine.Object.FindObjectOfType<MusicSelectManager>();
                var tracks = UnityEngine.Object.FindObjectOfType<TrackSelectLogic>()?._cachedTracks;
                if (manager == null || tracks == null) return;
                for (int i = 0; i < tracks.Count; i++)
                {
                    if (tracks[i].TrackDisplayName != Title) continue;
                    _step = 2;
                    var args = manager.currentHandle ?? new TravelArgs();
                    args.PlayTrack = tracks[i];
                    args.PlayLevel = ELevels.Cosmic;
                    manager.StartRequest(args);
                    return;
                }
                if (stayed < 20f) return;
                _step = 9;
                LoggerInstance.Error($"FAIL 시험 곡 '{Title}'이 목록에 없음");
            }
            else if (_step == 2)
            {
                var player = UnityEngine.Object.FindObjectOfType<TravelPlayer>();
                if (player != null && !_hooked)
                {
                    _hooked = true;
                    player.add_TickJudged(new Action<TickEventData>(OnJudged));
                }
                if (!_hooked || player != null || stayed < 3f) return;
                _step = 3;
                File.WriteAllLines(Path.Combine(MelonEnvironment.UserDataDirectory, "playtest-notes.txt"), Notes);
                LoggerInstance.Msg($"DONE {Notes.Count}");
            }
        }
        catch (Exception ex)
        {
            _nextTick = now + 2f;
            LoggerInstance.Error($"FAIL step{_step}: {ex}");
        }
    }

    private static void OnJudged(TickEventData data)
    {
        try
        {
            // EJudgements 의 최고 판정 값은 0
            var note = data?.noteObject?.Reference;
            if (note != null)
                Notes.Add(string.Create(CultureInfo.InvariantCulture, $"{(int)data.lane} {note.Timing:R} {(int)data.judge}"));
        }
        catch (Exception ex) { MelonLogger.Error($"FAIL 판정 기록: {ex.Message}"); }
    }
}
