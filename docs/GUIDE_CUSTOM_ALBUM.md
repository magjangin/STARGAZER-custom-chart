[한국어](GUIDE_CUSTOM_ALBUM.md) · [English](../docs-en/GUIDE_CUSTOM_ALBUM.md) · [日本語](../docs-ja/GUIDE_CUSTOM_ALBUM.md) · [简体中文](../docs-zh-CN/GUIDE_CUSTOM_ALBUM.md)

# 커스텀 곡(앨범) 만들기

게임 폴더의 `hwa` 아래에 폴더를 하나 만들면 그것이 커스텀 곡 하나가 됩니다.
폴더를 여러 개 만들면 곡도 그만큼 목록에 추가됩니다.

```
Sixtar Gate STARGAZER/
├── hwa/
│   ├── どりーむもーど/          <- 곡 1
│   │   ├── hwa2.bms             차트
│   │   ├── music.ogg            음원
│   │   ├── Thumbnail.png        자켓
│   │   ├── info.txt             곡 정보
│   │   ├── normal.wav           BMS 키음(게임에서는 쓰이지 않음)
│   │   ├── hold 시작.wav
│   │   └── hold 끝.wav
│   └── 다른곡/                   <- 곡 2
│       └── ...
└── savecustomkey/
    └── config.txt               모드 설정
```

두 폴더 모두 게임을 처음 실행할 때 자동으로 만들어집니다.

## 폴더 안 파일

파일 이름은 아래 순서로 찾습니다. 앞의 것이 없으면 뒤의 것을 씁니다.

| 역할 | 찾는 순서 |
| --- | --- |
| 차트 | 난이도별 파일(`cosmic.bms`, `stellar.bms`, `void.bms` 또는 `*_cosmic.bms` / `*-cosmic.bms` / `* cosmic.bms` / `*(cosmic).bms` / `*[cosmic].bms` 등) → 없으면 기본 `*.bms` (정렬 기준 첫 번째). `.bme`(7/9키 확장)·`.bml`(롱노트) 확장자도 같은 문법이라 인정하며, 같은 역할에 여러 확장자가 있으면 `.bms` → `.bme` → `.bml` 순으로 고릅니다(난이도 파일은 정확한 이름 `cosmic.*`이 확장자보다 우선). `.pms`(팝픈)는 채널 배치가 달라 쓰지 않습니다 |
| 음원 | `music` / `bgm` / `audio` / `song` / `track` / `음원` / `음악` / `音乐` (`.ogg` `.mp3` `.wav`) → 가장 큰 `*.ogg` → 가장 큰 `*.mp3` (여러 개면 경고) |
| 프리뷰 | `music_preview` / `preview` / `bgm_preview` / `미리듣기` / `프리뷰` / `试听` (`.ogg` `.mp3` `.wav`) → 없으면 음원과 동일 |
| 자켓 | `jacket` / `cover` / `thumbnail` / `illust` / `illustration` (`.png` `.jpg` `.jpeg`), `자켓` / `커버` / `썸네일` / `일러스트` (`.png` `.jpg` `.jpeg`), `封面` / `封套` / `曲绘` / `插图` (`.png` `.jpg` `.jpeg`) → 없으면 폴더 안 첫 번째 이미지(`.png` `.jpg` `.jpeg`, 배경 이미지 `bg.*` 등 제외, 최대 32MB) |
| 정보 | `info.txt` → 첫 번째 `*.txt` (`readme.txt`, `license.txt`, `changelog.txt`, `credits.txt` 제외) |

- **핫리로드**: 게임 실행 중에 `.bms`, 음원, 자켓 파일을 수정하면 파일 수정 시각(`LastWriteTimeUtc`, `.bms`는 파일 크기 포함) 변경을 감지해 다음 로드 시 자동으로 새로 읽습니다(음원·자켓의 존재·수정 시각 확인은 최대 2초 주기로 스로틀 캐시됩니다).

확장자 기준 음원 폴백이 `.ogg`/`.mp3`로만 한정된 이유가 있습니다. 폴더에는 BMS 키음(`*.wav`)이 함께 들어있는데,
임의의 `.wav`를 곡 음원으로 잘못 집으면 짧은 키음이 재생되기 때문입니다. 곡 음원을 `.wav`로 넣을 때는 반드시 `music.wav`처럼 지정된 이름을 쓰거나, 가급적 `.ogg`/`.mp3`로 넣으세요. 키음을 `.ogg`로 넣는 BMS 패키지도 많아서, 이름 후보가 없을 때는 이름순 첫 파일이 아니라 **가장 큰** `.ogg`(없으면 `.mp3`)를 곡 음원으로 고릅니다.

**음원 코덱 주의 (v1.2.32~):** 게임(Unity)은 **Ogg Vorbis·MP3·WAV·AIFF**만 재생합니다. 유튜브 추출기 등이 만든 `.ogg`는 Vorbis가 아니라 **Opus**인 경우가 많고, FLAC도 재생되지 않습니다. 모드가 파일 머리를 읽어 Opus/FLAC이면 디코딩을 시도하지 않고 `[CustomBgm] 재생할 수 없는 음원 형식입니다` 오류와 변환 명령을 남깁니다(이때는 공식 Starting Point 음원이 대신 나옵니다). v1.2.38부터는 게임 시작 시 앨범을 읽을 때도 `[Album]` 경고로 미리 알려 줍니다. `ffmpeg -i 원본 -c:a libvorbis -q:a 6 music.ogg`처럼 Vorbis로 다시 인코딩하세요. 확장자와 내용이 다른 파일(`.ogg`라고 이름 붙인 MP3 등)은 경고 후 실제 형식으로 읽습니다. 확장자만 `.mp3`/`.ogg`로 바꾼 **AAC/M4A**(유튜브 추출 `.m4a` 등)는 Unity 재생이 보장되지 않아, 막지는 않고 확장자대로 시도하면서 `[Album]`·`[CustomBgm]` 경고로 "소리가 안 나면 Vorbis/MP3로 변환"을 안내합니다(풀코스 3회차~). 예전에는 AAC ADTS 프레임을 MP3로 오인했습니다.

차트나 음원 중 하나도 없는 폴더는 곡으로 인정하지 않고 건너뜁니다(로그에 이유가 남습니다).

둘 중 하나만 있어도 곡으로는 인정되지만, **없는 쪽은 복제 원본인 Starting Point의 것이 그대로 쓰입니다.**

| 없는 파일 | 결과 |
| --- | --- |
| `*.bms` (`.bme`/`.bml` 포함) | Starting Point 원본 차트로 플레이 |
| `음원 파일` | Starting Point 원본 음원·프리뷰 재생 |
| 자켓 이미지 | Starting Point 원본 자켓 표시 |

## info.txt

```
곡 제목 : どりーむもーど
아티스트 : 화영왕
난이도 : cosmic, stellar, void
cosmic = 8
stellar = 8
void = 8
```

- 구분자는 `:` 와 `=`(전각 `：` / `＝` 포함) 모두 됩니다. UTF-8(BOM 유무 무관), UTF-16, UTF-32, 한국어(CP949), 일본어(Shift-JIS), 중국어(GB18030/GBK) 인코딩을 자동으로 인식합니다.
- `곡 제목`은 `제목`, `title`, `name`, `曲名`, `歌曲名称`, `歌名`, `标题`, `曲目`로도 씁니다.
- `아티스트`는 `artist`, `composer`, `작곡`, `艺术家`, `作曲`, `曲师`, `曲目作者`, `作者`로도 씁니다.
- 난이도 키는 `cosmic`(`코스믹`/`宇宙`/`星空`), `stellar`(`스텔라`/`恒星`/`恆星`), `void`(`보이드`/`虚空`/`虛空`)를 모두 인식합니다.
- 제목이 없으면 **BMS 파일 헤더의 `#TITLE`**, 그것도 없으면 **폴더 이름**이 곡 이름으로 표시됩니다.
- 아티스트가 없으면 **BMS 헤더의 `#ARTIST`**, 그것도 없으면 기본값(`화영왕`)이 표시됩니다. 제목과 아티스트는 각각 따로 폴백하므로, `info.txt`에 제목만 적어도 아티스트는 BMS에서 가져옵니다. (`info.txt`가 없어도 BMS만으로 곡이 제대로 표시됩니다. `#SUBTITLE` 등은 쓰지 않습니다.)
- 텍스트 파일(`info.txt`, `config.txt`, `.bms`)은 **16MB**까지만 읽습니다. 상한을 넘으면 읽지 않고 `[Album]` 경고가 남습니다(폴더에 엉뚱한 대용량 파일이 섞여도 시작이 느려지지 않도록 한 안전장치입니다).
- `난이도 :` 줄은 사람이 읽기 위한 것이고, 실제로 반영되는 건 `cosmic` / `stellar` / `void` 각 줄입니다.

난이도 숫자는 **화면 표시만** 바뀝니다. 게임 내부 데이터는 건드리지 않는데,
그렇게 하면 곡 진입 후 로딩이 멈추기 때문입니다(자세한 내용은
[REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#난이도-표시)).

## savecustomkey/config.txt

키 이름을 잘못 쓰면(예: `AllPerfet`) 그 줄은 무시되고, `MelonLoader/Latest.log`에 `[Config] 알 수 없는 설정 … 의 오타인지 확인하세요` 경고가 남습니다(v1.2.1). 값을 못 읽을 때도 `[Config]` 경고가 남습니다.

- 파일이 없으면 기본값으로 새로 만들어 줍니다.
- 모드가 업데이트되어 설정이 늘어나면, **빠진 항목만 파일 끝에 자동으로 덧붙습니다.** 이미 바꿔 둔 값은 그대로 남습니다.
- `#`으로 시작하는 줄과 인라인 `#` 뒤는 주석입니다. 구분자는 `=` 와 `:`(전각 `＝` / `：` 포함) 모두 됩니다.
- 값을 따옴표로 감싸도(`"true"`, `'1.5'`, `“on”`) 그대로 읽습니다. 같은 키를 여러 번 적으면 **마지막 값**이 쓰이고 로그에 `[Config] … 여러 번 적혀 있습니다` 경고가 남으며, 값이 빈 줄(`autoplay =`)은 기본값을 쓰고 경고를 남깁니다.
- 숫자 값은 전각 입력(`０．６`, `３２`)도 읽습니다. 소수점 대신 쉼표를 쓴 값(`0,6`)은 0.6으로 읽되 `[Config] … 쉼표(,)를 소수점으로 읽었습니다` 경고를 남깁니다 — `1,000`처럼 천 단위로 쓴 값도 1.0이 되니 숫자에는 쉼표를 넣지 마세요(v1.2.37~).
- 참/거짓 값은 `true/false`, `on/off`, `yes/no`, `1/0`, `켜기/끄기`, `켜짐/꺼짐`, `사용/사용안함`, `예/아니오`, `是/否`, `开/关`, `开启/关闭`, `启用/禁用`, `对/错`을 모두 받습니다.
- 소수점은 항상 `.`입니다(`0.8`). 지역 설정과 무관합니다.
- **설정은 게임 시작 시 한 번만 읽습니다.** 바꾼 뒤에는 게임을 다시 켜야 합니다.
- 아래 표에 없는 키는 무시되며, 오타로 의심되면 `MelonLoader/Latest.log`에 가까운 키 제안 경고가 남습니다.
- 파일을 읽지 못하거나 값을 해석하지 못하면 그 항목은 아래 기본값으로 동작합니다(로그에 경고가 남습니다).

### 플레이 및 해금

| 키 | 기본값 | 설명 |
| --- | --- | --- |
| `autoplay` | `false` | 오토플레이 강제 사용 여부 (`true` = 자동 연주, 이때 공식 곡 기록은 저장하지 않음) |
| `AllPerfect` | `false` | 올 퍼펙트 판정 모드 (`true` = 키 입력 시 타이밍 오차 없이 무조건 BLUE 최고 판정 및 결과 100% 반영, `false` = 기본 판정 및 판정 훅 미적용) |
| `AllPerfectCustomOnly` | `true` | `AllPerfect=true`일 때 커스텀 곡에서만 적용할지 여부 (`true` = 커스텀 곡 전용, `false` = 공식 곡에도 적용 및 공식 기록 저장 차단) |
| `UnlockAll` | `true` | 전곡 해금 및 볼트 제한 해제 (`true` = 볼트/DLC/어드벤처 잠금 없이 모든 공식 수록곡 즉시 플레이 가능 및 999,999 볼트 표시, `false` = 기본 잠금 유지) |
| `BgmCacheMaxEntries` | `24` | 메모리에 유지할 커스텀 BGM `AudioClip` 최대 개수 (`0` = 무제한, 초과 시 가장 오래 안 쓴 클립부터 LRU 해제) |
| `JacketCacheMaxEntries` | `32` | 메모리에 유지할 커스텀 자켓 `Sprite`/`Texture2D` 최대 개수 (`0` = 무제한, 초과 시 가장 오래 안 쓴 자켓부터 LRU 해제) |

### 디버그 로그

| 키 | 기본값 | 설명 |
| --- | --- | --- |
| `VerboseInvocationLogging` | `false` | Harmony 훅 호출 로그 출력 여부 |
| `FocusedHarmonyInvocationLogging` | `true` | `VerboseInvocationLogging` 활성 시 주요 훅만 출력 |
| `RuntimeProbeLogging` | `false` | 런타임 프로브 상세 로그 출력 여부 |
| `TrackSelectorVerboseLogging` | `false` | `TrackSelector.Set` 주입 상세 로그 출력 여부 |
| `SmokeTest` | `false` | 무인 점검 (`true` = 게임을 켜면 소리 없이 커스텀 곡 하나를 자동 연주하고 로그에 `[SmokeTest] PASS`/`FAIL`을 남김. 기록은 저장되지 않으며, 끝날 때까지 게임 창을 앞에 두어야 함) |

### 노트 연출

판정에는 **전혀 영향이 없습니다.** 그려지는 위치만 바꾸며, 판정·점수·기록은 그대로입니다
(이유는 [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#노트-연출-흔들림--속도-카오스) 참고).
두 항목이 모두 꺼져 있으면 노트 훅 자체를 걸지 않으므로 성능 부담도 0입니다.

| 키 | 기본값 | 설명 |
| --- | --- | --- |
| `NoteSway` | `0` | 노트가 눈송이처럼 좌우로 흔들리며 내려오는 연출 |
| `NoteSwayAmplitude` | `20` | 흔들림 폭(픽셀). 너무 크면 레인 밖으로 나가 잘릴 수 있습니다 |
| `NoteSwaySpeed` | `0.8` | 흔들림 속도(초당 왕복 횟수) |
| `NoteSwayDamping` | `1` | 판정선에 가까워지면 흔들림을 잦아들게 함 |
| `NoteSwayDampingTime` | `0.4` | 판정선 도달 몇 초 전부터 잦아들지 |
| `NoteSpeedChaos` | `0` | **[챌린지]** 노트마다 낙하 속도를 제각각으로. 노트끼리 서로 추월하므로 읽기가 매우 어려워집니다 |
| `NoteSpeedChaosMin` / `Max` | `0.6` / `1.8` | 속도 배율 범위(`1` = 원래 속도) |
| `NoteSpeedChaosPerLane` | `1` | `1` = 레인마다 속도가 다름(레인 안에서는 순서 유지). `0` = 노트마다 다름(완전 카오스) |

- 음수·비정상 범위 값이나 뒤집힌 배율(`Min` > `Max`, `0.05` 미만)은 자동으로 보정/클램프하고 `[Config]` 경고를 남깁니다.
- 롱노트에 `NoteSpeedChaos`를 걸면 머리 위치만 배율을 타고 꼬리 길이는 원래대로라, 꼬리가 실제 길이를 정확히 나타내지 않습니다.

## 차트 만들기

BMS 파일 작성 규칙과 레인 매핑은 [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md)를 보세요.

## 잘 안 될 때

`MelonLoader/Latest.log`를 보면 대부분 원인이 나옵니다.

| 로그 | 의미 |
| --- | --- |
| `[Album] 총 N개 앨범을 찾았습니다.` | 폴더를 몇 개 인식했는지 |
| `[Album] <이름>: title=... bms=... music=... jacket=...` | 폴더 안에서 어떤 파일을 골랐는지 |
| `[Album] 건너뜀(차트/음원 없음)` | 그 폴더는 곡으로 인정되지 않음 |
| `[TrackSelector.Set] 커스텀 트랙을 주입했습니다! 적용=N/M` | 목록에 실제로 들어간 개수 |
| `[BmsInject] 완료: ... notesCreated=N ... elapsed=Nms` | 차트가 몇 노트로 변환됐는지, 변환에 걸린 시간(곡 로딩이 느리면 이 값부터 확인) |
| `[CustomJacket] Serving custom jacket for ...` | 자켓이 교체됨 (경로별 처음 1회만 기록) |
| `[CustomBgm] Serving cached ...` | 음원이 교체됨 (경로별 처음 1회만 기록) |
| `[Health] 훅 상태 요약` | 각 기능의 훅이 몇 개 걸렸는지(`정상`/`일부`/`실패`/`꺼짐`) 한눈에 표시 |
| `[Health] GameAssembly.dll / global-metadata.dat 이(가) 지난 실행과 다릅니다` | 게임이 업데이트되었을 때 뜨는 경고 (`savecustomkey/.game-fingerprint` 기준) |
| `[Health] Steam BuildID … 가 고정 빌드 … 와 다릅니다` | Steam 빌드가 모드가 검증된 빌드(`21205351`)와 다름 |
| `[Health] Steam 자동 업데이트가 막혀 있지 않습니다` | `appmanifest_3446490.acf`의 `AutoUpdateBehavior`가 `1`이 아니고 읽기 전용도 아님 — 업데이트가 몰래 들어올 수 있음 |
| `[Health][CRITICAL] 기록 보호(SaveGuard) …` | 저장 차단 훅이 안 걸림 — 커스텀 곡 결과가 공식 Starting Point 기록을 덮어쓸 수 있으니 고치기 전까지 커스텀 곡 플레이 금지 |
