[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# 🌟 STARGAZER Custom Chart（Sixtar Gate: STARGAZER 自制谱面模组）

> 这是一个面向 **Sixtar Gate: STARGAZER** 的、基于 MelonLoader 的运行时 Hook 及自制谱面支持模组。
>
> 这款游戏**官方不支持**自制谱面。既没有编辑器，也没有 Steam 创意工坊。
> 因此，本模组的工作方式是复制官方曲目，并在运行时替换谱面。

⚠️ **重要提示**：本项目目前处于**积极开发和实验阶段（Work In Progress）**。逻辑可能会根据实际实现状态或游戏补丁持续更新和变更。

本项目是一套模组解决方案，用于精细分析游戏玩法引擎的行为、覆盖自制曲目的元数据和 UI 元素，并提供稳定的自动演奏及判定分析工具。

---

## ✨ 主要功能（Key Features）

### 🎵 添加自制曲目（Custom Albums）
* 游戏文件夹中 `hwa/` 下的每个文件夹对应一首曲目。官方曲目 “Starting Point” 会按文件夹数量被复制，并插入到曲目列表的最前面。
* 标题和艺术家（`info.txt`，没有时使用 BMS 头部的 `#TITLE`/`#ARTIST`）、封面（`.png`/`.jpg`/`.jpeg`）、音频和试听（`.ogg`/`.mp3`/`.wav`）会替换为文件夹中的内容。难度数字只改变画面上的显示。
* 音频格式根据文件内容而不是扩展名来识别。对于游戏无法播放的 **Ogg Opus 和 FLAC**，启动时会在日志中留下 `[Album]` 警告和转换方法（`ffmpeg … -c:a libvorbis`），并改为播放官方音频。对于只把扩展名改成 `.mp3`/`.ogg` 的 **AAC/M4A**，会尝试播放，但会同时留下可能没有声音的警告和转换方法。

### 🎼 BMS 谱面注入（BMS Chart Injection）
* 游玩自制曲目时，会在谱面模式（pattern）加载后立即将整个谱面替换为文件夹中 `.bms` 的内容。
* 放入 `cosmic.bms`、`stellar.bms`、`void.bms`（或 `*_cosmic.bms` 等）即可为每个难度使用不同的谱面，没有时回退到默认的 `.bms`。`.bme`/`.bml` 扩展名的谱面也按相同规则识别（作用相同时优先使用 `.bms`）。
* BMS 的每个小节原样对应游戏中的一个 `Area`，小节内的位置对应 `BeatInfo` 分数。（支持按小节的变速（通道 03/08）、小节长度变化（通道 02）、标准长条（`#LNOBJ`/通道 51~59·61~69）以及 7K/2P 轨道映射）
* 对于含有 `#RANDOM`/`#IF`、`#SWITCH` 分支的 BMS，只读取第 1 个分支（`#SETRANDOM n`、`#SETSWITCH n` 时为第 n 个），因此每次都是同一份谱面。

### 🎯 全 Perfect 判定模式（All-Perfect Mode）
* 按键时无论时间误差如何，一律引导为最高判定 BLUE（BLUESTAR），并 100% 反映到结果/分数/连击中，同时固定演出效果。
* 应用 `JudgementExtension.FromTimeDiffernce`、`JudgementExtension.TryJudgeHead`、`TravelPlayer.INNER_Result.BufferProcess`、`JudgementWidget.Watch` 四重运行时补丁。
* 可通过 `savecustomkey/config.txt` 中的 `AllPerfect` 选项（默认值 `false`）开关，并用 `AllPerfectCustomOnly`（默认值 `true`）限制为仅在自制曲目中生效。（如果设为 `AllPerfectCustomOnly=false` 并对官方曲目开启，为防止污染官方记录，会阻止保存。）

### 🔓 全曲解锁及解除 VOLT 限制（Unlock All）
* 即使在离线永久保存的环境中，也可以不受 VOLT/DLC/冒险模式锁定的限制，立即游玩所有官方收录曲目。
* 通过 `savecustomkey/config.txt` 中的 `UnlockAll` 选项（`true`/`false`，默认值 `true`）控制，关闭时完全不应用该补丁。

### 💾 记录保护（Save Guard）
* 自制曲目是 Starting Point 的副本，因此 TrackID 相同。如果直接保存，会覆盖官方 Starting Point 的记录，所以会阻止保存自制曲目的记录。
* 即使因游戏更新等原因无法从结果参数中提取曲目，或者提取出的曲目未被识别为自制曲目，只要正在游玩自制曲目，也会防御性地阻止保存。
* 即使保存模块的类名发生变化，只要整个游戏中具有相同签名的保存方法只有一个，就会自动找到并挂上 Hook（类型改名回退）。
* 不会阻止结果画面上的 VOLT 奖励、统计和成就的计算（全曲解锁时 VOLT 固定为 999,999，成就为离线状态）。

### ⚙️ 设置（`savecustomkey/config.txt`）
* 可以开关自动演奏（`autoplay`）、全 Perfect 模式（`AllPerfect`）、全曲解锁（`UnlockAll`）以及音符效果（摇摆、下落速度混乱）。
* 音符效果只改变绘制位置，不影响判定和分数。设置中关闭的功能（`AllPerfect`、`UnlockAll`、`NoteMotion`）完全不会挂上运行时 Hook，因此开销为 0。

### 🛡️ 应对更新及 Hook 状态摘要（`[Health]`）
* **双路径谱面注入**：即使第一路通过编译器生成的 lambda（`_Load_b__5_0`）签名查找失败，第二路 `INNER_PatternLoader.onCompleted` 双重包装器（Dual-Wrapper）也会截获谱面模式，并通过基于原生指针的重复防护避免注入两次。
* **类型/名称回退解析**：具备方法替代名称（`WithAlternates`）、短类型名回退（`ResolveGameType`）、基于成员类型的唯一候选回退（`TryGetMemberByType`，包括应对集合容器的变化）以及 UI setter 替代名称查找。
* **Hook 状态摘要与二进制指纹检测**：启动时通过 `[Health]` 块一目了然地汇总所有功能的 `（已应用数 / 预期数）`，当 `GameAssembly.dll` + `global-metadata.dat` 的指纹（`savecustomkey/.game-fingerprint`）发生变化时输出游戏更新警告。Steam ACF 中的 `buildid` 与固定构建（`21205351`）不同，或未阻止自动更新时也会一并警告；如果记录保护（SaveGuard）未挂上，则以 `[Health][CRITICAL]` 错误单独提示。实际加入曲目列表的自制曲目数量也会以 `커스텀 곡 주입 (n/전체)`（自制曲目注入 (n/总数)）的形式一并显示。

### ⏱️ 日志限流（Log Throttling）
* 为避免频繁调用的 Hook 点日志堆积，同一方法的调用日志每秒最多只保留 3 行（`InvocationLogMaxPerWindow`），音频/封面提供以及替代解析的警告每个键只记录 1 次（`LogOnce`）。在每次移动选曲光标时都会调用的 Hook 中，如果同一异常反复出现，只保留第 1、10、100…次。

---

## 📂 项目结构（Directory Structure）

```text
STARGAZER custom chart/
├── STARGAZER custom chart.slnx          # Visual Studio 解决方案文件
├── .gitignore                           # 排除构建产物、VS 设置、decompiled/·il2cpp_dump/·slices/
├── AGENTS.md / CLAUDE.md                # 代理交接以及架构·Dead Ends 指南
├── README.md                            # 本文档
├── build.bat                            # 构建模组并部署到 Mods 文件夹的脚本
├── tools/
│   ├── bodycheck/                       # 无需游戏 DLL 的模组本体 net6 编译检查（CI，独立项目）
│   └── release.ps1                      # 发布：版本确认·构建·测试·DLL 打包·标签·GitHub 发布
├── scripts/
│   ├── dump_il2cpp.ps1                  # 自动运行 Il2CppDumper
│   ├── decompile.ps1                    # 将游戏程序集反编译到 decompiled/
│   ├── strip_bodies.py                  # 从反编译结果中只提取签名（由 decompile.ps1 调用）
│   ├── check_text_hygiene.py            # 检查源码·文档的 UTF-8/控制字符（CI·release.ps1）
│   ├── disasm.ps1                       # 带符号注释的特定类/方法汇编转储
│   └── slice.ps1                        # 提取 PE 片段（用于静态分析）
├── docs/                                # 文档（列表和分类见 docs/README.md）
├── STARGAZER custom chart.Tests/        # 无需游戏 DLL 的 xUnit 单元测试（net8.0）
└── STARGAZER custom chart/
    ├── STARGAZER custom chart.csproj    # C# 项目文件（构建后自动复制到游戏的 Mods 文件夹）
    ├── Properties/                      # 程序集信息
    └── src/                             # 源代码
        ├── Core/                        # 模组入口（ModEntry.cs）、Hook 状态摘要·更新检测（HookHealth.cs）、版本判断纯逻辑（GameVersionLogic.cs）
        ├── Custom/                      # hwa 专辑扫描、info.txt / config.txt 多语言解析器
        ├── Bms/                         # BMS 解析器（含文件时间戳缓存）
        ├── Hooks/
        │   ├── Patches/                 # Harmony 补丁类（按 Prefix/Postfix 阶段拆分的公用 Hook、判定、音符效果、解锁、记录保护）
        │   └── Support/                 # 补丁调用的处理逻辑（曲目注入·复制、封面·音频、难度显示、音符效果、反射/目标解析）
        └── Probes/                      # FocusedTrackViewer 白名单 Hook 及 BMS 谱面注入（Probes/Notes）
```

---

## 🛠️ 开发及构建环境（Development Environment）

* **语言及框架**：C# / .NET 6.0（模组本体）· .NET 8.0（单元测试·`bodycheck`）
* **模组工具**：MelonLoader、HarmonyLib
* **目标平台**：PC Steam（Sixtar Gate: STARGAZER，IL2CPP）

### 💻 构建及部署方法
1. 用 Visual Studio 打开 `STARGAZER custom chart.slnx` 解决方案，或运行根目录下的 `build.bat`。（`tools/bodycheck` 是独立项目，需要时请单独构建/运行。）
2. 构建后，`STARGAZER custom chart.csproj` 的部署目标会自动将 DLL 复制到游戏目录内的 `Mods/` 文件夹。
3. 不依赖游戏的单元测试可以通过 `dotnet test "STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj"` 运行。
4. 模组本体能否在没有游戏 DLL 的情况下以 net6.0 编译，可以用 `dotnet run --project tools/bodycheck -c Release` 检查（CI 中也会运行）。
5. 发布时，在安装了游戏的 PC 上依次运行 `.\tools\release.ps1`（验证 + `dist\STARGAZER custom chart.dll`）→ `.\tools\release.ps1 -Publish`（标签·GitHub 发布）。版本号需要在 csproj 的 `<Version>`、`Properties/AssemblyInfo.cs` 以及 `CHANGELOG.md` 的 `## [버전]`（版本）三处一起更新。如需跳过复制到 Mods 文件夹，请使用 `-p:SkipDeploy=true`。

构建需要游戏文件夹中的 `MelonLoader/Il2CppAssemblies/`（MelonLoader 在游戏运行时生成的互操作 DLL）。
如果没有该文件夹，请先在装有 MelonLoader 的状态下运行一次游戏，然后再构建。

---

## 📝 文档（Docs）

文档的完整列表和分类标准请参阅 **[docs-zh-CN/README.md](docs-zh-CN/README.md)**。

常用文档：
* [自制曲目制作指南](docs-zh-CN/GUIDE_CUSTOM_ALBUM.md) — `hwa` 文件夹结构、`info.txt`、`config.txt`
* [BMS 转换规则](docs-zh-CN/REFERENCE_BMS_CONVERSION.md) — 通道·轨道映射、分数映射、长条
* [自制曲目流程](docs-zh-CN/REFERENCE_CUSTOM_TRACK_PIPELINE.md) — 哪个 Hook 负责什么
* [全 Perfect 判定系统](docs-zh-CN/REFERENCE_ALL_PERFECT.md) — 通过四重 Hook 无条件引导为最高判定的结构
* [更新日志（CHANGELOG）](CHANGELOG.md) — 重构·改进·测试记录（过去的日志位于 `docs/archive/`）

---

## 👥 开发者及贡献者（Credits）

| 名称 | 职责 |
| --- | --- |
| **화영왕** ([@magjangin](https://github.com/magjangin)) | 策划 · 开发 · 实机验证 |
| **Claude** (Anthropic) | 编写代码及辅助分析游戏内部 |
| **Antigravity** (Google) | 编写代码及辅助分析游戏内部 |

游戏程序集分析使用 [ILSpy](https://github.com/icsharpcode/ILSpy)，运行时 Hook 使用
[MelonLoader](https://github.com/LavaGang/MelonLoader) 和 [HarmonyLib](https://github.com/pardeike/Harmony)。

本模组不会再分发任何游戏文件或音频。自制曲目的谱面、音频和封面由用户自行准备。
