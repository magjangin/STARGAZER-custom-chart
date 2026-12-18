[한국어](../docs/TRACK_METADATA_REFERENCE.md) · [English](TRACK_METADATA_REFERENCE.md) · [日本語](../docs-ja/TRACK_METADATA_REFERENCE.md) · [简体中文](../docs-zh-CN/TRACK_METADATA_REFERENCE.md)

> This is a translation of the Korean document.

# Il2CppStargazer Track Metadata Reference

Reference guide for track metadata structures and debug analysis logs inside `Sixtar Gate STARGAZER`.

---

## 1. Captured Live Debug Log (Reference Log)

The log below is an actual runtime dump parsed when accessing internal track data for `startingpoint` (original and cloned injection) on the song select screen.

> The `[Accessor]` / `[TrackMetaDump]` hooks (display-name getter hooks) that produced this log are no longer in the current codebase.
> Today display names are written directly into cloned metadata rather than altered in getters. Treat this strictly as a historical record showing member layout.

```log
[22:17:29.411] [STARGAZER custom chart] [Accessor][TrackDisplayName] trackId=startingpoint result=Starting Point
[22:17:29.412] [STARGAZER custom chart] [TrackMetaDump] caller=Accessor.TrackDisplayNamePostfix metaType=Il2CppStargazer.TrackLoader+INNER_TrackMetaData id=startingpoint display=Starting Point displayEN=? bundle=<none> episode=<none>
[22:17:29.417] [STARGAZER custom chart] [TrackMetaDump] members (20): P:trackid(W)=startingpoint, P:displayName(W)=Starting Point, P:displayNameEN(W)=<null>, P:order(W)=20241015, P:composer(W)=LucaProject, P:licenseCopy(W)=<null>, P:artistInfos(W)=Il2CppSystem.Collections.Generic.Dictionary`2[System.String,System.String], P:category(W)=Original, P:bgaOFfset(W)=0, P:bgaExist(W)=True, P:lockType(W)=<null>, P:unlockValue(W)=<null>, P:levelString(W)=Il2CppSystem.Collections.Generic.Dictionary`2[Il2CppStargazer.Travel.ELevels,System.String], P:_extraLevels(W)=Il2CppSystem.Collections.Generic.List`1[Il2CppStargazer.TrackLoader+INNER_ExtraLevelData], P:ExtraLevelList(R)=Il2CppSystem.Collections.Generic.List`1[System.String], P:ObjectClass(R)=2217587472464, P:Pointer(R)=2226826956288, P:WasCollected(R)=False, F:isWrapped(RW)=False, F:pooledPtr(RW)=2226826956288
```

---

## 2. `INNER_TrackMetaData` Member Analysis (Member Specifications)

Runtime property (`P:`) and field (`F:`) listing on `INNER_TrackMetaData` (inherits `Il2CppSystem.Object`).
*(W = Writable, R = Read-only, RW = Read/Write)*
Types are based on signatures in `decompiled/Assembly-CSharp/Il2CppStargazer/TrackLoader.cs`.

| Member Name | Type / Characteristics | Example Runtime Value | Purpose & Description |
| :--- | :--- | :--- | :--- |
| **`P:trackid`** (W) | `System.String` | `"startingpoint"` | Unique song identifier (lowercase ASCII) |
| **`P:displayName`** (W) | `System.String` | `"Starting Point"` | Default in-game song title |
| **`P:displayNameEN`** (W) | `System.String` | `<null>` | Song title shown in English mode |
| **`P:composer`** (W) | `System.String` | `"LucaProject"` | Composer name |
| **`P:artistInfos`** (W) | `Il2CppSystem.Collections...` | `Dictionary<string, string>` | Per-language-code (`KR`, `EN`, `JP`, `CN`, `TW`) artist dictionary |
| **`P:category`** (W) | `System.String` | `"Original"` | Song category (e.g., Original, Licensing, etc.) |
| **`P:order`** (W) | `System.Int32` | `20241015` | Sort order value (usually release-date formatted) |
| **`P:bgaOFfset`** (W) | `System.Single` | `0` | Sync offset adjustment for Background Animation (BGA) |
| **`P:bgaExist`** (W) | `System.Boolean` | `True` | Whether a BGA video exists |
| **`P:licenseCopy`** (W) | `System.String` | `<null>` | License copyright text |
| **`P:lockType`** (W) | `System.String` | `<null>` | Unlock-type control property |
| **`P:unlockValue`** (W) | `System.String` | `<null>` | Required condition value for unlocking |
| **`P:levelString`** (W) | `Il2CppSystem.Collections...` | `Dictionary<ELevels, string>` | Difficulty rating display strings |
| **`P:_extraLevels`** (W) | `Il2CppSystem.Collections...` | `List<INNER_ExtraLevelData>` | Extra special-pattern difficulty data |
| **`P:ExtraLevelList`** (R) | `Il2CppSystem.Collections...` | `List<string>` | Read-only list of extra levels |
| **`P:Pointer`** (R) | `System.IntPtr` | `2226826956288` | Actual in-memory IL2CPP native object pointer |
| **`F:pooledPtr`** (RW) | `System.IntPtr` | `2226826956288` | Pooled memory pointer |
| **`F:isWrapped`** (RW) | `System.Boolean` | `False` | Wrapped status flag |

---

## 3. Hints for Creating Custom Songs & Injecting Metadata

* **`Pointer` is for identification**:
  `Pointer` is the native object address pointed to by the IL2CPP wrapper. This mod does not patch memory directly; it uses `Pointer` solely to distinguish injected cloned tracks from official tracks (`Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)>`)
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#identifying-custom-tracks--object-identity)).
* **Dictionary field (`artistInfos` independent clone)**:
  Because `artistInfos` is an `Il2CppSystem.Collections.Generic.Dictionary<string, string>`, keeping a shallow copy during cloning overwrites the official `"Starting Point"` dictionary. Current code (`TrackSelectorCloningSupport` / `TrackSelectorReflectionSupport`, v1.2.9–v1.2.10) creates a fresh `Il2CppSystem.Collections.Generic.Dictionary<string, string>`, populates custom artist names for all keys present in the original plus `KR`/`EN`/`JP`/`CN`/`TW` (from v1.2.31 onward, overwriting other original language keys too so official artists never leak even if updates add new language keys), and never mutates the existing dictionary in-place if replacement fails.
* **Do NOT modify `levelString`**:
  Changing it causes loading to freeze after entering a song (observed 2026-08-08). Only the UI difficulty text is overwritten
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#difficulty-display)).
