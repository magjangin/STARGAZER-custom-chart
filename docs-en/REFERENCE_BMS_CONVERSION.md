[한국어](../docs/REFERENCE_BMS_CONVERSION.md) · [English](REFERENCE_BMS_CONVERSION.md) · [日本語](../docs-ja/REFERENCE_BMS_CONVERSION.md) · [简体中文](../docs-zh-CN/REFERENCE_BMS_CONVERSION.md)

> This is a translation of the Korean document.

# BMS → STARGAZER Chart Conversion Rules

Implementation: [`src/Bms/BmsChart.cs`](../STARGAZER%20custom%20chart/src/Bms/BmsChart.cs) (parser),
[`src/Probes/Notes/HookNoteProbes.BmsInject.cs`](../STARGAZER%20custom%20chart/src/Probes/Notes/HookNoteProbes.BmsInject.cs) (game injection).

The parser (`BmsChart`) is a pure text parser with no dependency on game objects, Harmony, Unity, or `MelonLogger`.
It only pairs with auto encoding detection (`SafeTextReader`).

## Overall Flow

```
BMS text
  └─ BmsChart.TryParse       Per-measure note list (fraction position + note kind)
       └─ TryInjectBmsChart  Clear Layer.Areas and create an Area per measure → add Notes
```

Injection happens at `StargazerPlayer+INNER_PatternLoader._Load_b__5_0(Pattern)`.
This is right after the game finishes reading the original pattern, and one original note is used as a **template** to obtain the actual IL2CPP types of `Note` / `Area` / `BeatInfo` / `NoteProperty`.
Therefore, loading the original pattern must succeed.

## Position Mapping — Fraction-to-Fraction Directly

BMS writes intra-measure positions as `i/N` (`N` is the slot count of that channel's data).
Because the game's `BeatInfo` is also a `BeatIndex / BeatSplit` fraction, **we map fraction to fraction directly without converting to seconds.**

```
beatIndex   = (slotIndex × beatsPerMeasure) / GCD
beatSplit   = (slotCount)                   / GCD
```

Because we never convert to time and back, no floating-point drift occurs.

- One `Area` = one measure (default 4/4 = 4 beats; ratio adjustable via channel 02). Confirmed via measurement on 2026-07-09 ([WORKLOG_03](../docs/archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md)).
- `BeatInfo` is the **relative position from the start of the `Area` that owns the note.**
- `Area.Duration` and `KickIntervalTime` are read-only and left untouched; the engine computes them from `AreaBPM` + `length`.
- **Measures without notes are also filled with empty `Area`s.** Every measure from 0 up to the last measure number is created without gaps.
  Skipping empty measures shifts subsequent notes earlier by a full measure (`240 / bpm` seconds), causing desync and ending the chart before the song ends (fixed 2026-08-10).

## Channel ↔ Lane Mapping

In code, `BmsChannelLaneOrder = { 16, 12, 13, 11 }`, and the n-th channel of the array is assigned to `Layer.Lanes[n]`.

| BMS Channel | `Layer.Lanes` Index | Direction (from code comments) |
| --- | --- | --- |
| 16 | 0 | Up |
| 12 | 1 | Down |
| 13 | 2 | Left |
| 11 | 3 | Right |

> **Needs confirmation.** The Direction column merges two statements from code comments.
> While `Lanes[0..3]` being Up/Down/Left/Right is observed, which of 11/12/13 maps to Right relies on the **assumption** `"starting clockwise from 16, assign 11, 12, 13 in ascending order"`.
> Previous docs listed 12=Right, 13=Down, 11=Left, which conflicted with the array above and was corrected.
> Actual in-game drop directions for each channel should still be verified once.

Because actual `LaneUID` strings (`L0`, `L1`…) can vary by song, **they are not hardcoded and are queried sequentially from `Layer.Lanes` at runtime.**

Notes on unmapped channels are skipped, logging `skippedByChannel=N(channels=...)` on completion. Notes dropped due to BeatInfo/Note construction or `notes.Add` failure are counted separately as `notesFailed=N` with a warning, and warnings are also logged if fewer than 4 lane UIDs are found on the Layer or if some Areas fail to insert into `Layer.Areas` (v1.2.24).

## Special Channel Support Status

| Channel | Meaning | Status |
| --- | --- | --- |
| 01 | Auto BGM playback | Ignored (song audio uses `music.ogg`) |
| 02 | Measure length change | **Supported** — reads `#mmm02:<ratio>` and scales `Area.length` and intra-measure note `BeatInfo` proportionally |
| 03, 08 | BPM change | **Supported** — sorts channel `03` (hex BPM) and channel `08` (`#BPM<id>` reference, including 3-digit extended `#BPM001`) by beat slot and applies to per-measure `Area.AreaBPM` (multiple BPM changes within one measure approximate to the last BPM with a warning) |
| 09 | STOP | **Supported** (v1.7.0) — time stops for `#STOP<id> <value>` (value/192 of a 4/4 measure). The measure is split and an `Area` of that length is inserted, measured with the BPM after a change at the same position; notes at the stop are hit before it. Scrolling does not pause |

Charts containing STOP do not convert accurately yet.

- Song BPM is read from lines with whitespace after `#BPM` such as `#BPM 140`, while indexed definition lines such as `#BPM01 180` / `#BPM001 180` are collected separately for channel `08` references.
- 1P 7K/9K extended keys (`14`/`15`/`18`/`19`) and 2P channels (`21~29`) are automatically normalized onto the 4 core directional channels (`11`/`12`/`13`/`16`) (`NormalizeToCoreChannel`):
  - `14`/`24`/`26` → `16` (Up), `15`/`22`/`25` → `12` (Down), `19`/`23`/`29` → `13` (Left), `18`/`21`/`28` → `11` (Right).
  - Non-playable channels such as BGA (`04`/`06`/`07`) and invisible (`31..49`) are filtered during parsing to prevent inflating trailing empty measures or overwriting with a 0-note chart. Non-numeric channel numbers (e.g., `1A`) are skipped outright.
- Alongside `#LNOBJ <id>` (supports multiple `#LNOBJ` declarations; promotes the immediately preceding `Normal` note per raw channel to `HoldStart` and the target note to `HoldEnd`) and long-note channels `51~59` (1P) / `61~69` (2P) (sorts by measure/beat per raw LN channel and alternates `HoldStart`/`HoldEnd`; an odd trailing unclosed note is downgraded to a normal note with a warning), all `#WAV` filename rules below are also supported.
- Extended directives such as `#WAVVOL`/`#WAVPAN`/`#WAVCMD` and `#BPMMAX`/`#BPMMIN`/`#BPMINFO` are ignored rather than misread as `#WAV`/`#BPM<id>` definitions; even in charts mixing `#WAV` hold pairs and `#LNOBJ`, properly paired `HoldEnd`s are preserved and only orphaned `HoldEnd`s are cleaned up. When flow-control directives such as `#RANDOM`/`#SETRANDOM`/`#IF`/`#ELSEIF`/`#SWITCH`/`#CASE` are detected, a warning is logged noting that all branches are merged.
- Measure data lines whose length is not a multiple of the sound-ID width (2 or 3 chars) cannot be parsed for notes and are skipped with a count warning (check whether 2-digit lines were mixed into an extended chart). A single mid-measure BPM change logs an approximation warning noting that it applies from the start of the measure.
- Trailing orphan `02`/`03`/`08` lines past the last note measure and unmapped channels (`17`/`27`/`57`/`67`) are ignored so they do not bloat trailing empty measures.

## Extended Sound IDs (3 Digits)

Standard BMS encodes sound IDs in 2-digit base-36. When exceeding 1,296 definitions, an extended format uses 3 digits.

- **Detection**: If the ID portion of a `#WAV` header is 3 characters long, the chart is treated as extended format.
- In extended format, note data is sliced **3 characters at a time** instead of 2.
- If a sliced token starts with `0`, it is stripped and normalized onto the existing 2-digit scheme (`002` → `02`).

```
#WAV001 normal.wav      ->  id 01
#WAV002 hold 시작.wav   ->  id 02
#WAV003 hold 끝.wav     ->  id 03
#WAV016 music.ogg       ->  id 16

#00512:000002000000000003000000    3 chars each: 000 002 000 000 000 003 000 000
```

## Long Notes

**Determined by `#WAV` filename rather than sound ID number**, so meaning stays intact even if IDs are renumbered. Recognizes Korean, English, Chinese, and Japanese keywords alike.

| Filename Condition | Note Kind | Game `NoteProperty.linked` |
| --- | --- | --- |
| (`hold` / `long` / `롱` / `长` / `長`) + (`시작` / `start` / `head` / `开始` / `開始` / `起始` / `起点` / `头` / `頭`) | HoldStart | `StartPoint` |
| (`hold` / `long` / `롱` / `长` / `長`) + (`끝` / `end` / `tail` / `结束` / `終了` / `终止` / `终点` / `尾`) | HoldEnd | `EndPoint` |
| Anything else | Normal | `None` |

Case-insensitive. Classification results are logged at injection time (by default, a 1-line summary of total count and hold marker count; per-ID breakdown when `RuntimeProbeLogging=true`).

```
[BmsInject] 사운드 ID 분류: 총 4개 (홀드 마커 2개)
[BmsInject] 완료: ... notesCreated=553(hold 3시작/3끝) ...
```

A warning is logged if start and end counts do not match.

When a hold crosses a measure boundary, its start and end land in different `Area`s.
Game original charts were observed splitting pairs across adjacent `Area`s the same way, so we follow that convention,
**though holds spanning across measures have not yet been verified live in-game.**

## Regarding Note Sounds (Keysounds)

The game's `Note` has no field specifying "which sound this note plays."
Hit sounds are handled statically by the game's SFX system (`SoundPlayer.PlaySFX`).

Thus the converter only cares **whether a note exists at a given position**; BMS keysounds (`normal.wav`, etc.) are not played in-game.
Sound IDs are read solely for identifying long notes.

## Verification Status

Confirmed using `hwa2.bms` (73 measures, 553 notes):

- Extended 3-digit format detection — all 249 data lines split cleanly into multiples of 3
- Channel 11/12/13/16 note conversion and in-game reflection — `areasCreated=73 notesCreated=552`
- (Legacy version note) 1 unmapped channel (21) skipped — since v1.2.7, channel 21 normalizes onto core channel `11` and reflects properly

Not yet verified in-game:

- Live creation of long notes (`#WAV` keywords / `#LNOBJ` / channels `51~59`·`61~69` — parser & unit tests complete)
- Holds spanning across measures
- In-game verification of per-measure BPM changes via channels `03`/`08` and channel `09` stops (parser & unit tests complete)
- In-game verification of measure length changes via channel 02 (parser & unit tests complete)
