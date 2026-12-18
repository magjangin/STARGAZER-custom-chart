[한국어](../docs/REFERENCE_ALL_PERFECT.md) · [English](../docs-en/REFERENCE_ALL_PERFECT.md) · [日本語](REFERENCE_ALL_PERFECT.md) · [简体中文](../docs-zh-CN/REFERENCE_ALL_PERFECT.md)

> このドキュメントは韓国語版の翻訳です。

# オールパーフェクト (All-Perfect) 判定システムリファレンス

Sixtar Gate: STARGAZER (IL2CPP x64) における判定パイプライン構造とオールパーフェクト (All-Perfect) 操作ロジックについて整理します。

---

## 1. 概要および設計原則

リズムゲームでキー入力タイミングを最高判定へ誘導する際、単なる UI オーバーライドだけでは最終リザルト画面のスコア・精度・ランク (BLUE STAR / 100.00%) に反映されません。
逆に、入力判定だけを変えて結果バッファやウィジェット演出に触れないと、不整合（FAST/SLOW 演出の発生、スコア欠落）が起きます。

そのため完全なオールパーフェクト環境を実現すべく、**4 重連携フック (4-Stage Pipeline Patch)** 構造を適用しています:

```
[ノーツ入力発生]
      │
      ▼
1. JudgementExtension.FromTimeDiffernce (Postfix)
      │ ─> 判定 (EJudgements) を BLUE (0) に強制
      │ ─> judgeTiming 誤差を 0.0f に除去 (FAST/SLOW 抑制)
      ▼
2. JudgementExtension.TryJudgeHead (Postfix)
      │ ─> ロングノーツ／通常ノーツのヘッドヒット判定時に BLUE 固定
      ▼
3. TravelPlayer.INNER_Result.BufferProcess (Prefix)
      │ ─> TickEventData.judge = BLUE 強制注入
      │ ─> 結果統計・累計スコア・コンボへ 100% 最高判定を集計
      ▼
4. JudgementWidget.Watch (Prefix)
      │ ─> TickEventData.judge = BLUE 強制注入
      │ ─> インゲーム判定 UI および BLUE STAR エフェクト演出
```

---

## 2. 詳細フック箇所および RVA 情報

基準ゲームビルド: Steam Build ID `21205351`（ゲームバージョン `1.0.7.001`、Unity `2022.3.50f1`、x64 `GameAssembly.dll`）。

| 番号 | クラス / メソッド | RVA | ネイティブ VA | パッチ方式 | 役割および処理内容 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `Stargazer.Play.Extensions.JudgementExtension.FromTimeDiffernce` | `0x437510` | `0x180437510` | **Postfix** | 入力時刻とノーツ時刻の差分比較結果から `__result = EJudgements.BLUE`、`judgeTiming = 0.0f` で上書き |
| **2** | `Stargazer.Play.Extensions.JudgementExtension.TryJudgeHead` | `0x437CC0` | `0x180437CC0` | **Postfix** | レーンのヘッドノーツ判定が成功 (`__result == true`) したときに `result = EJudgements.BLUE` 固定 |
| **3** | `Stargazer.Play.TravelPlayer.INNER_Result.BufferProcess` | `0x41A070` | `0x18041A070` | **Prefix** | 判定イベントバッファ処理時に `te.judge = EJudgements.BLUE` で上書きし最終リザルトのスコア/コンボへ 100% 反映 |
| **4** | `Stargazer.Play.Widgets.JudgementWidget.Watch` | `0x41CDD0` | `0x18041CDD0` | **Prefix** | 判定ウィジェットがイベントを監視する際に `t.judge = EJudgements.BLUE` を設定し BLUE STAR UI を演出 |

---

## 3. 実装の詳細

実装ファイル: [`JudgeAllPerfectPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/JudgeAllPerfectPatch.cs)

### 3.1 動的パッチ初期化 (`Initialize`) およびパッチ隔離
対象型 (`JudgementExtension`, `TravelPlayer`, `JudgementWidget`) はコンパイル時の `typeof` ではなく `StargazerCustomChartMod.ResolveGameType` でランタイム解決します（名前空間変更時の短い型名フォールバックを含む）。また 4 つのパッチがそれぞれ独立した `try/catch` で隔離されているため、ゲームアップデートで 1 つの型やメソッドが消えても残りのパッチは正常に適用されます。
`Initialize` は以下の 3 時点で呼ばれます:
- `ModEntry.OnInitializeMelon()`: MOD ロード時の 1 次初期化
- `ModEntry.OnLateInitializeMelon()`: 遅延初期化時点の補強
- `ModEntry.OnSceneWasLoaded()`: プレイシーン突入時の確実なバインド保証

4 つすべてが掛かるまでは**欠けているパッチのみを再試行**し、すでに掛けたパッチは名前（`_patched` 集合）で記録して重複適用しません。
4 つすべて掛かった後は `Initialize` が即座に戻ります。一部しか掛からなかった場合はログに `[JudgePatch] 올 퍼펙트 패치가 N/4개만 적용됐습니다` 警告が残り、次回呼び出し時に再試行します。
（以前は成功数に関わらず初回呼び出し後に `_initialized` を立てていたため、一部失敗しても再試行しませんでした。）

### 3.2 ネストクラス (Nested Type)、シグネチャ代替解決、位置ベースバインディング
- `TravelPlayer+INNER_Result` は `ResolveGameType` または `PatchResolutionLogic.ResolveNestedType` で取得し、名前が変わった場合は `Result` を含む**唯一の**ネスト型にのみフォールバックします。
- 各ターゲットメソッドは `PatchResolutionLogic.ResolveMethodByShortSignature` により 3 段階で安全に解決します:
  1. 正確な名前（例: `FromTimeDiffernce` および誤記修正に備えた `FromTimeDifference`）+ 戻り値/引数の短い型名および `ref` 有無の一致
  2. 優先名断片 (`TimeDiffer`, `JudgeHead`, `Buffer`, `Watch`) + 戻り値/引数シグネチャが一致する**唯一の**候補
  3. 戻り値/引数シグネチャが一致する**唯一の**候補（代替解決発生時は `[JudgePatch][resolve]` 警告を出力）
- 4 つのフックハンドラーは引数名 (`judgeTiming`, `result`, `te`, `t`) の代わりに Harmony **位置ベースバインディング (`__0`, `__2`)** を使い、引数名変更やメタデータストリップの影響を受けません。
- ⚠️ `FromTimeDiffernce`/`TryJudgeHead` は `JudgementExtension` の**インスタンスメソッド**です（`dump.cs`: `private EJudgements FromTimeDiffernce(...)`, `public bool TryJudgeHead(...)`）。探索フラグには `JudgementExtensionMethodFlags` (`Instance | Static`) を使います。2026-11-19 のリファクタリングで `Static` のみを渡してしまい 2 つのフックが静かに外れましたが (`[Health] 올 퍼펙트 판정: 일부 (2/4)`)、同日の実機ログで発見して復旧しました。ハンドラーは `__result` と位置バインディングしか使わないため、静的・インスタンスどちらでも動作します。

### 3.3 カスタム曲専用フィルタ (`SaveGuardLogic.ShouldApplyAllPerfect`) および列挙型安全検証
4 つのフックハンドラーは毎回の呼び出しで `SaveGuardLogic.ShouldApplyAllPerfect` を通じて判定適用有無を決めます:
- `CustomConfig.AllPerfect == true` である必要があります。
- `CustomConfig.AllPerfectCustomOnly == true`（既定値）なら `StargazerCustomChartMod.IsCustomChartPlayActive && StargazerCustomChartMod.CurrentPlayAlbum is not null` のときのみオールパーフェクトを適用し、公式収録曲は通常判定でプレイできます。
- `AllPerfectCustomOnly == false` で公式曲にも適用する場合、`TrackRecordSaveGuardPatch` が公式記録の保存を遮断します。
- `Initialize` 時に `EJudgements.BLUE` のランタイム整数値を 1 回検証し（v1.2.27 からは `ResolveGameType` が選んだ列挙型がコンパイル時インテロプ `EJudgements` と同じ型かもあわせて確認）、ゲームアップデートで列挙型順序がずれたときに誤った判定値を書き込まずパッチを安全に無効化します。さらにロード済みアセンブリに対するシーン遷移ごとの重複リフレクション探索も、アセンブリ数変化時にのみ再試行するよう最適化しました。

---

## 4. MOD 設定連携 (`CustomConfig`) および無パッチ最適化

- **設定ファイルパス**: `savecustomkey/config.txt`
- **設定キー**:
  - `AllPerfect`（既定値: `false`）
  - `AllPerfectCustomOnly`（既定値: `true` — カスタム曲のみで適用。`false` で公式曲にも適用する場合、`TrackRecordSaveGuardPatch` が公式記録の保存を遮断しランキング汚染を防ぎます。）
- **対応形式**: `true/false`, `1/0`, `on/off`, `yes/no`, `켜기/끄기`, `사용/사용안함`, `是/否`, `开/关`

`FromTimeDiffernce`, `TryJudgeHead`, `BufferProcess`, `Watch` の 4 メソッドはノーツ判定ごとに呼ばれるホットパスです。
設定はゲーム起動時に 1 回だけ読み込むため、`AllPerfect=false` なら `Initialize` で**そもそも Harmony パッチを一切掛けず**、`HookHealth.ReportDisabled("올 퍼펙트 판정", "설정으로 꺼짐")` のみを記録してランタイムトランポリンオーバーヘッドを 0 に保ちます。
