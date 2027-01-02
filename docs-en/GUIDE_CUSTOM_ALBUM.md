[한국어](../docs/GUIDE_CUSTOM_ALBUM.md) · [English](GUIDE_CUSTOM_ALBUM.md) · [日本語](../docs-ja/GUIDE_CUSTOM_ALBUM.md) · [简体中文](../docs-zh-CN/GUIDE_CUSTOM_ALBUM.md)

> This is a translation of the Korean document.

# Creating Custom Songs (Albums)

Creating a folder under `hwa` inside the game directory turns it into one custom song.
Creating multiple folders adds that many songs to the list.

```
Sixtar Gate STARGAZER/
├── hwa/
│   ├── どりーむもーど/          <- Song 1
│   │   ├── hwa2.bms             Chart
│   │   ├── music.ogg            Audio
│   │   ├── Thumbnail.png        Jacket
│   │   ├── info.txt             Song info
│   │   ├── normal.wav           BMS keysounds (unused in-game)
│   │   ├── hold 시작.wav
│   │   └── hold 끝.wav
│   └── another_song/            <- Song 2
│       └── ...
└── savecustomkey/
    └── config.txt               Mod configuration
```

Both folders are created automatically when you launch the game for the first time.

## Files Inside the Folder

Filenames are searched in the order below. If an earlier entry is missing, the next one is used.

| Role | Search Order |
| --- | --- |
| Chart | Per-difficulty files (`cosmic.bms`, `stellar.bms`, `void.bms` or `*_cosmic.bms` / `*-cosmic.bms` / `* cosmic.bms` / `*(cosmic).bms` / `*[cosmic].bms`, etc.) → fallback to default `*.bms` (first alphabetically). `.bme` (7/9-key extension) and `.bml` (long notes) extensions use the same syntax and are supported; when multiple extensions exist for the same role, priority is `.bms` → `.bme` → `.bml` (for difficulty files, exact name `cosmic.*` takes priority over extension). `.pms` (Pop'n) uses a different channel layout and is not used |
| Audio | `music` / `bgm` / `audio` / `song` / `track` / `음원` / `음악` / `音乐` (`.ogg` `.mp3` `.wav`) → largest `*.ogg` → largest `*.mp3` (warns if multiple) |
| Preview | `music_preview` / `preview` / `bgm_preview` / `미리듣기` / `프리뷰` / `试听` (`.ogg` `.mp3` `.wav`) → falls back to main audio if missing |
| Jacket | `jacket` / `cover` / `thumbnail` / `illust` / `illustration` (`.png` `.jpg` `.jpeg`), `자켓` / `커버` / `썸네일` / `일러스트` (`.png` `.jpg` `.jpeg`), `封面` / `封套` / `曲绘` / `插图` (`.png` `.jpg` `.jpeg`) → fallback to first image in folder (`.png` `.jpg` `.jpeg`, excluding background images like `bg.*`, max 32MB) |
| Info | `info.txt` → first `*.txt` (excluding `readme.txt`, `license.txt`, `changelog.txt`, `credits.txt`) |

- **Hot reload**: If you modify `.bms`, audio, or jacket files while the game is running, changes to file modification time (`LastWriteTimeUtc`, plus file size for `.bms`) are detected and automatically reloaded on the next load (existence/mtime checks for audio and jackets are throttle-cached at most once every 2 seconds).

There is a reason the extension-only audio fallback is limited to `.ogg`/`.mp3`. Folders often contain BMS keysounds (`*.wav`), and picking an arbitrary `.wav` as song audio would play a short keysound instead. If you put song audio as `.wav`, be sure to use a designated name like `music.wav`, or preferably use `.ogg`/`.mp3`. Many BMS packages also store keysounds as `.ogg`, so when no named candidate exists, the **largest** `.ogg` (or `.mp3` if none) is chosen rather than the alphabetically first file.

**Audio codec notice (v1.2.32+):** The game (Unity) plays only **Ogg Vorbis, MP3, WAV, and AIFF**. `.ogg` files created by YouTube downloaders are often **Opus** rather than Vorbis, and FLAC is not playable either. When reading file headers, if the mod detects Opus/FLAC, it skips decoding and logs `[CustomBgm] 재생할 수 없는 음원 형식입니다` (unplayable audio format) along with conversion instructions (in this case, the official Starting Point audio plays instead). From v1.2.38 onward, scanning albums at startup also prints an `[Album]` warning in advance. Re-encode to Vorbis such as `ffmpeg -i input -c:a libvorbis -q:a 6 music.ogg`. Files whose extension disagrees with their contents (e.g., an MP3 named `.ogg`) log a warning and are loaded using their actual format. For **AAC/M4A** files whose extension was simply renamed to `.mp3`/`.ogg` (such as YouTube `.m4a` extracts), Unity playback is not guaranteed, so the mod does not block them and attempts loading by extension while logging `[Album]`/`[CustomBgm]` warnings advising `"if there is no sound, convert to Vorbis/MP3"` (since Full Audit #3). Previously AAC ADTS frames were misidentified as MP3.

Folders missing both a chart and audio are not recognized as songs and are skipped (reasons are logged).

If at least one of the two is present, it is recognized as a song, **but whichever file is missing falls back to the cloned source Starting Point's original.**

| Missing File | Result |
| --- | --- |
| `*.bms` (including `.bme`/`.bml`) | Plays Starting Point's original chart |
| `Audio file` | Plays Starting Point's original audio & preview |
| Jacket image | Displays Starting Point's original jacket |

## info.txt

```
곡 제목 : どりーむもーど
아티스트 : 화영왕
난이도 : cosmic, stellar, void
cosmic = 8
stellar = 8
void = 8
```

- Both `:` and `=` delimiters (including full-width `：` / `＝`) work. Encodings UTF-8 (with or without BOM), UTF-16, UTF-32, Korean (CP949), Japanese (Shift-JIS), and Chinese (GB18030/GBK) are auto-detected.
- Title key also accepts `제목`, `title`, `name`, `曲名`, `歌曲名称`, `歌名`, `标题`, `曲目`.
- Artist key also accepts `artist`, `composer`, `작곡`, `艺术家`, `作曲`, `曲师`, `曲目作者`, `作者`.
- Difficulty keys recognize `cosmic` (`코스믹`/`宇宙`/`星空`), `stellar` (`스텔라`/`恒星`/`恆星`), and `void` (`보이드`/`虚空`/`虛空`).
- If no title is given, **`#TITLE` from the BMS header** is used, and if absent, **the folder name** is displayed as the song title.
- If no artist is given, **`#ARTIST` from the BMS header** is used, and if absent, the default (`화영왕`) is displayed. Title and artist fall back independently, so if `info.txt` only specifies a title, the artist still comes from the BMS. (Even without `info.txt`, BMS alone displays song metadata properly. `#SUBTITLE`, etc. are not used.)
- Text files (`info.txt`, `config.txt`, `.bms`) are read up to **16MB**. Exceeding this cap skips reading and logs an `[Album]` warning (a safeguard so stray large files in the folder do not slow startup).
- The `난이도 :` (difficulty) line is for human readability; what actually takes effect are the individual `cosmic` / `stellar` / `void` lines.

Difficulty numbers **only change the on-screen display.** Internal game data is left untouched, because modifying it causes loading to freeze after entering a song (see [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#difficulty-display) for details).

## savecustomkey/config.txt

If a key name is misspelled (e.g., `AllPerfet`), that line is ignored and `MelonLoader/Latest.log` logs `[Config] 알 수 없는 설정 … 의 오타인지 확인하세요` (unknown setting — check for typo) (v1.2.1). `[Config]` warnings are also logged when values fail to parse.

- If the file does not exist, a new one is generated with defaults.
- When new settings are added in mod updates, **only missing entries are appended to the end of the file.** Existing modified values remain intact.
- Lines starting with `#` and anything after an inline `#` are comments. Both `=` and `:` delimiters (including full-width `＝` / `：`) work.
- Values wrapped in quotes (`"true"`, `'1.5'`, `“on”`) are parsed cleanly. If the same key appears multiple times, **the last value** wins and `[Config] … 여러 번 적혀 있습니다` (defined multiple times) is logged; an empty value (`autoplay =`) uses the default and logs a warning.
- Numeric values accept full-width digits (`０．６`, `３２`). Values using a comma as decimal separator (`0,6`) are parsed as `0.6` with a `[Config] … 쉼표(,)를 소수점으로 읽었습니다` warning — do not put commas in numbers, as even thousands separators like `1,000` become `1.0` (v1.2.37+).
- Boolean values accept `true/false`, `on/off`, `yes/no`, `1/0`, `켜기/끄기`, `켜짐/꺼짐`, `사용/사용안함`, `예/아니오`, `是/否`, `开/关`, `开启/关闭`, `启用/禁用`, `对/错`.
- Decimal separator is always `.` (`0.8`), regardless of locale.
- **Settings are read once at game startup.** Restart the game after editing.
- Keys not in the tables below are ignored, and if suspected to be a typo, a close-match suggestion is logged to `MelonLoader/Latest.log`.
- If the file cannot be read or a value cannot be parsed, that setting falls back to the default below (with a log warning).

### Play & Unlock

| Key | Default | Description |
| --- | --- | --- |
| `autoplay` | `false` | Force autoplay (`true` = auto play; official song scores are not saved while active) |
| `AllPerfect` | `false` | All-Perfect judgment mode (`true` = forces highest BLUE judgment on every key press with zero timing error and 100% result reflection, `false` = normal judgment with judgment hooks skipped) |
| `AllPerfectCustomOnly` | `true` | Restrict `AllPerfect=true` to custom songs only (`true` = custom songs only, `false` = also applies to official songs and blocks saving official records) |
| `UnlockAll` | `true` | Unlock all songs & remove VOLT limits (`true` = play all official tracks immediately without VOLT/DLC/adventure locks and display 999,999 VOLT, `false` = keep default locks) |
| `BgmCacheMaxEntries` | `24` | Max custom BGM `AudioClip` entries kept in memory (`0` = unlimited; evicts least-recently-used clip first via LRU when exceeded) |
| `JacketCacheMaxEntries` | `32` | Max custom jacket `Sprite`/`Texture2D` entries kept in memory (`0` = unlimited; evicts least-recently-used jacket first via LRU when exceeded) |

### Debug Logs

| Key | Default | Description |
| --- | --- | --- |
| `VerboseInvocationLogging` | `false` | Whether to log Harmony hook invocations |
| `FocusedHarmonyInvocationLogging` | `true` | Log only key hooks when `VerboseInvocationLogging` is enabled |
| `RuntimeProbeLogging` | `false` | Whether to output detailed runtime probe logs |
| `TrackSelectorVerboseLogging` | `false` | Whether to output detailed `TrackSelector.Set` injection logs |
| `SmokeTest` | `false` | Unattended check (`true` = on launch, auto-plays one custom song with the sound muted and logs `[SmokeTest] PASS`/`FAIL`. Nothing is saved; keep the game window in front until it ends) |

### Note Effects

These have **zero effect on judgment.** Only the rendered positions change; judgment, score, and records stay identical
(for why, see [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#note-effects-sway--speed-chaos)).
If both features are off, note hooks are not installed at all, so performance overhead is zero.

| Key | Default | Description |
| --- | --- | --- |
| `NoteSway` | `0` | Makes notes sway left and right like falling snowflakes |
| `NoteSwayAmplitude` | `20` | Sway amplitude (pixels). Too large a value may clip outside the lane |
| `NoteSwaySpeed` | `0.8` | Sway speed (cycles per second) |
| `NoteSwayDamping` | `1` | Dampens sway smoothly as notes approach the judgment line |
| `NoteSwayDampingTime` | `0.4` | Seconds before reaching the judgment line when damping starts |
| `NoteSpeedChaos` | `0` | **[Challenge]** Gives notes varying fall speeds. Notes overtake each other, making charts much harder to read |
| `NoteSpeedChaosMin` / `Max` | `0.6` / `1.8` | Speed multiplier range (`1` = normal speed) |
| `NoteSpeedChaosPerLane` | `1` | `1` = speed varies per lane (order preserved within each lane). `0` = speed varies per note (total chaos) |

- Negative/out-of-range values or inverted multipliers (`Min` > `Max`, `< 0.05`) are automatically clamped/corrected with a `[Config]` warning.
- Applying `NoteSpeedChaos` to long notes scales only the head position while tail length stays unscaled, so the tail does not accurately depict remaining duration.

## Creating Charts

For BMS authoring rules and lane mapping, see [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md).

## Troubleshooting

`MelonLoader/Latest.log` almost always reveals the cause.

| Log | Meaning |
| --- | --- |
| `[Album] 총 N개 앨범을 찾았습니다.` | How many folders were detected |
| `[Album] <name>: title=... bms=... music=... jacket=...` | Which files were selected inside the folder |
| `[Album] 건너뜀(차트/음원 없음)` | Folder was skipped (neither chart nor audio found) |
| `[TrackSelector.Set] 커스텀 트랙을 주입했습니다! 적용=N/M` | Number of tracks actually inserted into the song list |
| `[BmsInject] 완료: ... notesCreated=N ... elapsed=Nms` | How many notes the chart converted into and time taken (check this first if song loading is slow) |
| `[CustomJacket] Serving custom jacket for ...` | Jacket replaced (logged once per path) |
| `[CustomBgm] Serving cached ...` | Audio replaced (logged once per path) |
| `[Health] 훅 상태 요약` | At-a-glance hook count per feature (`OK`/`Partial`/`Failed`/`Disabled`) |
| `[Health] GameAssembly.dll / global-metadata.dat 이(가) 지난 실행과 다릅니다` | Warning printed when the game updated (against `savecustomkey/.game-fingerprint`) |
| `[Health] Steam BuildID … 가 고정 빌드 … 와 다릅니다` | Steam build differs from the pinned verified build (`21205351`) |
| `[Health] Steam 자동 업데이트가 막혀 있지 않습니다` | `AutoUpdateBehavior` in `appmanifest_3446490.acf` is neither `1` nor read-only — updates could slip in |
| `[Health][CRITICAL] 기록 보호(SaveGuard) …` | Save guard hook failed to attach — custom song results could overwrite Starting Point's official record; do not play custom songs until fixed |
