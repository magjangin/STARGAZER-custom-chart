[한국어](REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [English](REFERENCE_CUSTOM_TRACK_PIPELINE.en.md) · [日本語](REFERENCE_CUSTOM_TRACK_PIPELINE.ja.md) · [简体中文](REFERENCE_CUSTOM_TRACK_PIPELINE.zh-CN.md)

> 本文档为韩语原版的翻译。

# 自制曲目管线

梳理自制曲目从出现在列表中到最终播放的整个过程里，各个 Hook 分别负责什么。

## 总体概览

自制曲目是**通过复制官方曲目 “Starting Point”** 制作而成的。
由于游戏中没有从零新建曲目的方法，只能复制一个已有的曲目对象再替换显示内容。
这一事实决定了下面的整体设计。

```
hwa/<文件夹>/                   CustomAlbum      一个文件夹 = 一首曲目
      │
      ▼
TrackSelector.Set(List)         按专辑数量复制 startingpoint → 插入列表最前端
      │                         登记副本的原生指针 → 专辑映射
      ▼
INNER_TrackData.LoadJacketSprite 替换封面   ┐
INNER_TrackData.LoadBGMClip      替换音频   ├ 通过映射查到“自己的专辑”并提供资源
INNER_TrackData.LoadPreviewClip  替换试听   ┘
      │
      ▼
PlayerBase.Play(TravelArgs)     记住当前游玩的专辑/难度，应用自动演奏设置
      │
      ▼
INNER_PatternLoader._Load_b__5_0(Pattern)   将 Layer.Areas 替换为 BMS 谱面
```

## 识别自制曲目 — 对象同一性

**既不能靠显示名称，也不能靠 `TrackID` 区分。**

- 显示名称可以由用户在 `info.txt` 中随意修改。
- `TrackID` 与复制源**完全相同**（`startingpoint`）。如果用 `StartsWith` 比较，会把官方的 “Starting Point” 乃至 “Starting Point (yomoha Jazz Arrange)” 也误判为自制曲目，从而往官方曲目里注入自制封面与谱面。这是实际发生过的 Bug。

**出于同样原因，选择复制源也优先完全匹配。** `CloneSourceSelection.Pick` 会先在曲目列表中挑选 ID 严格等于 `startingpoint` 的曲目，只有找不到时才退而求其次选前缀匹配（`StartsWith`）的曲目并留下 `[TrackSelector.Set]` 警告。因为如果只用前缀匹配，视列表顺序不同，可能会把 “Jazz Arrange” 当成源来复制。
（该函数专用于*选择复制源*，*识别*自制曲目仅依靠下方的指针同一性。）

因此，在注入时会记录**我们亲手创建出来的对象的 IL2CPP 原生指针**，只把持有这些指针的对象判定为自制曲目。

```
Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)> InjectedCustomTrackAlbums
```

因为指针本身就能直接告诉我们“属于哪张专辑”，封面、音频、谱面、难度全靠这一次查询就能找到自己的文件夹。
同时保存托管包装器引用（`TrackRef`），防止对象被 GC 回收导致原生地址被复用。

**每个专辑的副本只创建一次并持续复用 (2026-11-23)。** 过去每次用新列表调用 `TrackSelector.Set`（如重新进入 Travel 模式）都会清空登记表重新复制，这会导致仍持有旧副本的界面或结算数据把该曲目当成官方 Starting Point，从而绕过记录保护。现在通过 `InjectedCloneByAlbum`（专辑 → 副本）把既有副本重新放回列表，且列表中已存在的副本不会重复插入（`CustomTrackInjectionLogic.FindAlbumsMissingFromList`，受 xUnit 覆盖）。
实机确认：重新进入时 `[TrackSelector.Set] … 적용=3/3 (재사용 3) 현재 트랙 수: 90`。

相关函数：`TryGetAlbumForTrack`、`RegisterInjectedCustomTrack`、`TryGetInjectedClone`
（`src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs`）

> `GetTrackIdText`（读取 TrackID）**仅用于选择复制源（`CloneSourceSelection.Pick`）**。绝对不能用于识别。
> 候选复制源中会排除已经注入的副本（相同 TrackID）。

## 封面 / 音频

| 目标 | Hook | 方式 |
| --- | --- | --- |
| 封面 | `INNER_TrackData.LoadJacketSprite(Action<Sprite>)` | 在 Prefix 中跳过原函数 (`return false`) 并直接把资源传给回调 |
| 音频 | `INNER_TrackData.LoadBGMClip(Action<AudioClip>)` | 同上 |
| 试听 | `INNER_TrackData.LoadPreviewClip(Action<AudioClip>)` | 同上 |

这三个方法都是签名相同的**按曲目实例划分的回调加载器**，因此采用同一套处理模式。
若不是自制曲目或找不到文件，则返回 `return true` 交回原函数处理。

由于回调不是普通 `Action<T>` 而是 IL2CPP 委托包装器，会通过反射查找 `Invoke` 并调用
（参见 [CAST_AND_WRAPPER_CODE_REFERENCE.zh-CN.md](CAST_AND_WRAPPER_CODE_REFERENCE.zh-CN.md)）。

音频通过 `UnityWebRequestMultimedia.GetAudioClip` 解码并缓存；如果在加载完成前就收到请求，会把回调放进队列，待加载完成时一并调用。

## 难度显示

**绝不能修改游戏元数据 (`INNER_TrackMetaData.levelString`)。**
一旦修改，进入曲目后就会永久卡死在加载画面。

已在 2026-08-08 通过两次实验证实：

1. 向共享 Dictionary 写入 8/8/8 → 卡死
2. 拆分成副本专用 Dictionary 再写入（官方曲目数据无损）→ **依然卡死**

两次实验唯一的共同变量就是“值被改了”，因此断定难度字符串并非仅作显示，而是在谱面模式资源加载路径上被读取。由于互操作程序集中没有方法体，无法确认游戏内部具体在哪一处使用。

因此**只覆盖 UI**。不同界面由不同的组件绘制：

| 界面 | 组件 | Setter | 应用时机 |
| --- | --- | --- | --- |
| 选曲 | `Travel.FocusedTrackViewer` | `LevelUnit.Set(string)` | 探针所挂 4 个方法的 Postfix |
| 难度选择 | `Travel.LevelSelector.LevelSelector` | `LevelItem.FetchLevelText(string)` | `FetchTrackRecord` / `FetchJacektImage` Postfix |
| 游玩 | `Play.Widgets.CurrentTrackViewer` | `TextProvider.DoTextSetter(string)` | `Listen(IPlayManager)` Postfix |
| 结算 | `Travel.Result.PlayInfoViewer` | `LevelItem.FetchLevelText(string)` | `ShowPlayInfo(ITravelResultData)` Postfix |

全都会调用**游戏自身的 setter**，从而保留原有格式与颜色。

### 在这些界面上踩过的坑

- **绝不能修补 `LevelSelector.Refresh`。** 调用频率极高，修补它会导致 `LevelSelector::Refresh` 每秒抛出数十次 `NullReferenceException`。重新应用改在 `FetchTrackRecord` / `FetchJacektImage` 中进行。
- **`LevelSelector.SetTrack` 实际上不会被调用。** 2026-08-08 实测确认后已于 2026-11-15 从补丁目标列表中移除。难度选择界面只会针对当前聚焦曲目打开，因此复用 `FocusedTrackViewer.currentTrack` 确定的判定即可。
- **通过反射读取 `SelectionItem<T>.selectedValue` 时得到的不是枚举。** 因为它是泛型，读出来是类似指针的整数（实测：`847634592`）。改用 `LevelItem` 的对象名称（`Cosmic`/`Stellar`/`Void`）作为键。名称末尾的 `(Clone)`、` (数字)` 复制后缀由 `LevelKeyResolutionLogic.NormalizeUnityObjectName` 剥离 (v1.2.29+)，即使更新后预制体在运行时动态生成，按名称匹配也会优先于顺序回退。顺序回退会把列表中的空槽位（`null` 项）也算作一位 (v1.2.34+，以前跳过空槽会导致后续难度顺移错位一格)。游玩界面也会用同样的 `ResolveLevelKey` 过滤 `TravelArgs` 中的难度字符串。

## 自动演奏

在 `PlayerBase.Play` Prefix 中设置 `IsAutoPlay`。
开关值从 `savecustomkey/config.txt` 的 `autoplay` 读取（游戏启动时读取一次）。
因为开启时不区分曲目，只要 `autoplay=true`，记录保护（`SaveGuardLogic` → `BlockOfficialAutoPlay`）也会拦截官方曲目的自动演奏成绩保存 (v1.2.0)。

## 音符演出（摇摆 / 速度混乱）

通过 `savecustomkey/config.txt` 中的 `NoteSway`、`NoteSpeedChaos` 开启的纯视觉效果。
配置项请参阅 [GUIDE_CUSTOM_ALBUM.zh-CN.md](GUIDE_CUSTOM_ALBUM.zh-CN.md#音符演出)。

实现：[`src/Hooks/Support/Play/NoteMotionSupport.cs`](../STARGAZER%20custom%20chart/src/Hooks/Support/Play/NoteMotionSupport.cs)、
[`src/Hooks/Patches/Play/NoteMotionPatches.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/NoteMotionPatches.cs)

### 为什么不会影响判定

判定由 `JudgementUnit.Judge(NoteObjectBase)` 把音符的 `Timing`（= `PrimitiveNote.Timing`，谱面数据）和播放时间与 `AcceptableTiming` 比较得出。音符对象的 `RectTransform` 不进入这一路径。
因此**只要只移动 `RectTransform`**，判定、分数和记录就完全不变。

游戏的速度相关字段（`NoteObjectBase.speedMultipleir`、`StargazerNote.MoveSpeed`）**一概不动**。
因为无从确认这些值究竟只用于渲染还是也参与时机计算（互操作程序集中没有方法体），所以速度混乱也采用“按倍率缩放位置”的方式实现。

### Hook 点

目标为 `StargazerNote.Behaviour(Single)` 和 `StargazerLongNote.Behaviour(Single)` 两个方法，**两者**都挂上 Prefix、Postfix 和 Finalizer（`[ThreadStatic] _noteMotionCallDepth` 重入防护）。

| 时机 | 作用 |
| --- | --- |
| Prefix | 回退上一帧施加的偏移量，把原始位置还给游戏（通过校验 `TransformPtr` 一致防止暂停恢复后产生永久漂移） |
| Postfix | 以游戏计算出的位置为基准重新加上偏移量 |
| Finalizer | 即使 `Behaviour` 内部抛出异常也安全恢复重入深度计数器 |

- 参数 `deltatime` 是**距离判定线还剩的秒数**（由 `NoteObjectBase.OnUpdate` 传入 `Timing - 当前时间`）。越过判定线后会变成负数。摇摆阻尼使用该值。
- 采用 Prefix/Postfix 成对处理的原因在于，无论游戏以绝对值写位置还是在上一帧位置上累加，都能**避免偏移量不断累积**。
- 长条会单独 override `Behaviour`，因此两个类型都要 Hook。当 override 调用 `base.Behaviour` 时会在同一帧内进入两次，由 `_noteMotionCallDepth` 与逐音符帧防护过滤掉第二次。
- 游玩结束或进入非游玩场景时，`ResetPlaySessionState()` 会调用 `ResetNoteMotionState()` 立即清空 `RectTransform` 缓存引用与活跃 tick；淘汰清理仅以音符更新活跃帧 tick（`_noteMotionActiveTick`）而非挂钟帧数为基准，因此长时间暂停后恢复也不会把存活音符清掉。
- **该 Hook 在每一帧都会对每个音符调用。** 绝不能使用带日志的公用 `HookPrefix`/`HookPostfix`。若配置全关闭，`Prepare()` 返回 `false`，根本不打补丁。

> 如果 `TargetMethods()` 返回**空列表**，Harmony 会尝试从特性查找目标并抛出 `"Undefined target method"` 异常。条件补丁必须一律通过 `Prepare()` 拦截。
> 该规则不仅适用于音符演出，还适用于**所有补丁类** — 参见下文 [补丁目标解析 & Hook 状态摘要 (`HookHealth`)](#补丁目标解析--hook-状态摘要-hookhealth)。

### 速度混乱 — 直接测量行进方向

**`StargazerNote.posRef` 不是判定线基准点。** 当初望文生义假定它是“音符位于判定线时的位置”结果错了。2026-08-09 实测它与音符当前位置的**数值完全相同**：

```
[NoteMotion] 첫 노트: pos=(0,1435.7) posRef=(0,1435.7) deltatime=2.991s
```

因此不再猜测基准点，而是连续测两帧音符的实际移动：

```
v      = Δ位置 / Δdeltatime          (deltatime = 距离判定线的剩余时间)
P(t)   = 判定线 + v·t
P(t·f) = P(t) + v·t·(f-1)            (f = 速度倍率)
```

不知道判定线位置也能**只靠偏移量**算出来。当 `t` 趋近 0 时偏移也趋近 0，因此无论倍率为多少，音符都会在准确时刻抵达判定线 — 只是看上去的下落速度变了。

摇摆轴也由该速度决定（若 `|v.y| >= |v.x|` 则沿 X 轴摇摆）。必须与行进轴垂直摇摆才能变成“左右摇摆”。

由于测量需要两帧，音符刚生成的第一帧还不知道速度。如果放任不管，第二帧偏移会猛然加上去导致音符跳变，因此**按轨道共享速度**，让新音符从第一帧起就直接使用同轨道其他音符已经测出的值。
（轨道键为音符父级 Transform 的 `InstanceID`。）

每首曲目会在日志中输出一次 `[NoteMotion] 진행 방향 측정: ...` 记录实测结果。

## 谱面注入（双层：Lambda Postfix + `onCompleted` 双重包装器）

在第一路径 `INNER_PatternLoader._Load_b__5_0(Pattern)` Postfix 以及第二备用路径 `INNER_PatternLoader.Load(TravelArgs)` Prefix 的 `onCompleted` 双重包装器 (Dual-Wrapper) 中整体替换 `Layer.Areas`。
详细转换规则请参阅 [REFERENCE_BMS_CONVERSION.zh-CN.md](REFERENCE_BMS_CONVERSION.zh-CN.md)。

- **第一路径**：编译器生成的 lambda (`_Load_b__5_0`)。即使游戏更新改变了 lambda 编号或闭包位置 (`__c`, `__c__DisplayClassN_M`)，`ResolveLambdaMethod` 也能依据所属方法 (`Load`)、精确签名 (`Pattern`) 及唯一性条件追踪到它。
- **第二路径 (Dual-Wrapper)**：为防第一路径的 lambda Hook 变得歧义或消失，在 `INNER_PatternLoader.Load` Prefix 中把实例的 `onCompleted`（`Il2CppSystem.Action<Pattern>`，改名时按类型唯一成员回退）包进包装器。
- **重复注入防护**：若两条路径都存活，会先执行 lambda 函数体里的 `onCompleted` (=包装器)，紧接着触发 lambda Postfix。`ProbeNoteArrayMembers` 会比较 `Pattern` 的 IL2CPP 原生指针 (`LastProbedPatternPtr`)，避免同一谱面模式被注入两次（托管包装器每次调用可能为新实例，因此不用 `ReferenceEquals`）。即便加载器被复用，也会把既有包装器重新连到 `_activePatternLoaderWrapper`，防止异步加载期间被 GC 回收。
- **清理前部空图层 & 安全 Clear**：把找到模板音符的首个图层前后的其余所有图层 `Areas` 归集到 `extraLayerAreas` 一并清空，且仅在校验过 `Areas.Add` 类型兼容性后才清空现有谱面，杜绝 0 音符事故。
- **官方曲目保护**：无论官方曲还是自制曲，每次加载谱面模式都会触发该回调。调用方与注入函数 (`TryInjectBmsChart`) 两侧都会双重检查 `IsCustomChartPlayActive && CurrentPlayAlbum is not null`，确保只在自制曲目时介入。
- **重开曲目支持**：每次重开曲目 (`PlayerBase.Play`) 都会清空 `LastProbedPatternPtr` 与 `WrappedPatternLoaders`，因此重开时新加载的谱面模式也能正常重新注入。
- 如果专辑文件夹里没有 `.bms`，则跳过注入，原样游玩 **Starting Point 原版谱面**。

## 拦截成绩保存 (Save Guard)

自制曲目的 `TrackID` 与 Starting Point 相同，若照常保存成绩就会**覆盖官方 Starting Point 的记录**。

| Hook | 方式 |
| --- | --- |
| `UserDataLoader+INNER_TrackRecordModule.SaveTrackRecord(ITravelResultData)` | Prefix 中若 `PlayData.PlayTrack` 为我们注入的对象，则返回 `return false` 跳过保存 |

- 从 `result` 提取 `PlayData` (`TravelArgs`) → `PlayTrack` (`ITrackData`) 使用 `TryGetMemberByType`，即使属性改名也能继续工作。
- 就算游戏更新导致 `result` 或 `PlayTrack` 本身都无法提取，只要当前处于 `IsCustomChartPlayActive && CurrentPlayAlbum is not null` 状态，就会**防御性地拦截保存 (`return false`)**，防止污染官方 Starting Point 记录。即使不在自制曲目游玩中，只要开启了官方曲 `AllPerfect` (`AllPerfect=true && AllPerfectCustomOnly=false`) 或 `autoplay=true` 同样会拦截（`TrackRecordSaveGuardPatch` 发生异常时亦采取 fail-closed，v1.2.2）。
- 如果取出了 `PlayTrack` 却未被识别为注入对象，而开始游玩时明明是自制曲目（例如更新后结果数据复制或重新包装了曲目），也会通过 `BlockDefensiveTrackMismatch` 拦截 (2026-11-20)。
- 就算保存模块的类名整个改掉，只要全游戏中 `SaveTrackRecord(ITravelResultData)`（含替代名称）的具体实现**唯一**，`PatchSpec.WithTypeScanFallback()` 就能挂上它。因 Il2CppInterop 会把接口 `ITrackRecordModule` 暴露成普通类，故借助原生类标志位过滤掉接口和抽象类（已实机验证，[rationale.md](handover/rationale.md) 第 1 层第 4 步）。
- 判定规则位于纯逻辑 `SaveGuardLogic.Evaluate`（单元测试覆盖）。
- 实现：[`src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs)

> **范围之外（2026-11-20 对照转储，v1.2.9 更新）。** 被拦截的只有 `SaveTrackRecord` 这一个方法。目前 `ITrackRecordModule` 实现只有 `UserDataLoader+INNER_TrackRecordModule` 一个，没有其他保存曲目记录的路径。但结算界面 `ResultViewer` 的 `RewardVolts`（VOLT 奖励 → `INNER_CurrencyModule.AddVolts`）、`UpdateStatistics`（统计）、`CheckAchievement`（成就）在自制曲中仍照常执行。开启 `UnlockAll` 时 `GetVolts` 固定为 999,999，因此体会不到 VOLT 变动，成就也因 Goldberg 模拟器而停留在离线状态。虽然结算界面 (`ResultClear`/`ResultFail`) 是单独的场景，但 `SaveGuardLogic.ShouldPreservePlaySession` 会将会话一直维持到结算场景，今后若有需要拦截，只需将 `INNER_CurrencyModule.AddVolts`/`ResultViewer.UpdateStatistics` Prefix 绑定到相同的自制游玩判断即可。

## 补丁目标解析 & Hook 状态摘要 (`HookHealth`)

所有 `[HarmonyPatch]` 类都在 `Prepare()` 中查找目标方法，并把按功能统计的应用数量报告给 `HookHealth`
([`PatchTargetSupport.PrepareTargets`](../STARGAZER%20custom%20chart/src/Hooks/Support/Common/PatchTargetSupport.cs)、
[`HookHealth.cs`](../STARGAZER%20custom%20chart/src/Core/HookHealth.cs))。

```csharp
private static readonly List<MethodBase> Targets = new List<MethodBase>();
private static bool Prepare() => PrepareTargets(Targets, specs, "FeatureName");
private static IEnumerable<MethodBase> TargetMethods() => Targets;
```

- **分阶段拆解 (`HookPhase`)**：公用分发器 (`InvocationPatches.cs`) 拆分为 `InvocationPrefixPatches` 与 `InvocationPostfixPatches`，每个目标只挂上实际需要的那一侧（Prefix 或 Postfix），以消除没有处理函数的空对侧跳板以及 `object[]` 装箱开销。
- **按逻辑名分发**：`PrepareTargets` 会建立实际打上补丁的 `MethodBase` → `PatchSpec.LogicalName` 映射，`HookPrefix`/`HookPostfix` 不看运行时方法名而是按逻辑名确定 `HookKind`。因此通过替代名称（`WithAlternates`，如 `FetchJacektImage` → `FetchJacketImage`）或 lambda 替代解析匹配到的方法也能精确路由到对应处理函数。
- **安全跳过**：如果一个目标也没找到，`Prepare()` 返回 `false` 仅跳过**该类本身**。一旦 `TargetMethods()` 返回空列表，Harmony 会抛出 `"Undefined target method"` 异常导致整个 `PatchAll` 中断，因此绝不能返回空列表。
- **状态摘要与更新检测**：所有补丁（含延迟补丁）尝试结束后，`HookHealth.LogSummary()` 会以 `[Health]` 块输出一次全部功能的 `(已应用数 / 预期数)`；若 `GameAssembly.dll`·`global-metadata.dat` 的大小或修改时间（`savecustomkey/.game-fingerprint`，v2 格式 `v2|ga=…|meta=…`）与上次运行不一致，就会附上变动文件名输出游戏更新警告及核查步骤。比较规则位于纯逻辑 `GameVersionLogic`（单元测试覆盖），v1 指纹（`大小:Ticks`）及 `meta=none`（未找到文件）为防误报仅比较 GameAssembly 部分，`ga=none` 时视为首次运行 (`FirstRun`)。
- **Steam 构建核查**：读取 `steamapps/appmanifest_3446490.acf`，若 `buildid` 与 `GameVersionLogic.PinnedSteamBuildId` 不符、存在待安装更新（`TargetBuildID` 非 `0`/空且不同于 `buildid`，或 `StateFlags` 命中 `SteamStateFlagUpdatePendingMask` `2 | 256 | 512 | 1024 | 1048576 | 2097152 | 4194304` — `StateFlags` 为 uint32 故按 `long` 解析），或 `AutoUpdateBehavior≠1` 且非只读，则会分别警告（若无 ACF 文件则视为在 Steam 外独立保存的副本并静默跳过）。
- **核心功能升级告警**：若 `HookHealth.CriticalFeatures`（当前为 `기록 보호(SaveGuard)`、`공용 훅(Prefix)`）处于失败/部分状态，或过了 `OnLateInitializeMelon` 仍一次也未报告（怀疑 `PatchAll` 中断），会额外输出 `[Health][CRITICAL]` Error 日志。
- **分发表自检**：启动时 `ValidateInvocationHookTable` 会调用 `PatchResolutionLogic.FindDispatchTableMismatches` 检查 `InvocationPatchSpecs` ↔ `HookKindsByLogicalName` ↔ `PrefixHookKinds`（阶段）↔ `FocusedHarmonyInvocationMethods` 是否一致，发现不一致则报 `[HookPatch][table]` Error（防止 Hook 挂上了但处理函数落入 `HookKind.None` 的静默失效）。

## 其他实测记录

- `INNER_TrackData._metaData` 不是字段而是 **auto-property**。先按字段查找会失败。
- `SoundPlayer` 的真实命名空间是 `Il2CppStarlike.Sound`。不存在 `Il2CppStargazer.Starlike` 这个命名空间。
- IL2CPP 可能会共享引用类型泛型方法的原生实现。曾出现挂在 `Action<List<ITrackData>>.Invoke` 上的补丁同时拦截到 `Action<AudioClip>.Invoke` 并打出错误日志的情况。必须加上参数类型防护。
