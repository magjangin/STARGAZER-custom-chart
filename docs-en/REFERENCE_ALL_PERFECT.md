[한국어](../docs/REFERENCE_ALL_PERFECT.md) · [English](REFERENCE_ALL_PERFECT.md) · [日本語](../docs-ja/REFERENCE_ALL_PERFECT.md) · [简体中文](../docs-zh-CN/REFERENCE_ALL_PERFECT.md)

> This is a translation of the Korean document.

# All-Perfect Judgment System Reference

Documents the judgment pipeline structure and All-Perfect override logic in Sixtar Gate: STARGAZER (IL2CPP x64).

---

## 1. Overview and Design Principles

When forcing key inputs to the highest judgment in a rhythm game, simply overriding the UI will not reflect in the final results screen's score, accuracy, or rank (BLUE STAR / 100.00%).
Conversely, changing only input judgment without touching the result buffer or widget effects causes mismatches (FAST/SLOW effects still appear, or score is lost).

Therefore, for a complete All-Perfect experience, a **4-Stage Pipeline Patch** architecture is applied:

```
[Note Input Occurs]
      │
      ▼
1. JudgementExtension.FromTimeDiffernce (Postfix)
      │ ─> Force judgment (EJudgements) to BLUE (0)
      │ ─> Zero judgeTiming error to 0.0f (suppresses FAST/SLOW)
      ▼
2. JudgementExtension.TryJudgeHead (Postfix)
      │ ─> Lock BLUE on head-hit judgment for long/normal notes
      ▼
3. TravelPlayer.INNER_Result.BufferProcess (Prefix)
      │ ─> Force-inject TickEventData.judge = BLUE
      │ ─> Aggregate 100% top judgment into result stats, cumulative score, combo
      ▼
4. JudgementWidget.Watch (Prefix)
      │ ─> Force-inject TickEventData.judge = BLUE
      │ ─> Render in-game judgment UI & BLUE STAR effects
```

---

## 2. Detailed Hook Points & RVA Info

Target game build: Steam Build ID `21205351` (game version `1.0.7.001`, Unity `2022.3.50f1`, x64 `GameAssembly.dll`).

| # | Class / Method | RVA | Native VA | Patch Type | Role & Behavior |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `Stargazer.Play.Extensions.JudgementExtension.FromTimeDiffernce` | `0x437510` | `0x180437510` | **Postfix** | Overwrites `__result = EJudgements.BLUE` and `judgeTiming = 0.0f` when comparing input vs note time delta |
| **2** | `Stargazer.Play.Extensions.JudgementExtension.TryJudgeHead` | `0x437CC0` | `0x180437CC0` | **Postfix** | Locks `result = EJudgements.BLUE` whenever a lane's head note judgment succeeds (`__result == true`) |
| **3** | `Stargazer.Play.TravelPlayer.INNER_Result.BufferProcess` | `0x41A070` | `0x18041A070` | **Prefix** | Overwrites `te.judge = EJudgements.BLUE` during event-buffer processing so final score/combo reflect 100% |
| **4** | `Stargazer.Play.Widgets.JudgementWidget.Watch` | `0x41CDD0` | `0x18041CDD0` | **Prefix** | Sets `t.judge = EJudgements.BLUE` when the judgment widget watches events so BLUE STAR UI plays |

---

## 3. Implementation Details

Implementation file: [`JudgeAllPerfectPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/JudgeAllPerfectPatch.cs)

### 3.1 Dynamic Patch Initialization (`Initialize`) & Patch Isolation
Target types (`JudgementExtension`, `TravelPlayer`, `JudgementWidget`) are resolved at runtime via `StargazerCustomChartMod.ResolveGameType` instead of compile-time `typeof` (including short-type-name fallback on namespace renames). Each of the 4 patches is also isolated in its own `try/catch`, so even if a game update removes one type or method, the remaining patches still apply cleanly.
`Initialize` is called at three points:
- `ModEntry.OnInitializeMelon()`: primary initialization on mod load
- `ModEntry.OnLateInitializeMelon()`: reinforcement at late init
- `ModEntry.OnSceneWasLoaded()`: guarantees binding upon entering the play scene

Until all 4 are applied, **only missing patches are retried**, while already-applied ones are tracked by name (`_patched` set) and skipped.
Once all 4 are applied, `Initialize` returns immediately. If only some succeeded, the log warns `[JudgePatch] 올 퍼펙트 패치가 N/4개만 적용됐습니다` (only N/4 All-Perfect patches applied) and retries on the next call.
(Previously, `_initialized` was set to true after the first call regardless of how many succeeded, preventing retries after partial failure.)

### 3.2 Nested Types, Signature Fallback Resolution, Positional Binding
- `TravelPlayer+INNER_Result` is looked up via `ResolveGameType` or `PatchResolutionLogic.ResolveNestedType`, and if renamed, falls back only to the **unique** nested type containing `Result`.
- Each target method is resolved safely in 3 stages via `PatchResolutionLogic.ResolveMethodByShortSignature`:
  1. Exact name (e.g., `FromTimeDiffernce` plus `FromTimeDifference` in case the typo gets fixed) + matching return/parameter short type names and `ref` modifiers
  2. Preferred name fragment (`TimeDiffer`, `JudgeHead`, `Buffer`, `Watch`) + matching return/parameter signature as the **unique** candidate
  3. **Unique** candidate matching return/parameter signature (logs `[JudgePatch][resolve]` warning when fallback triggers)
- All 4 hook handlers use Harmony **positional binding (`__0`, `__2`)** instead of parameter names (`judgeTiming`, `result`, `te`, `t`), making them immune to parameter renames or metadata stripping.
- ⚠️ `FromTimeDiffernce`/`TryJudgeHead` are **instance methods** on `JudgementExtension` (`dump.cs`: `private EJudgements FromTimeDiffernce(...)`, `public bool TryJudgeHead(...)`). Search flags use `JudgementExtensionMethodFlags` (`Instance | Static`). During the 2026-11-19 refactor, passing only `Static` silently dropped two hooks (`[Health] 올 퍼펙트 판정: 일부 (2/4)`), which was spotted in live logs and fixed the same day. Because handlers only touch `__result` and positional args, they work whether static or instance.

### 3.3 Custom-Song Filter (`SaveGuardLogic.ShouldApplyAllPerfect`) & Enum Safety Validation
All 4 hook handlers decide per invocation via `SaveGuardLogic.ShouldApplyAllPerfect`:
- Requires `CustomConfig.AllPerfect == true`.
- When `CustomConfig.AllPerfectCustomOnly == true` (default), All-Perfect applies only while `StargazerCustomChartMod.IsCustomChartPlayActive && StargazerCustomChartMod.CurrentPlayAlbum is not null`, leaving official tracks under normal judgment.
- If `AllPerfectCustomOnly == false` is used to apply to official songs too, `TrackRecordSaveGuardPatch` blocks saving official records.
- During `Initialize`, the runtime integer value of `EJudgements.BLUE` is validated once (from v1.2.27 onward, also verifying that the enum resolved by `ResolveGameType` matches the compile-time interop `EJudgements` type) so that if a game update shifts enum order, the patch safely disables itself rather than writing corrupted judgment values. Furthermore, redundant reflection scans on already-loaded assemblies across scene transitions are optimized to retry only when the loaded assembly count changes.

---

## 4. Mod Config Integration (`CustomConfig`) & Zero-Patch Optimization

- **Config file path**: `savecustomkey/config.txt`
- **Config keys**:
  - `AllPerfect` (default: `false`)
  - `AllPerfectCustomOnly` (default: `true` — applies only to custom songs. If set to `false` to apply to official songs as well, `TrackRecordSaveGuardPatch` blocks saving official records to prevent leaderboard contamination.)
- **Supported formats**: `true/false`, `1/0`, `on/off`, `yes/no`, `켜기/끄기`, `사용/사용안함`, `是/否`, `开/关`

`FromTimeDiffernce`, `TryJudgeHead`, `BufferProcess`, and `Watch` are hot-path methods called on every note judgment.
Because settings are read once at game startup, when `AllPerfect=false`, `Initialize` **does not install any Harmony patches at all** and merely reports `HookHealth.ReportDisabled("올 퍼펙트 판정", "설정으로 꺼짐")`, keeping runtime trampoline overhead at zero.
