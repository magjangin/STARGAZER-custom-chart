[한국어](../docs/GUIDE_CUSTOM_ALBUM.md) · [English](../docs-en/GUIDE_CUSTOM_ALBUM.md) · [日本語](../docs-ja/GUIDE_CUSTOM_ALBUM.md) · [简体中文](GUIDE_CUSTOM_ALBUM.md)

> 本文档为韩语原版的翻译。

# 制作自制曲目（专辑）

在游戏文件夹下的 `hwa` 目录中新建一个文件夹，就会成为一首自制曲目。
新建多个文件夹，列表中就会相应增加多首曲目。

```
Sixtar Gate STARGAZER/
├── hwa/
│   ├── どりーむもーど/          <- 曲目 1
│   │   ├── hwa2.bms             谱面
│   │   ├── music.ogg            音频
│   │   ├── Thumbnail.png        封面
│   │   ├── info.txt             曲目信息
│   │   ├── normal.wav           BMS 键音（游戏内不使用）
│   │   ├── hold 시작.wav
│   │   └── hold 끝.wav
│   └── 其他曲目/                <- 曲目 2
│       └── ...
└── savecustomkey/
    └── config.txt               模组设置
```

两个文件夹都会在首次启动游戏时自动创建。

## 文件夹中的文件

文件名按以下顺序查找。找不到前面的就使用后面的。

| 作用 | 查找顺序 |
| --- | --- |
| 谱面 | 分难度文件（`cosmic.bms`、`stellar.bms`、`void.bms` 或 `*_cosmic.bms` / `*-cosmic.bms` / `* cosmic.bms` / `*(cosmic).bms` / `*[cosmic].bms` 等）→ 若无则使用默认 `*.bms`（按排序第一个）。`.bme`（7/9 键扩展）与 `.bml`（长条）扩展名语法相同同样支持；同一作用存在多种扩展名时按 `.bms` → `.bme` → `.bml` 顺序选择（分难度文件以精确名称 `cosmic.*` 优先于扩展名）。`.pms`（Pop'n）因通道布局不同而不使用 |
| 音频 | `music` / `bgm` / `audio` / `song` / `track` / `음원` / `음악` / `音乐`（`.ogg` `.mp3` `.wav`）→ 最大的 `*.ogg` → 最大的 `*.mp3`（多个时发出警告） |
| 试听 | `music_preview` / `preview` / `bgm_preview` / `미리듣기` / `프리뷰` / `试听`（`.ogg` `.mp3` `.wav`）→ 若无则与主音频相同 |
| 封面 | `jacket` / `cover` / `thumbnail` / `illust` / `illustration`（`.png` `.jpg` `.jpeg`）、`자켓` / `커버` / `썸네일` / `일러스트`（`.png` `.jpg` `.jpeg`）、`封面` / `封套` / `曲绘` / `插图`（`.png` `.jpg` `.jpeg`）→ 若无则取文件夹内第一张图片（`.png` `.jpg` `.jpeg`，排除 `bg.*` 等背景图，最大 32MB） |
| 信息 | `info.txt` → 第一个 `*.txt`（排除 `readme.txt`、`license.txt`、`changelog.txt`、`credits.txt`） |

- **热重载**：游戏运行中修改 `.bms`、音频或封面文件时，会检测文件修改时间（`LastWriteTimeUtc`，`.bms` 还包含文件大小）的变化并在下次加载时自动重读（音频与封面的存在/修改时间检查以最多 2 秒为周期进行限流缓存）。

仅按扩展名兜底音频时之所以限定为 `.ogg`/`.mp3`，是因为文件夹里通常混有 BMS 键音（`*.wav`），一旦误把任意 `.wav` 当作曲目音频，游戏里就会播放很短的键音。若要用 `.wav` 作为曲目音频，请务必使用 `music.wav` 等指定名称，或尽量使用 `.ogg`/`.mp3`。也有不少 BMS 包将键音存成 `.ogg`，因此在没有命中候选文件名时，不会按名称排序取第一个，而是选择**体积最大**的 `.ogg`（没有则选 `.mp3`）。

**音频编码注意 (v1.2.32+)：** 游戏 (Unity) 仅支持播放 **Ogg Vorbis、MP3、WAV、AIFF**。由油管下载器等工具生成的 `.ogg` 往往是 **Opus** 而非 Vorbis，FLAC 也无法播放。模组读取文件头若发现为 Opus/FLAC，将不尝试解码，而是记录 `[CustomBgm] 재생할 수 없는 음원 형식입니다`（无法播放的音频格式）错误及转换命令（此时会改为播放官方 Starting Point 音频）。从 v1.2.38 起，在游戏启动扫描专辑时也会提前用 `[Album]` 警告提示。请使用如 `ffmpeg -i 源文件 -c:a libvorbis -q:a 6 music.ogg` 重新编码为 Vorbis。扩展名与实际内容不符的文件（如改名为 `.ogg` 的 MP3）会在警告后按真实格式读取。对于只把扩展名改成 `.mp3`/`.ogg` 的 **AAC/M4A**（油管提取的 `.m4a` 等），Unity 无法保证正常播放，模组不会拦截而按扩展名尝试加载，同时输出 `[Album]`·`[CustomBgm]` 警告提示“若无声音请转换为 Vorbis/MP3”（全套审计第 3 轮起）。过去曾会把 AAC ADTS 帧误判为 MP3。

既没有谱面也没有音频的文件夹不会被认定为曲目而跳过（日志会记录原因）。

只要有其中之一就会认定为曲目，**但缺失的那一侧会沿用复制源 Starting Point 的原版资源。**

| 缺失的文件 | 结果 |
| --- | --- |
| `*.bms`（含 `.bme`/`.bml`） | 使用 Starting Point 原版谱面游玩 |
| `音频文件` | 播放 Starting Point 原版音频及试听 |
| 封面图片 | 显示 Starting Point 原版封面 |

## info.txt

```
곡 제목 : どりーむもーど
아티스트 : 화영왕
난이도 : cosmic, stellar, void
cosmic = 8
stellar = 8
void = 8
```

- 分隔符同时支持 `:` 与 `=`（含全角 `：` / `＝`）。自动识别 UTF-8（不论是否带 BOM）、UTF-16、UTF-32、韩文 (CP949)、日文 (Shift-JIS)、中文 (GB18030/GBK) 编码。
- 曲目标题键也可写作 `제목`、`title`、`name`、`曲名`、`歌曲名称`、`歌名`、`标题`、`曲目`。
- 艺术家键也可写作 `artist`、`composer`、`작곡`、`艺术家`、`作曲`、`曲师`、`曲目作者`、`作者`。
- 难度键同时识别 `cosmic`（`코스믹`/`宇宙`/`星空`）、`stellar`（`스텔라`/`恒星`/`恆星`）、`void`（`보이드`/`虚空`/`虛空`）。
- 若未填写标题，则使用 **BMS 文件头部的 `#TITLE`**；若仍无，则显示**文件夹名称**。
- 若未填写艺术家，则使用 **BMS 头部的 `#ARTIST`**；若仍无，则显示默认值（`화영왕`）。标题与艺术家各自独立回退，因此在 `info.txt` 中只写标题时，艺术家仍会从 BMS 获取。（即便没有 `info.txt`，仅靠 BMS 也能正常显示曲目信息。不使用 `#SUBTITLE` 等。）
- 文本文件（`info.txt`、`config.txt`、`.bms`）最多读取 **16MB**。超过上限将不读取并留下 `[Album]` 警告（这是防止文件夹中混入大文件拖慢启动的安全机制）。
- `난이도 :` 这一行仅供人阅读，实际生效的是 `cosmic` / `stellar` / `void` 各自那一行。

难度数字**只会改变画面显示**。不会改动游戏内部数据，因为改了会导致进入曲目后卡在加载界面（详情参阅 [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#难度显示)）。

## savecustomkey/config.txt

如果键名写错（例如 `AllPerfet`），该行会被忽略，并在 `MelonLoader/Latest.log` 中记录 `[Config] 알 수 없는 설정 … 의 오타인지 확인하세요` 警告 (v1.2.1)。无法解析值时同样会留下 `[Config]` 警告。

- 若文件不存在，会按默认值新建文件。
- 模组更新新增设置项时，**只会把缺失项自动追加到文件末尾**，用户已修改的值保持不变。
- 以 `#` 开头的行以及行内 `#` 之后的部分为注释。分隔符同时支持 `=` 和 `:`（含全角 `＝` / `：`）。
- 用引号包裹的值（`"true"`、`'1.5'`、`“on”`）也能照常读取。同一键写多次时以**最后一个值**为准，并在日志输出 `[Config] … 여러 번 적혀 있습니다` 警告；值为空的整行（`autoplay =`）使用默认值并输出警告。
- 数值也支持全角输入（`０．６`、`３２`）。用逗号代替小数点的值（`0,6`）会读作 `0.6` 并记录 `[Config] … 쉼표(,)를 소수점으로 읽었습니다` 警告 — 像 `1,000` 这种千位分隔写法也会变成 `1.0`，因此请勿在数字里放逗号 (v1.2.37+)。
- 布尔值支持 `true/false`、`on/off`、`yes/no`、`1/0`、`켜기/끄기`、`켜짐/꺼짐`、`사용/사용안함`、`예/아니오`、`是/否`、`开/关`、`开启/关闭`、`启用/禁用`、`对/错`。
- 小数点始终为 `.`（`0.8`），与系统区域设置无关。
- **配置仅在游戏启动时读取一次。** 修改后需重启游戏才能生效。
- 不在下表中的键会被忽略，若疑似拼写错误，会在 `MelonLoader/Latest.log` 中输出相近键名建议警告。
- 若无法读取文件或无法解析值，该项将按下方默认值运行（并在日志中记录警告）。

### 游玩与解锁

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `autoplay` | `false` | 是否强制启用自动演奏（`true` = 自动演奏，启用时不会保存官方曲目成绩） |
| `AllPerfect` | `false` | 全 Perfect 判定模式（`true` = 按键时无视时间误差一律给出 BLUE 最高判定且 100% 计入结算，`false` = 默认判定且不挂判定 Hook） |
| `AllPerfectCustomOnly` | `true` | 当 `AllPerfect=true` 时是否仅对自制曲生效（`true` = 仅自制曲专用，`false` = 对官方曲也生效并拦截官方成绩保存） |
| `UnlockAll` | `true` | 全曲解锁并解除 VOLT 限制（`true` = 无需 VOLT/DLC/冒险解锁即可立即游玩全部官方曲目并显示 999,999 VOLT，`false` = 保留默认锁定） |
| `BgmCacheMaxEntries` | `24` | 内存中保留的自制 BGM `AudioClip` 最大数量（`0` = 无限制，超出时按 LRU 从最久未用的剪辑开始释放） |
| `JacketCacheMaxEntries` | `32` | 内存中保留的自制封面 `Sprite`/`Texture2D` 最大数量（`0` = 无限制，超出时按 LRU 从最久未用的封面开始释放） |

### 调试日志

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `VerboseInvocationLogging` | `false` | 是否输出 Harmony Hook 调用日志 |
| `FocusedHarmonyInvocationLogging` | `true` | 开启 `VerboseInvocationLogging` 时仅输出主要 Hook |
| `RuntimeProbeLogging` | `false` | 是否输出运行时探针详细日志 |
| `TrackSelectorVerboseLogging` | `false` | 是否输出 `TrackSelector.Set` 注入详细日志 |
| `SmokeTest` | `false` | 无人检查（`true` = 启动后静音自动演奏一首自定义曲，并在日志中写入 `[SmokeTest] PASS`/`FAIL`。不保存记录，结束前请让游戏窗口保持在最前） |

### 音符演出

对判定**没有任何影响**。只改变绘制位置，判定、分数与记录均保持原样（原因参见 [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#音符演出摇摆--速度混乱)）。
如果两项都关闭，则根本不会挂上音符 Hook，性能开销为 0。

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `NoteSway` | `0` | 让音符像雪花一样左右摇摆下落的演出 |
| `NoteSwayAmplitude` | `20` | 摇摆幅度（像素）。过大可能会超出轨道被裁剪 |
| `NoteSwaySpeed` | `0.8` | 摇摆速度（每秒往返次数） |
| `NoteSwayDamping` | `1` | 靠近判定线时使摇摆逐渐减弱 |
| `NoteSwayDampingTime` | `0.4` | 距离判定线多少秒前开始衰减 |
| `NoteSpeedChaos` | `0` | **[挑战]** 让每个音符下落速度各不相同。音符会互相超越，识谱难度大幅提升 |
| `NoteSpeedChaosMin` / `Max` | `0.6` / `1.8` | 速度倍率范围（`1` = 原速） |
| `NoteSpeedChaosPerLane` | `1` | `1` = 按轨道区分速度（同一轨道内保持前后顺序）。`0` = 每个音符都不同（完全混乱） |

- 负数、异常范围或反转倍率（`Min` > `Max`、小于 `0.05`）会自动修正/限幅，并留下 `[Config]` 警告。
- 对长条开启 `NoteSpeedChaos` 时只有头部位置受倍率影响而尾部长度仍为原样，因此尾部无法准确反映实际长度。

## 制作谱面

BMS 文件编写规则与轨道映射请参见 [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md)。

## 遇到问题时

查看 `MelonLoader/Latest.log` 大多数情况下就能定位原因。

| 日志 | 含义 |
| --- | --- |
| `[Album] 총 N개 앨범을 찾았습니다.` | 共识别了多少个文件夹 |
| `[Album] <名称>: title=... bms=... music=... jacket=...` | 文件夹中选用了哪些文件 |
| `[Album] 건너뜀(차트/음원 없음)` | 该文件夹未被认定为曲目而跳过 |
| `[TrackSelector.Set] 커스텀 트랙을 주입했습니다! 적용=N/M` | 实际插入列表的数量 |
| `[BmsInject] 완료: ... notesCreated=N ... elapsed=Nms` | 谱面转换了多少音符及耗时（加载曲目慢时先看这个值） |
| `[CustomJacket] Serving custom jacket for ...` | 封面已替换（每个路径仅首次记录 1 次） |
| `[CustomBgm] Serving cached ...` | 音频已替换（每个路径仅首次记录 1 次） |
| `[Health] 훅 상태 요약` | 一目了然展示各功能挂上了多少 Hook（`正常`/`部分`/`失败`/`关闭`） |
| `[Health] GameAssembly.dll / global-metadata.dat 이(가) 지난 실행과 다릅니다` | 游戏更新时出现的警告（以 `savecustomkey/.game-fingerprint` 为准） |
| `[Health] Steam BuildID … 가 고정 빌드 … 와 다릅니다` | Steam 构建与模组验证构建 (`21205351`) 不一致 |
| `[Health] Steam 자동 업데이트가 막혀 있지 않습니다` | `appmanifest_3446490.acf` 的 `AutoUpdateBehavior` 不是 `1` 且非只读 — 更新可能悄悄下载 |
| `[Health][CRITICAL] 기록 보호(SaveGuard) …` | 保存拦截 Hook 未生效 — 自制曲成绩可能覆盖官方 Starting Point 记录，修复前请勿游玩自制曲 |
