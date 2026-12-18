[한국어](../docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [English](REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [日本語](../docs-ja/REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [简体中文](../docs-zh-CN/REFERENCE_CUSTOM_TRACK_PIPELINE.md)

> This is a translation of the Korean document.

# Custom Track Pipeline

Summarizes which hook does what from putting a custom song into the track list through playing it.

## Big Picture

Custom tracks are created **by cloning the official song "Starting Point."**
Because there is no way to construct a brand-new track from scratch in the game, we clone an existing track object and swap out its displayed contents.
This fact shapes the entire design below.

```
hwa/<folder>/                    CustomAlbum      1 folder = 1 song
      │
      ▼
TrackSelector.Set(List)          Clone startingpoint once per album → insert at front of list
      │                          Register clone's native pointer → album mapping
      ▼
INNER_TrackData.LoadJacketSprite Replace jacket   ┐
INNER_TrackData.LoadBGMClip      Replace audio    ├ Look up mapping to find & serve "my album"
INNER_TrackData.LoadPreviewClip  Replace preview  ┘
      │
      ▼
PlayerBase.Play(TravelArgs)      Remember currently playing album/difficulty, apply autoplay setting
      │
      ▼
INNER_PatternLoader._Load_b__5_0(Pattern)   Replace Layer.Areas with BMS chart
```

## Identifying Custom Tracks — Object Identity

**Neither display name nor `TrackID` can distinguish them.**

- Users freely change the display name via `info.txt`.
- `TrackID` is **completely identical** to the clone source (`startingpoint`). Using a `StartsWith` check misidentifies both the official "Starting Point" and "Starting Point (yomoha Jazz Arrange)" as custom tracks, injecting custom jackets and charts into official songs. This bug actually occurred.

**Selecting the clone source also prefers exact match for the same reason.** `CloneSourceSelection.Pick` first picks the track in the list whose ID is strictly `startingpoint`, only falling back to a prefix match (`StartsWith`) with a `[TrackSelector.Set]` warning if missing. With prefix matching alone, depending on list order, "Jazz Arrange" could be cloned as the source.
(This function is *only* for picking the clone source; *identifying* custom tracks uses only the pointer identity below.)

Therefore, we record **the IL2CPP native pointer of the objects we ourselves created** at injection time, and treat only objects carrying those pointers as custom.

```
Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)> InjectedCustomTrackAlbums
```

Because the pointer itself identifies "which album," jacket, audio, chart, and difficulty all locate their folder with one lookup.
A managed wrapper reference (`TrackRef`) is stored alongside to prevent GC collection and reuse of the native address.

**Clones are created once per album and reused continuously (2026-11-23).** Previously, whenever `TrackSelector.Set` was called with a new list (such as re-entering Travel mode), the registry was cleared and tracks were re-cloned, causing screens/result data still holding old clones to see them as official Starting Point and potentially bypass Save Guard. Now `InjectedCloneByAlbum` (album → clone) re-inserts existing clones, avoiding duplicate insertion when a clone is already present in the list (`CustomTrackInjectionLogic.FindAlbumsMissingFromList`, covered by xUnit).
Live check: on re-entry, `[TrackSelector.Set] … 적용=3/3 (재사용 3) 현재 트랙 수: 90` (applied=3/3 (reused 3), current track count: 90).

Related functions: `TryGetAlbumForTrack`, `RegisterInjectedCustomTrack`, `TryGetInjectedClone`
(`src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs`)

> `GetTrackIdText` (reading TrackID) is used **solely for choosing the clone source (`CloneSourceSelection.Pick`)**. Never use it for track identification.
> Already-injected clones (same TrackID) are excluded from clone source candidates.

## Jacket / Audio

| Target | Hook | Mechanism |
| --- | --- | --- |
| Jacket | `INNER_TrackData.LoadJacketSprite(Action<Sprite>)` | Skip original in Prefix (`return false`) and invoke callback directly |
| Audio | `INNER_TrackData.LoadBGMClip(Action<AudioClip>)` | Same as above |
| Preview | `INNER_TrackData.LoadPreviewClip(Action<AudioClip>)` | Same as above |

All three methods are **per-track-instance callback loaders** sharing the same signature, so they share the same pattern.
If the track is not custom or the file is missing, `return true` delegates to the original.

Because the callbacks are IL2CPP delegate wrappers rather than standard `Action<T>`, `Invoke` is located and called via reflection (see [CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md)).

Audio is decoded via `UnityWebRequestMultimedia.GetAudioClip` and cached; if requests arrive while decoding is still in progress, callbacks are queued and invoked together upon completion.

## Difficulty Display

**Never modify game metadata (`INNER_TrackMetaData.levelString`).**
Changing it causes loading to freeze permanently after entering a song.

Confirmed twice by experiment on 2026-08-08:

1. Writing 8/8/8 into the shared Dictionary → froze
2. Splitting into a clone-only Dictionary before writing (official track data untouched) → **still froze**

Since the only common variable between both tests was "value change," we concluded the difficulty string is not display-only but is read along the pattern asset loading path. Exactly where it is used internally cannot be verified because interop assemblies contain no method bodies.

So **we overwrite only the UI.** Each screen renders through a different component:

| Screen | Component | Setter | Applied At |
| --- | --- | --- | --- |
| Song Select | `Travel.FocusedTrackViewer` | `LevelUnit.Set(string)` | Postfix on the 4 probed methods |
| Difficulty Select | `Travel.LevelSelector.LevelSelector` | `LevelItem.FetchLevelText(string)` | `FetchTrackRecord` / `FetchJacektImage` Postfix |
| Gameplay | `Play.Widgets.CurrentTrackViewer` | `TextProvider.DoTextSetter(string)` | `Listen(IPlayManager)` Postfix |
| Results | `Travel.Result.PlayInfoViewer` | `LevelItem.FetchLevelText(string)` | `ShowPlayInfo(ITravelResultData)` Postfix |

All of them invoke **the game's own setters**, preserving original formatting and colors.

### Pitfalls Encountered on These Screens

- **Do not patch `LevelSelector.Refresh`.** It is called very frequently, and patching it causes `NullReferenceException`s inside `LevelSelector::Refresh` dozens of times per second. Reapplication uses `FetchTrackRecord` / `FetchJacektImage` instead.
- **`LevelSelector.SetTrack` is never actually called.** Verified on 2026-08-08 and removed from patch targets on 2026-11-15. Since the difficulty selector only opens for the currently focused song, the determination cached from `FocusedTrackViewer.currentTrack` is reused.
- **`SelectionItem<T>.selectedValue` is not an enum when read via reflection.** Because it is generic, reading it yields a pointer-like integer (observed: `847634592`). Instead, `LevelItem`'s object name (`Cosmic`/`Stellar`/`Void`) is used as the key. Trailing `(Clone)` and ` (number)` clone suffixes are stripped by `LevelKeyResolutionLogic.NormalizeUnityObjectName` (v1.2.29+), so even if prefabs are instantiated dynamically after an update, name matching takes precedence over ordinal fallback. Ordinal fallback also counts blank (`null`) entries in the list as slots (v1.2.34+; previously skipping nulls could shift later difficulties by one slot). The gameplay screen filters `TravelArgs`'s difficulty string with the same `ResolveLevelKey`.

## Autoplay

Sets `IsAutoPlay` in `PlayerBase.Play` Prefix.
The toggle comes from `autoplay` in `savecustomkey/config.txt` (read once at startup).
Because it applies regardless of song, when `autoplay=true`, Save Guard (`SaveGuardLogic` → `BlockOfficialAutoPlay`) also prevents official track autoplay results from being saved (v1.2.0).

## Note Effects (Sway / Speed Chaos)

Purely visual effects toggled by `NoteSway` and `NoteSpeedChaos` in `savecustomkey/config.txt`.
See [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md#note-effects) for config options.

Implementation: [`src/Hooks/Support/Play/NoteMotionSupport.cs`](../STARGAZER%20custom%20chart/src/Hooks/Support/Play/NoteMotionSupport.cs),
[`src/Hooks/Patches/Play/NoteMotionPatches.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/NoteMotionPatches.cs)

### Why Judgment Is Unaffected

Judgment is evaluated by `JudgementUnit.Judge(NoteObjectBase)` comparing the note's `Timing` (= `PrimitiveNote.Timing`, chart data) and playback time against `AcceptableTiming`. The note object's `RectTransform` never enters this path.
Thus **as long as only `RectTransform` is moved**, judgment, score, and records stay identical.

The game's speed fields (`NoteObjectBase.speedMultipleir`, `StargazerNote.MoveSpeed`) are **left untouched.**
Because there is no way to tell whether they affect rendering only or timing too (no method bodies in interop), Speed Chaos is also implemented by scaling position by the speed multiplier.

### Hook Points

Targets are `StargazerNote.Behaviour(Single)` and `StargazerLongNote.Behaviour(Single)`, **both** receiving Prefix, Postfix, and Finalizer (`[ThreadStatic] _noteMotionCallDepth` re-entrancy guard).

| Phase | Action |
| --- | --- |
| Prefix | Reverts the offset applied last frame to restore the original position to the game (checks `TransformPtr` equality to prevent permanent drift even across pause/resume) |
| Postfix | Applies the new offset relative to the position computed by the game |
| Finalizer | Safely restores the re-entrancy depth counter even if `Behaviour` throws |

- Parameter `deltatime` is **seconds remaining until the judgment line** (`NoteObjectBase.OnUpdate` passes `Timing - currentTime`). It turns negative after crossing the judgment line. Sway damping uses this value.
- Using a Prefix/Postfix pair ensures offsets **never accumulate**, whether the game writes absolute positions or adds onto the previous frame's position.
- Long notes override `Behaviour` separately, so both types are hooked. When the override calls `base.Behaviour`, it enters twice in one frame; `_noteMotionCallDepth` and a per-note frame guard filter out the second entry.
- On play exit / non-play scene load, `ResetPlaySessionState()` invokes `ResetNoteMotionState()` to immediately clear cached `RectTransform` references and active ticks; pruning runs on an active note-update tick counter (`_noteMotionActiveTick`) rather than wall-clock frames so live notes are never evicted even after a long pause.
- **This hook runs every frame for every note.** Never use the shared `HookPrefix`/`HookPostfix` (which include logging). When all settings are off, `Prepare()` returns `false` so zero hooks are installed.

> If `TargetMethods()` returns an **empty list**, Harmony tries to inspect attributes for targets and throws `"Undefined target method"`. Conditional patches must always suppress via `Prepare()`.
> This rule applies to **all patch classes**, not just note effects — see [Patch Target Resolution & Hook Health Summary (`HookHealth`)](#patch-target-resolution--hook-health-summary-hookhealth) below.

### Speed Chaos — Measuring Travel Direction Directly

**`StargazerNote.posRef` is NOT the judgment-line reference point.** Assuming from its name that it meant "position of the note at the judgment line" turned out wrong. On 2026-08-09, it measured **identical to the note's current position:**

```
[NoteMotion] First note: pos=(0,1435.7) posRef=(0,1435.7) deltatime=2.991s
```

So instead of guessing a reference point, we measure actual note movement across two frames:

```
v      = Δpos / Δdeltatime             (deltatime = time left to judgment line)
P(t)   = judgmentLine + v·t
P(t·f) = P(t) + v·t·(f-1)             (f = speed multiplier)
```

Everything computes purely **via offsets** without needing the judgment-line coordinates. Because the offset shrinks to 0 as `t` approaches 0, notes reach the judgment line on time regardless of multiplier — only apparent scroll speed changes.

Sway axis is also derived from this velocity (`|v.y| >= |v.x|` sways along X). Swaying perpendicular to travel direction produces true "side-to-side sway."

Because measurement takes two frames, velocity is unknown on a note's spawn frame. Leaving it unshifted would make the note snap abruptly on frame two, so **velocity is shared per lane**, allowing newly spawned notes to use the velocity already measured by another note in the same lane from frame one.
(Lane key is the `InstanceID` of the note's parent `Transform`.)

Once per song, `[NoteMotion] 진행 방향 측정: ...` (travel direction measured) logs the observed velocity.

## Chart Injection (2 Layers: Lambda Postfix + `onCompleted` Dual-Wrapper)

Replaces `Layer.Areas` wholesale inside the primary path (`INNER_PatternLoader._Load_b__5_0(Pattern)` Postfix) and the secondary backup path (`onCompleted` Dual-Wrapper installed in `INNER_PatternLoader.Load(TravelArgs)` Prefix).
See [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) for conversion rules.

- **Primary path**: Compiler-generated lambda (`_Load_b__5_0`). Even if a game update renumbers lambdas or moves closure classes (`__c`, `__c__DisplayClassN_M`), `ResolveLambdaMethod` tracks it via owning method (`Load`), exact signature (`Pattern`), and uniqueness.
- **Secondary path (Dual-Wrapper)**: In case the primary lambda hook becomes ambiguous or disappears, `INNER_PatternLoader.Load` Prefix wraps the instance's `onCompleted` (`Il2CppSystem.Action<Pattern>`, with type-based unique member fallback on renames).
- **Duplicate injection guard**: When both paths are live, `onCompleted` (=wrapper) runs inside the lambda body first, followed immediately by the lambda Postfix. `ProbeNoteArrayMembers` compares `Pattern`'s IL2CPP native pointer (`LastProbedPatternPtr`) to prevent injecting twice into the same pattern (managed wrappers may allocate a new instance per call, so `ReferenceEquals` is not used). Even when loaders are reused, the existing wrapper is re-anchored to `_activePatternLoaderWrapper` so it is not GC'd during async loading.
- **Clearing leading empty layers & safe Clear**: Collects all other layers' `Areas` before/after the first layer containing a template note into `extraLayerAreas` and clears them together, clearing the existing chart only after verifying `Areas.Add` type compatibility to prevent 0-note accidents.
- **Official song protection**: This callback fires whenever any pattern loads, official or custom. Both call sites and `TryInjectBmsChart` double-check `IsCustomChartPlayActive && CurrentPlayAlbum is not null` so it only intervenes on custom tracks.
- **Song restart handling**: `LastProbedPatternPtr` and `WrappedPatternLoaders` are cleared on every song start/restart (`PlayerBase.Play`), so freshly loaded patterns on restart are cleanly re-injected.
- If the album has no `.bms`, injection is skipped and **Starting Point's original chart** plays.

## Save Guard (Blocking Record Saves)

Because a custom track shares Starting Point's `TrackID`, saving results normally **overwrites the official Starting Point record.**

| Hook | Mechanism |
| --- | --- |
| `UserDataLoader+INNER_TrackRecordModule.SaveTrackRecord(ITravelResultData)` | Skips saving (`return false`) in Prefix if `PlayData.PlayTrack` is one of our injected tracks |

- Extracting `PlayData` (`TravelArgs`) → `PlayTrack` (`ITrackData`) from `result` uses `TryGetMemberByType` so it survives property renames.
- Even if a game update breaks extraction of `result` or `PlayTrack`, if `IsCustomChartPlayActive && CurrentPlayAlbum is not null`, **saving is defensively blocked (`return false`)** to protect Starting Point's record. Even outside custom plays, saving is blocked when official-song `AllPerfect` (`AllPerfect=true && AllPerfectCustomOnly=false`) or `autoplay=true` is active (also fail-closed if `TrackRecordSaveGuardPatch` throws, v1.2.2).
- If `PlayTrack` is extracted yet does not match an injected pointer while a custom song started the session (e.g., if an update clones/wraps tracks in result data), `BlockDefensiveTrackMismatch` blocks it as well (2026-11-20).
- Even if the save module class is renamed altogether, `PatchSpec.WithTypeScanFallback()` attaches to `SaveTrackRecord(ITravelResultData)` (including alternate names) as long as it is the **unique** concrete implementation game-wide. Because Il2CppInterop exposes interface `ITrackRecordModule` as a normal class, native class flags filter out interfaces/abstract classes (verified live; [rationale.md](../docs/handover/rationale.md) Tier 1 Step 4).
- Decision logic lives in pure helper `SaveGuardLogic.Evaluate` (unit tested).
- Implementation: [`src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs)

> **Out of scope (verified against dump 2026-11-20, updated v1.2.9).** Only `SaveTrackRecord` is blocked. Because `UserDataLoader+INNER_TrackRecordModule` is currently the sole `ITrackRecordModule` implementation, no other track-record save path exists. However, `ResultViewer`'s `RewardVolts` (`INNER_CurrencyModule.AddVolts`), `UpdateStatistics`, and `CheckAchievement` on the results screen still run on custom songs. With `UnlockAll` enabled, `GetVolts` is pinned at 999,999 so VOLT effects are unnoticeable, and achievements stay offline under Goldberg Emulator. Although the results screen (`ResultClear`/`ResultFail`) is a separate scene, `SaveGuardLogic.ShouldPreservePlaySession` keeps the play session active into the results scene, so if blocking them becomes necessary later, `INNER_CurrencyModule.AddVolts`/`ResultViewer.UpdateStatistics` Prefixes can be gated on the same custom-play check.

## Patch Target Resolution & Hook Health Summary (`HookHealth`)

Every `[HarmonyPatch]` class resolves target methods in `Prepare()` and reports per-feature counts to `HookHealth`
([`PatchTargetSupport.PrepareTargets`](../STARGAZER%20custom%20chart/src/Hooks/Support/Common/PatchTargetSupport.cs),
[`HookHealth.cs`](../STARGAZER%20custom%20chart/src/Core/HookHealth.cs)).

```csharp
private static readonly List<MethodBase> Targets = new List<MethodBase>();
private static bool Prepare() => PrepareTargets(Targets, specs, "FeatureName");
private static IEnumerable<MethodBase> TargetMethods() => Targets;
```

- **Phase separation (`HookPhase`)**: The shared dispatcher (`InvocationPatches.cs`) splits into `InvocationPrefixPatches` and `InvocationPostfixPatches`, attaching only the side (Prefix or Postfix) each target actually needs — eliminating empty opposite-side trampolines and `object[]` boxing overhead.
- **Logical-name dispatch**: `PrepareTargets` maps each actually patched `MethodBase` → `PatchSpec.LogicalName`, and `HookPrefix`/`HookPostfix` select `HookKind` by logical name rather than runtime method name. Thus alternate names (`WithAlternates`, e.g., `FetchJacektImage` → `FetchJacketImage`) or lambda fallback resolutions route cleanly to their intended handlers.
- **Safe skipping**: When zero targets are found, `Prepare()` returns `false` to skip **only that class**. Returning an empty list from `TargetMethods()` throws Harmony's `"Undefined target method"` exception and aborts all of `PatchAll`, so it must never return empty.
- **Status summary & update detection**: After all patches (including delayed ones) finish attempting, `HookHealth.LogSummary()` outputs one `[Health]` block showing `(applied / expected)` per feature; if `GameAssembly.dll` or `global-metadata.dat` sizes/timestamps (`savecustomkey/.game-fingerprint`, v2 format `v2|ga=…|meta=…`) differ from the last run, it prints a game update warning listing changed files and verification steps. Comparison rules live in pure `GameVersionLogic` (unit tested); v1 fingerprints (`size:Ticks`) and `meta=none` (file missing) compare only the `GameAssembly` part to avoid false positives, and `ga=none` is treated as `FirstRun`.
- **Steam build check**: Reads `steamapps/appmanifest_3446490.acf` and warns separately if `buildid` differs from `GameVersionLogic.PinnedSteamBuildId`, if an update is pending (`TargetBuildID` non-zero/non-empty and ≠ `buildid`, or `StateFlags` has any bit in `SteamStateFlagUpdatePendingMask` = `2 | 256 | 512 | 1024 | 1048576 | 2097152 | 4194304` — parsed as `long` since `StateFlags` is uint32), or if `AutoUpdateBehavior≠1` and the file is not read-only (quietly skipped if no ACF exists, treating the copy as standalone preserved outside Steam).
- **Critical feature escalation**: If any `HookHealth.CriticalFeatures` (currently `기록 보호(SaveGuard)`, `공용 훅(Prefix)`) is Failed/Partial or never reports even after `OnLateInitializeMelon` (suspected `PatchAll` abort), an extra `[Health][CRITICAL]` Error log is emitted.
- **Dispatch table self-check**: At startup, `ValidateInvocationHookTable` uses `PatchResolutionLogic.FindDispatchTableMismatches` to detect mismatches across `InvocationPatchSpecs` ↔ `HookKindsByLogicalName` ↔ `PrefixHookKinds` (phase) ↔ `FocusedHarmonyInvocationMethods` and reports `[HookPatch][table]` Errors (preventing silent breakage where a hook attaches but falls through to `HookKind.None`).

## Miscellaneous Observed Notes

- `INNER_TrackData._metaData` is an **auto-property**, not a field. Querying fields first fails.
- `SoundPlayer`'s actual namespace is `Il2CppStarlike.Sound`. No `Il2CppStargazer.Starlike` namespace exists.
- IL2CPP can share native implementations across reference-type generic methods. A patch placed on `Action<List<ITrackData>>.Invoke` once caught `Action<AudioClip>.Invoke` calls and emitted bogus logs. Argument-type guards are essential.
