[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# 🌟 STARGAZER Custom Chart (Sixtar Gate: STARGAZER custom chart mod)

> A MelonLoader-based runtime hooking and custom chart support mod for **Sixtar Gate: STARGAZER**.
>
> This game does **not officially support** custom charts. There is no editor and no Steam Workshop.
> So this mod works by cloning an official track and swapping in the chart at runtime.

⚠️ **Important notice**: This project is currently **under active development and experimentation (Work In Progress)**. The logic may be continuously updated and changed depending on the state of the actual implementation and on game patches.

This project is a modding solution that analyzes the behavior of the gameplay engine in detail, overrides the metadata and UI elements of custom tracks, and provides stable autoplay and judgment analysis tools.

---

## ✨ Key Features

### 🎵 Adding custom songs (Custom Albums)
* Each folder under `hwa/` in the game folder becomes one song. The official song "Starting Point" is cloned as many times as there are folders, and the clones are inserted at the front of the song list.
* The title and artist (`info.txt`, or `#TITLE`/`#ARTIST` in the BMS header if missing), jacket (`.png`/`.jpg`/`.jpeg`), and audio/preview (`.ogg`/`.mp3`/`.wav`) are replaced with the folder's contents. The difficulty number only changes what is shown on screen.
* The audio format is detected from the file contents, not the extension. For **Ogg Opus and FLAC**, which the game cannot play, an `[Album]` warning and conversion instructions (`ffmpeg … -c:a libvorbis`) are logged at startup, and the official audio is played instead. For **AAC/M4A** files that only had their extension changed to `.mp3`/`.ogg`, playback is attempted, but a warning that there may be no sound is logged together with conversion instructions.

### 🎼 BMS Chart Injection
* When you play a custom song, the entire chart is replaced with the contents of the folder's `.bms` right after the pattern is loaded.
* If you provide `cosmic.bms`, `stellar.bms`, and `void.bms` (or `*_cosmic.bms` and so on), a different chart can be used for each difficulty; otherwise it falls back to the default `.bms`. Charts with the `.bme`/`.bml` extensions are recognized by the same rules (`.bms` takes priority when they serve the same role).
* Each BMS measure maps directly to one `Area` in the game, and positions within a measure map to `BeatInfo` fractions. (Supports per-measure BPM changes (channels 03/08), measure length changes (channel 02), standard long notes (`#LNOBJ`/channels 51–59, 61–69), and 7K/2P lane mapping)
* For BMS charts with `#RANDOM`/`#IF` or `#SWITCH` branches, only branch 1 is read (branch n for `#SETRANDOM n`/`#SETSWITCH n`), so the chart is the same every time.

### 🎯 All-Perfect Mode
* On every key press, it forces the highest judgment, BLUE (BLUESTAR), regardless of timing error, reflects it 100% in the result/score/combo, and locks the visual effects accordingly.
* Applies four runtime patches: `JudgementExtension.FromTimeDiffernce`, `JudgementExtension.TryJudgeHead`, `TravelPlayer.INNER_Result.BufferProcess`, and `JudgementWidget.Watch`.
* It can be turned on and off with the `AllPerfect` option in `savecustomkey/config.txt` (default `false`), and `AllPerfectCustomOnly` (default `true`) restricts it to custom songs only. (If you enable it for official songs with `AllPerfectCustomOnly=false`, saving is blocked to prevent contaminating official records.)

### 🔓 Unlock All Songs and Remove VOLT Restrictions (Unlock All)
* Even in an offline, permanently preserved environment, all official songs can be played immediately without VOLT/DLC/adventure locks.
* Controlled by the `UnlockAll` option in `savecustomkey/config.txt` (`true`/`false`, default `true`); when it is off, the patch is not applied at all.

### 💾 Record Protection (Save Guard)
* Custom songs are clones of Starting Point, so they share the same TrackID. Saving them as-is would overwrite the official Starting Point record, so saving records for custom songs is blocked.
* Even if extracting the track from the result arguments fails because of a game update or similar, or the extracted track is not identified as a custom track, saving is defensively blocked as long as a custom song is being played.
* Even if the save module's class name changes, the mod automatically finds and hooks the save method as long as there is only one method with the same signature in the whole game (type rename fallback).
* VOLT rewards, statistics, and achievement tracking on the result screen are not blocked (VOLT is fixed at 999,999 when all songs are unlocked, and achievements are offline).

### ⚙️ Settings (`savecustomkey/config.txt`)
* You can turn autoplay (`autoplay`), All-Perfect mode (`AllPerfect`), unlock all (`UnlockAll`), and note effects (sway, fall speed chaos) on and off.
* Note effects only change where notes are drawn and do not affect judgment or score. Features whose settings are turned off (`AllPerfect`, `UnlockAll`, `NoteMotion`) do not install their runtime hooks at all, so their overhead is zero.

### 🛡️ Update Resilience & Hook Status Summary (`[Health]`)
* **Dual-path chart injection**: Even if the primary lookup by the compiler lambda (`_Load_b__5_0`) signature is blocked, the secondary `INNER_PatternLoader.onCompleted` dual wrapper (Dual-Wrapper) intercepts the pattern, and a duplicate guard based on the native pointer prevents injecting twice.
* **Type/name fallback resolution**: Includes alternate method names (`WithAlternates`), short type name fallback (`ResolveGameType`), unique-candidate fallback based on member type (`TryGetMemberByType`, including handling of collection container changes), and alternate name lookup for UI setters.
* **Hook status summary & binary fingerprint detection**: At startup, a `[Health]` block summarizes `(applied / expected)` for every feature at a glance, and a game update warning is printed if the fingerprint of `GameAssembly.dll` + `global-metadata.dat` (`savecustomkey/.game-fingerprint`) changes. It also warns if the `buildid` in the Steam ACF differs from the pinned build (`21205351`) or if automatic updates are not blocked, and reports a separate `[Health][CRITICAL]` error if record protection (SaveGuard) is not hooked. The number of custom songs actually inserted into the song list is also shown as `커스텀 곡 주입 (n/전체)` (custom song injection (n/total)).

### ⏱️ Log Throttling
* To keep logs from piling up at frequently called hook points, call logs for the same method are limited to at most 3 lines per second (`InvocationLogMaxPerWindow`), and audio/jacket serving and alternate resolution warnings are logged only once per key (`LogOnce`). If the same exception repeats in a hook that is called every time the song select cursor moves, only the 1st, 10th, 100th, … occurrences are logged.

---

## 📂 Directory Structure

```text
STARGAZER custom chart/
├── STARGAZER custom chart.slnx          # Visual Studio solution file
├── .gitignore                           # Excludes build outputs, VS settings, decompiled/·il2cpp_dump/·slices/
├── AGENTS.md / CLAUDE.md                # Agent handover and architecture / Dead Ends guide
├── README.md                            # This document
├── build.bat                            # Script to build the mod and deploy it to the Mods folder
├── tools/
│   ├── bodycheck/                       # net6 compile check of the mod itself without game DLLs (CI, standalone project)
│   └── release.ps1                      # Release: version check, build, tests, DLL packaging, tag, GitHub release
├── scripts/
│   ├── dump_il2cpp.ps1                  # Runs Il2CppDumper automatically
│   ├── decompile.ps1                    # Decompiles the game assemblies into decompiled/
│   ├── strip_bodies.py                  # Extracts only signatures from the decompiled output (called by decompile.ps1)
│   ├── check_text_hygiene.py            # UTF-8 / control character check for source and docs (CI, release.ps1)
│   ├── disasm.ps1                       # Assembly dump with symbol comments for a specific class/method
│   └── slice.ps1                        # Extracts PE slices (for static analysis)
├── docs/                                # Documentation (list and categories in docs/README.md)
├── STARGAZER custom chart.Tests/        # xUnit unit tests that need no game DLLs (net8.0)
└── STARGAZER custom chart/
    ├── STARGAZER custom chart.csproj    # C# project file (automatically copied to the game's Mods folder after build)
    ├── Properties/                      # Assembly information
    └── src/                             # Source code
        ├── Core/                        # Mod entry point (ModEntry.cs), hook status summary / update detection (HookHealth.cs), pure version-check logic (GameVersionLogic.cs)
        ├── Custom/                      # hwa album scan, multilingual info.txt / config.txt parser
        ├── Bms/                         # BMS parser (including a file timestamp cache)
        ├── Hooks/
        │   ├── Patches/                 # Harmony patch classes (shared hooks split into Prefix/Postfix stages, judgment, note effects, unlock, record protection)
        │   └── Support/                 # Processing called by the patches (track injection/cloning, jacket/audio, difficulty display, note effects, reflection/target resolution)
        └── Probes/                      # FocusedTrackViewer whitelist hooks and BMS chart injection (Probes/Notes)
```

---

## 🛠️ Development Environment

* **Language and framework**: C# / .NET 6.0 (mod itself) · .NET 8.0 (unit tests, `bodycheck`)
* **Modding tools**: MelonLoader, HarmonyLib
* **Target platform**: PC Steam (Sixtar Gate: STARGAZER, IL2CPP)

### 💻 How to build and deploy
1. Open the `STARGAZER custom chart.slnx` solution in Visual Studio, or run `build.bat` in the root. (`tools/bodycheck` is a standalone project, so build/run it separately when needed.)
2. After the build, the deploy target in `STARGAZER custom chart.csproj` automatically copies the DLL to the `Mods/` folder in the game directory.
3. Unit tests that do not depend on the game can be run with `dotnet test "STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj"`.
4. To check that the mod itself compiles for net6.0 without game DLLs, run `dotnet run --project tools/bodycheck -c Release` (this also runs in CI).
5. To release, on a PC with the game installed run `.\tools\release.ps1` (verification + `dist\STARGAZER custom chart.dll`) → `.\tools\release.ps1 -Publish` (tag and GitHub release). Bump the version in three places together: the csproj `<Version>`, `Properties/AssemblyInfo.cs`, and `## [버전]` (version) in `CHANGELOG.md`. To skip copying to the Mods folder, use `-p:SkipDeploy=true`.

Building requires `MelonLoader/Il2CppAssemblies/` in the game folder (the interop DLLs that MelonLoader generates when the game runs).
If this folder does not exist, launch the game once with MelonLoader and then build.

---

## 📝 Docs

For the full list of documents and how they are categorized, see **[docs-en/README.md](docs-en/README.md)**.

Frequently used documents:
* [Custom song creation guide](docs-en/GUIDE_CUSTOM_ALBUM.md) — `hwa` folder layout, `info.txt`, `config.txt`
* [BMS conversion rules](docs-en/REFERENCE_BMS_CONVERSION.md) — channel/lane mapping, fraction mapping, long notes
* [Custom track pipeline](docs-en/REFERENCE_CUSTOM_TRACK_PIPELINE.md) — which hook does what
* [All-Perfect judgment system](docs-en/REFERENCE_ALL_PERFECT.md) — structure for forcing the highest judgment through four-way hooking
* [Changelog (CHANGELOG)](CHANGELOG.md) — records of refactoring, improvements, and tests (older logs are in `docs/archive/`)

---

## 👥 Credits

| Name | Role |
| --- | --- |
| **화영왕** ([@magjangin](https://github.com/magjangin)) | Planning · development · in-game verification |
| **Claude** (Anthropic) | Code writing and game internals analysis assistance |
| **Antigravity** (Google) | Code writing and game internals analysis assistance |

[ILSpy](https://github.com/icsharpcode/ILSpy) is used to analyze the game assemblies, and
[MelonLoader](https://github.com/LavaGang/MelonLoader) and [HarmonyLib](https://github.com/pardeike/Harmony) are used for runtime hooking.

This mod does not redistribute any game files or audio. The charts, audio, and jackets for custom songs are prepared by the users themselves.
