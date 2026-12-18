[한국어](../docs/REFERENCE_ALL_PERFECT.md) · [English](../docs-en/REFERENCE_ALL_PERFECT.md) · [日本語](../docs-ja/REFERENCE_ALL_PERFECT.md) · [简体中文](REFERENCE_ALL_PERFECT.md)

> 本文档为韩语原版的翻译。

# 全 Perfect（All-Perfect）判定系统参考

整理《Sixtar Gate: STARGAZER》（IL2CPP x64）的判定管线结构与全 Perfect（All-Perfect）操控逻辑。

---

## 1. 概述与设计原则

在音游中把按键时机引导为最高判定时，仅仅覆盖 UI 并不会反映到最终结算画面的分数、准确率或评级（BLUE STAR / 100.00%）中。
反之，如果只改输入判定而不处理结果缓冲区或控件演出，就会出现不一致（依然弹出 FAST/SLOW 提示、分数漏计）。

因此，为了实现完整的全 Perfect 环境，采用**四重联动 Hook（4-Stage Pipeline Patch）**结构：

```
[产生音符输入]
      │
      ▼
1. JudgementExtension.FromTimeDiffernce (Postfix)
      │ ─> 将判定 (EJudgements) 强制设为 BLUE (0)
      │ ─> 将 judgeTiming 误差清零为 0.0f（抑制 FAST/SLOW）
      ▼
2. JudgementExtension.TryJudgeHead (Postfix)
      │ ─> 长条/普通音符头部击中判定时固定为 BLUE
      ▼
3. TravelPlayer.INNER_Result.BufferProcess (Prefix)
      │ ─> 强制注入 TickEventData.judge = BLUE
      │ ─> 将 100% 最高判定计入结果统计、累计分数、连击
      ▼
4. JudgementWidget.Watch (Prefix)
      │ ─> 强制注入 TickEventData.judge = BLUE
      │ ─> 演出游戏内判定 UI 与蓝星 (BLUE) 特效
```

---

## 2. 详细 Hook 点与 RVA 信息

基准游戏构建：Steam Build ID `21205351`（游戏版本 `1.0.7.001`，Unity `2022.3.50f1`，x64 `GameAssembly.dll`）。

| 序号 | 类 / 方法 | RVA | 原生 VA | 补丁方式 | 作用与处理内容 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `Stargazer.Play.Extensions.JudgementExtension.FromTimeDiffernce` | `0x437510` | `0x180437510` | **Postfix** | 在比较输入时间与音符时间差的结果中，覆写 `__result = EJudgements.BLUE`、`judgeTiming = 0.0f` |
| **2** | `Stargazer.Play.Extensions.JudgementExtension.TryJudgeHead` | `0x437CC0` | `0x180437CC0` | **Postfix** | 当轨道头部音符判定成功（`__result == true`）时固定 `result = EJudgements.BLUE` |
| **3** | `Stargazer.Play.TravelPlayer.INNER_Result.BufferProcess` | `0x41A070` | `0x18041A070` | **Prefix** | 处理判定事件缓冲区时覆写 `te.judge = EJudgements.BLUE`，使最终结算分数/连击 100% 生效 |
| **4** | `Stargazer.Play.Widgets.JudgementWidget.Watch` | `0x41CDD0` | `0x18041CDD0` | **Prefix** | 判定控件监听事件时设置 `t.judge = EJudgements.BLUE`，呈现出 BLUE STAR UI |

---

## 3. 实现细节

实现文件：[`JudgeAllPerfectPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/JudgeAllPerfectPatch.cs)

### 3.1 动态补丁初始化 (`Initialize`) 与补丁隔离
目标类型（`JudgementExtension`、`TravelPlayer`、`JudgementWidget`）在运行时通过 `StargazerCustomChartMod.ResolveGameType` 解析，而不使用编译期 `typeof`（包含命名空间变更时的短类型名回退）。此外 4 个补丁各自独立封装在 `try/catch` 中，即使游戏更新导致某个类型或方法消失，其余补丁仍能正常应用。
`Initialize` 在以下三个时机调用：
- `ModEntry.OnInitializeMelon()`：模组加载时初次初始化
- `ModEntry.OnLateInitializeMelon()`：延迟初始化时机加固
- `ModEntry.OnSceneWasLoaded()`：进入游玩场景时确保绑定到位

在 4 个补丁全部挂上之前，**仅重试缺失的补丁**，已挂上的通过名称（`_patched` 集合）记录不再重复挂接。
4 个全部挂上后 `Initialize` 直接返回。如果只挂上一部分，日志会留下 `[JudgePatch] 올 퍼펙트 패치가 N/4개만 적용됐습니다` 警告并在下次调用时重试。
（此前不管成功几个，首次调用后就把 `_initialized` 设为 true，导致部分失败也不会重试。）

### 3.2 嵌套类 (Nested Type)、签名替代解析、按位置绑定
- `TravelPlayer+INNER_Result` 通过 `ResolveGameType` 或 `PatchResolutionLogic.ResolveNestedType` 查找，若改名则仅回退到名称包含 `Result` 的**唯一**嵌套类型。
- 每个目标方法通过 `PatchResolutionLogic.ResolveMethodByShortSignature` 分 3 步安全解析：
  1. 精确名称（如 `FromTimeDiffernce` 及防拼写修正的 `FromTimeDifference`）+ 返回值/参数短类型名及 `ref` 修饰符匹配
  2. 偏好名称片段（`TimeDiffer`、`JudgeHead`、`Buffer`、`Watch`）+ 返回值/参数签名匹配的**唯一**候选
  3. 返回值/参数签名匹配的**唯一**候选（触发替代解析时输出 `[JudgePatch][resolve]` 警告）
- 4 个 Hook 处理函数使用 Harmony **按位置绑定 (`__0`, `__2`)** 代替参数名（`judgeTiming`、`result`、`te`、`t`），不受参数改名或元数据裁剪影响。
- ⚠️ `FromTimeDiffernce`/`TryJudgeHead` 是 `JudgementExtension` 的**实例方法**（`dump.cs`：`private EJudgements FromTimeDiffernce(...)`、`public bool TryJudgeHead(...)`）。查找标志位使用 `JudgementExtensionMethodFlags`（`Instance | Static`）。在 2026-11-19 重构时曾误传仅 `Static` 导致两个 Hook 静默漏掉（`[Health] 올 퍼펙트 판정: 일부 (2/4)`），当天通过实机日志发现并修复。由于处理函数只用 `__result` 和位置绑定，无论静态还是实例方法均可正常工作。

### 3.3 自制曲专用过滤 (`SaveGuardLogic.ShouldApplyAllPerfect`) 与枚举安全校验
4 个 Hook 处理函数每次调用时都通过 `SaveGuardLogic.ShouldApplyAllPerfect` 决定是否生效：
- 必须满足 `CustomConfig.AllPerfect == true`。
- 当 `CustomConfig.AllPerfectCustomOnly == true`（默认值）时，仅在 `StargazerCustomChartMod.IsCustomChartPlayActive && StargazerCustomChartMod.CurrentPlayAlbum is not null` 期间启用全 Perfect，使官方曲目仍保持正常判定游玩。
- 若设 `AllPerfectCustomOnly == false` 对官方曲目也生效，则由 `TrackRecordSaveGuardPatch` 拦截官方成绩保存。
- `Initialize` 时会校验一次 `EJudgements.BLUE` 的运行时整数值（自 v1.2.27 起同时校验 `ResolveGameType` 选出的枚举是否与编译期互操作 `EJudgements` 为同一类型），若游戏更新导致枚举顺序错位则安全禁用补丁，避免写入错误判定值。此外，还优化了每次切换场景对已加载程序集的重复反射扫描，仅在程序集数量变化时才重新尝试。

---

## 4. 模组设置联动 (`CustomConfig`) 与零补丁优化

- **配置文件路径**：`savecustomkey/config.txt`
- **配置键**：
  - `AllPerfect`（默认值：`false`）
  - `AllPerfectCustomOnly`（默认值：`true` — 仅在自制曲目生效。若改为 `false` 对官方曲目也生效，`TrackRecordSaveGuardPatch` 会拦截官方记录保存以防污染排行榜。）
- **支持格式**：`true/false`、`1/0`、`on/off`、`yes/no`、`켜기/끄기`、`사용/사용안함`、`是/否`、`开/关`

`FromTimeDiffernce`、`TryJudgeHead`、`BufferProcess`、`Watch` 这 4 个方法是在每次音符判定时调用的热路径。
由于设置只在游戏启动时读取一次，当 `AllPerfect=false` 时，`Initialize` **根本不挂接任何 Harmony 补丁**，只记录 `HookHealth.ReportDisabled("올 퍼펙트 판정", "설정으로 꺼짐")`，将运行时跳板开销维持在 0。
