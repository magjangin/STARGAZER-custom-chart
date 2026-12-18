[한국어](../docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [English](../docs-en/REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [日本語](REFERENCE_CUSTOM_TRACK_PIPELINE.md) · [简体中文](../docs-zh-CN/REFERENCE_CUSTOM_TRACK_PIPELINE.md)

> このドキュメントは韓国語版の翻訳です。

# カスタムトラックパイプライン

カスタム曲が曲リストに表示されて再生されるまで、どのフックが何をするかを整理します。

## 全体像

カスタムトラックは**公式曲「Starting Point」を複製して**作ります。
ゲーム内に新しいトラックを一から作る方法がないため、既存のトラックオブジェクトを複製して表示内容だけを差し替える方式です。
この事実が以下の設計全体を決定づけています。

```
hwa/<フォルダ>/                  CustomAlbum      1 フォルダ = 1 曲
      │
      ▼
TrackSelector.Set(List)          アルバム数だけ startingpoint を複製 → リスト先頭へ注入
      │                          複製本のネイティブポインタ → アルバムのマッピングを登録
      ▼
INNER_TrackData.LoadJacketSprite ジャケット差し替え ┐
INNER_TrackData.LoadBGMClip      音源差し替え       ├ マッピング照会で「自分のアルバム」を探して提供
INNER_TrackData.LoadPreviewClip  プレビュー差し替え ┘
      │
      ▼
PlayerBase.Play(TravelArgs)      再生中のアルバム/難易度を記憶、オートプレイ設定を適用
      │
      ▼
INNER_PatternLoader._Load_b__5_0(Pattern)   Layer.Areas を BMS 譜面に差し替え
```

## カスタムトラックの識別 — オブジェクト同一性

**表示名でも `TrackID` でも区別できません。**

- 表示名はユーザーが `info.txt` で自由に変更します。
- `TrackID` は複製元と**完全に同じ**です (`startingpoint`)。`StartsWith` 比較を使うと、公式「Starting Point」や「Starting Point (yomoha Jazz Arrange)」までカスタムと誤認し、公式曲にカスタムジャケットや譜面が注入されてしまいます。実際に起きたバグです。

**複製元の選択も同じ理由で完全一致を優先します。** `CloneSourceSelection.Pick` は曲リストから ID が厳密に `startingpoint` のトラックを先に選び、見つからない場合のみ前方一致 (`StartsWith`) トラックへ下げて `[TrackSelector.Set]` 警告を残します。前方一致だけだとリスト順によっては「Jazz Arrange」が元として複製され得るためです。
（この関数は*複製元選択*専用であり、カスタム曲の*識別*は下のポインタ同一性のみで行います。）

そこで**私たちが自作したオブジェクトの IL2CPP ネイティブポインタ**を注入時点で記録し、そのポインタを持つオブジェクトだけをカスタムと判定します。

```
Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)> InjectedCustomTrackAlbums
```

ポインタがそのまま「どのアルバムか」まで教えてくれるため、ジャケット・音源・譜面・難易度のすべてがこの 1 回の照会で自分のフォルダを見つけます。
マネージドラッパー参照 (`TrackRef`) も併せて保持し、GC 回収によるネイティブアドレス再利用を防ぎます。

**複製本はアルバムごとに 1 回だけ作り継続して再利用します (2026-11-23)。** 以前は `TrackSelector.Set` が新しいリストで呼ばれるたびに（トラベルモード再突入など）登録表を空にして作り直していましたが、それでは古い複製本を握っていた画面・リザルトデータがそのトラックを公式 Starting Point と見なして記録保護がすり抜ける恐れがありました。現在は `InjectedCloneByAlbum`（アルバム → 複製本）で既存複製本を再挿入し、リスト途中にすでに入っている複製本は重複挿入しません (`CustomTrackInjectionLogic.FindAlbumsMissingFromList`、xUnit 対象)。
実機確認: 再突入時 `[TrackSelector.Set] … 적용=3/3 (재사용 3) 현재 트랙 수: 90`。

関連関数: `TryGetAlbumForTrack`, `RegisterInjectedCustomTrack`, `TryGetInjectedClone`
(`src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs`)

> `GetTrackIdText`（TrackID 読み取り）は**複製元選択 (`CloneSourceSelection.Pick`) 用途でのみ**使います。識別には使ってはいけません。
> 複製元候補からはすでに注入した複製本（同一 TrackID）を除外します。

## ジャケット / 音源

| 対象 | フック | 方式 |
| --- | --- | --- |
| ジャケット | `INNER_TrackData.LoadJacketSprite(Action<Sprite>)` | Prefix でオリジナルをスキップ (`return false`) しコールバックへ直接渡す |
| 音源 | `INNER_TrackData.LoadBGMClip(Action<AudioClip>)` | 同上 |
| プレビュー | `INNER_TrackData.LoadPreviewClip(Action<AudioClip>)` | 同上 |

3 つのメソッドはシグネチャが同じ**トラックインスタンス別コールバックローダー**なので同じパターンで処理します。
カスタムトラックでないかファイルがなければ `return true` でオリジナルに委譲します。

コールバックは通常の `Action<T>` ではなく IL2CPP デリゲートラッパーであるため、リフレクションで `Invoke` を探して呼び出します
([CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md) 参照)。

音源は `UnityWebRequestMultimedia.GetAudioClip` でデコードしてキャッシュし、読み込み完了前にリクエストが来た場合はコールバックをキューに積んで完了時にまとめて呼び出します。

## 難易度表示

**ゲームメタデータ (`INNER_TrackMetaData.levelString`) を書き換えてはいけません。**
書き換えると曲突入後のローディング画面で永久にフリーズします。

2026-08-08 に 2 度実験して確定しました。

1. 共有 Dictionary に 8/8/8 を記録 → フリーズ
2. クローン専用 Dictionary に分離してから記録（公式トラックデータは無傷）→ **それでもフリーズ**

2 つの実験に共通する変数は「値変更」の 1 つだけであるため、難易度文字列は表示専用ではなくパターンアセット読み込み経路で参照されていると結論づけました。ゲーム内部で正確にどこで使われるかはインテロプアセンブリにメソッド本体がないため確認できていません。

そのため **UI だけを上書きします。** 画面ごとに描画するコンポーネントが異なります。

| 画面 | コンポーネント | セッター | 適用タイミング |
| --- | --- | --- | --- |
| 選曲 | `Travel.FocusedTrackViewer` | `LevelUnit.Set(string)` | プローブがフックした 4 メソッドの Postfix |
| 難易度選択 | `Travel.LevelSelector.LevelSelector` | `LevelItem.FetchLevelText(string)` | `FetchTrackRecord` / `FetchJacektImage` Postfix |
| プレイ | `Play.Widgets.CurrentTrackViewer` | `TextProvider.DoTextSetter(string)` | `Listen(IPlayManager)` Postfix |
| リザルト | `Travel.Result.PlayInfoViewer` | `LevelItem.FetchLevelText(string)` | `ShowPlayInfo(ITravelResultData)` Postfix |

すべて**ゲーム自身のセッター**を呼ぶため、元の書式・色が保たれます。

### これらの画面で踏んだ落とし穴

- **`LevelSelector.Refresh` はパッチしてはいけません。** 呼び出し頻度が非常に高く、パッチすると `LevelSelector::Refresh` で `NullReferenceException` が毎秒数十回発生します。再適用は `FetchTrackRecord` / `FetchJacektImage` で行います。
- **`LevelSelector.SetTrack` は実際には呼ばれません。** 2026-08-08 実測後、2026-11-15 にパッチ対象一覧から削除しました。難易度選択画面は現在フォーカス中の曲でしか開かないため、`FocusedTrackViewer.currentTrack` で確定した判定を再利用します。
- **`SelectionItem<T>.selectedValue` はリフレクションで読むと enum になりません。** ジェネリックのためポインタ風整数が返ります（実測: `847634592`）。代わりに `LevelItem` のオブジェクト名 (`Cosmic`/`Stellar`/`Void`) をキーにします。名前末尾の `(Clone)`・` (数字)` 複製接尾辞は `LevelKeyResolutionLogic.NormalizeUnityObjectName` が剥がすため (v1.2.29~)、アップデートでプレハブがランタイム生成されても名前一致が順序フォールバックより先に効きます。順序フォールバックはリストの空き枠 (`null` 項目) も 1 枠として数えます (v1.2.34~、以前は空き枠を飛ばして後続難易度が 1 枠ズレることがありました)。プレイ画面も `TravelArgs` の難易度文字列を同じ `ResolveLevelKey` で通して使います。

## オートプレイ

`PlayerBase.Play` Prefix で `IsAutoPlay` を設定します。
オン/オフ値は `savecustomkey/config.txt` の `autoplay` から読み込みます（ゲーム起動時 1 回）。
曲の区別なくオンになるため、`autoplay=true` のときは記録保護 (`SaveGuardLogic` → `BlockOfficialAutoPlay`) が公式曲の自動演奏結果も保存しないようにします (v1.2.0)。

## ノーツ演出（揺れ / 速度カオス）

`savecustomkey/config.txt` の `NoteSway`、`NoteSpeedChaos` で有効にする純粋な視覚効果です。
設定項目は [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md#ノーツ演出) を参照してください。

実装: [`src/Hooks/Support/Play/NoteMotionSupport.cs`](../STARGAZER%20custom%20chart/src/Hooks/Support/Play/NoteMotionSupport.cs)、
[`src/Hooks/Patches/Play/NoteMotionPatches.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/NoteMotionPatches.cs)

### なぜ判定に影響しないのか

判定は `JudgementUnit.Judge(NoteObjectBase)` がノーツの `Timing` (= `PrimitiveNote.Timing`、譜面データ) と再生時刻を `AcceptableTiming` で比較して出します。ノーツオブジェクトの `RectTransform` はこの経路に入りません。
したがって **`RectTransform` だけを動かす限り**、判定・スコア・記録は変わりません。

ゲームの速度関連フィールド (`NoteObjectBase.speedMultipleir`, `StargazerNote.MoveSpeed`) は**触りません。**
それらの値が描画のみに使われるのかタイミングにも使われるのか確認する手段がないため（インテロプに本体なし）、速度カオスも「位置を倍率分スケールする」方式で実装しました。

### フック箇所

対象は `StargazerNote.Behaviour(Single)` と `StargazerLongNote.Behaviour(Single)` の 2 つで、**両方**に Prefix・Postfix・Finalizer (`[ThreadStatic] _noteMotionCallDepth` 再入ガード) を掛けます。

| タイミング | 処理内容 |
| --- | --- |
| Prefix | 前フレームでこちらが乗せたオフセットを巻き戻し、ゲームへ元の位置を返す (`TransformPtr` 一致確認により一時停止復帰後も恒久ドリフトを防止) |
| Postfix | ゲームが計算した位置を基準にオフセットを再び乗せる |
| Finalizer | `Behaviour` 内部例外時でも再入深度カウンターを安全に復元する |

- 引数 `deltatime` は**判定線まで残りの秒数**です (`NoteObjectBase.OnUpdate` が `Timing - 現在時刻` を渡す)。判定線を過ぎると負になります。揺れ減衰はこの値を使います。
- Prefix/Postfix のペアで処理する理由は、ゲームが位置を絶対値で書こうと前回値へ加算しようと**オフセットが蓄積しないようにする**ためです。
- ロングノーツは `Behaviour` を別途 override するため両方の型をフックします。override が `base.Behaviour` を呼ぶと 1 フレームに 2 回入りますが、`_noteMotionCallDepth` とノーツ別フレームガードが 2 回目を弾きます。
- プレイ終了/非プレイシーン進入時に `ResetPlaySessionState()` が `ResetNoteMotionState()` を呼び、`RectTransform` キャッシュ参照とアクティブティックを即座に空にします。またプルーニングは実時間の壁時計フレームではなくノーツ更新アクティブフレームティック (`_noteMotionActiveTick`) 基準のみで動くため、長時間一時停止後に再開しても生存中のノーツが消えません。
- **このフックは毎フレーム・全ノーツごとに呼ばれます。** 共用の `HookPrefix`/`HookPostfix`（ログ出力込み）を使ってはいけません。設定がすべてオフなら `Prepare()` が `false` を返してパッチ自体を当てません。

> `TargetMethods()` が**空リスト**を返すと、Harmony が属性から対象を探そうとして `"Undefined target method"` で例外を投げます。条件付きパッチは必ず `Prepare()` で止めなければなりません。
> この規則はノーツ演出だけでなく**すべてのパッチクラス**に適用されます — 下の [パッチ対象の解決 & フック状態の要約 (`HookHealth`)](#パッチ対象の解決--フック状態の要約-hookhealth) を参照。

### 速度カオス — 進行方向は直接測る

**`StargazerNote.posRef` は判定線基準点ではありません。** 名前だけを見て「ノーツが判定線に置かれたときの位置」と仮定して失敗しました。2026-08-09 の実測ではノーツの現在位置と**値が完全に一致していました**:

```
[NoteMotion] 첫 노트: pos=(0,1435.7) posRef=(0,1435.7) deltatime=2.991s
```

そのため基準点を推測せず、ノーツが実際に動く様子を 2 フレーム計測して使います。

```
v      = Δ位置 / Δdeltatime          (deltatime = 判定線までの残り時間)
P(t)   = 判定線 + v·t
P(t·f) = P(t) + v·t·(f-1)            (f = 速度倍率)
```

判定線位置を知らなくても**オフセットだけで**計算できます。`t` が 0 に近づくとオフセットも 0 になるため、倍率がいくつでも判定線にはちょうど定刻どおり到着します — 見た目の速さだけが変わります。

揺れ軸もこの速度から決めます (`|v.y| >= |v.x|` なら X 軸で揺らす)。進行軸と直交方向に揺らしてこそ「横揺れ」になるためです。

計測には 2 フレーム要するため、ノーツが出現した最初のフレームではまだ速度が分かりません。そのままにすると 2 フレーム目でオフセットが一気に付いてノーツが跳ねるので、**レーン単位で速度を共有**し、同じレーンの別ノーツがすでに測った値を新ノーツが 1 フレーム目から使います。
（レーンキーはノーツ親 Transform の `InstanceID`。）

曲ごとに 1 回 `[NoteMotion] 진행 방향 측정: ...` ログで実測値を残します。

## 譜面注入（2 階層：ラムダ Postfix + `onCompleted` 二重ラッパー）

1 次経路である `INNER_PatternLoader._Load_b__5_0(Pattern)` Postfix と、2 次バックアップ経路である `INNER_PatternLoader.Load(TravelArgs)` Prefix の `onCompleted` 二重ラッパー (Dual-Wrapper) にて `Layer.Areas` を丸ごと差し替えます。
詳しい変換規則は [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) をご覧ください。

- **1 次経路**: コンパイラ生成ラムダ (`_Load_b__5_0`)。ゲームアップデートでラムダ番号やクロージャ位置 (`__c`, `__c__DisplayClassN_M`) が変わっても、`ResolveLambdaMethod` が所有メソッド (`Load`) と正確なシグネチャ (`Pattern`) および唯一性条件で追跡します。
- **2 次経路 (Dual-Wrapper)**: 1 次ラムダフックが曖昧になったり消えたりした場合に備え、`INNER_PatternLoader.Load` Prefix でインスタンスの `onCompleted` (`Il2CppSystem.Action<Pattern>`、名前変更時は型ベース唯一メンバーフォールバック) をラッパーで包みます。
- **重複注入ガード**: 両経路とも生きている場合はラムダ本体内の `onCompleted` (=ラッパー) が先に呼ばれ、直後にラムダ Postfix が呼ばれます。`ProbeNoteArrayMembers` が `Pattern` の IL2CPP ネイティブポインタ (`LastProbedPatternPtr`) を比較し、同一パターンに譜面が 2 回注入されないよう防ぎます（マネージドラッパーは呼出ごとに別インスタンスになり得るため `ReferenceEquals` は不使用）。ローダーが再利用されても既存ラッパーを `_activePatternLoaderWrapper` へ再接続し、非同期ロード中に GC されないよう保護します。
- **手前の空レイヤー整理 & 安全な Clear**: テンプレートノーツを見つけた最初のレイヤーの前後にある他の全レイヤー `Areas` を `extraLayerAreas` にまとめて一緒に空にし、`Areas.Add` の型互換性を検証したあとでのみ既存譜面をクリアして 0 ノーツ事故を防ぎます。
- **公式曲保護**: このコールバックは公式曲でもカスタム曲でもパターン読み込みのたびに呼ばれます。カスタムトラック時のみ介入するよう呼出元と注入関数 (`TryInjectBmsChart`) の双方で `IsCustomChartPlayActive && CurrentPlayAlbum is not null` を二重確認します。
- **曲リスタート対応**: 曲リスタート (`PlayerBase.Play`) のたびに `LastProbedPatternPtr` と `WrappedPatternLoaders` を空にするため、リスタート時に新規ロードされたパターンにも正常に再注入されます。
- アルバムに `.bms` がなければ注入をスキップし、**Starting Point のオリジナル譜面**がそのまま出ます。

## 記録保存の遮断 (Save Guard)

カスタムトラックは `TrackID` が Starting Point と同じなので、結果をそのまま保存すると**公式 Starting Point の記録を上書きします。**

| フック | 方式 |
| --- | --- |
| `UserDataLoader+INNER_TrackRecordModule.SaveTrackRecord(ITravelResultData)` | Prefix で `PlayData.PlayTrack` が注入済みオブジェクトなら `return false` で保存をスキップ |

- `result` からの `PlayData` (`TravelArgs`) → `PlayTrack` (`ITrackData`) 抽出は `TryGetMemberByType` を使い、プロパティ名が変わっても動作します。
- もしゲームアップデートで `result` や `PlayTrack` の抽出自体に失敗しても、現在 `IsCustomChartPlayActive && CurrentPlayAlbum is not null` 状態なら**防御的に保存を遮断 (`return false`)** して公式 Starting Point 記録の汚染を防ぎます。カスタムプレイでなくても公式曲の `AllPerfect` (`AllPerfect=true && AllPerfectCustomOnly=false`) や `autoplay=true` がオンなら同様に遮断します (`TrackRecordSaveGuardPatch` 例外発生時も同じく fail-closed、v1.2.2)。
- `PlayTrack` は取り出せたものの注入オブジェクトとして識別されず、かつプレイ開始時はカスタム曲だった場合（アップデートで結果データがトラックを複製・ラップする場合）も `BlockDefensiveTrackMismatch` で遮断します (2026-11-20)。
- 保存モジュールクラス名が丸ごと変わっても、`PatchSpec.WithTypeScanFallback()` がゲーム全体で `SaveTrackRecord(ITravelResultData)`（代替名含む）具象メソッドが**唯一**ならそれに掛けます。Il2CppInterop がインターフェース `ITrackRecordModule` を通常クラスとして露出するため、ネイティブクラスフラグでインターフェース／抽象クラスを除外します（実機検証済み、[rationale.md](../docs/handover/rationale.md) 1 次層 4 段階）。
- 判定規則は純粋ロジック `SaveGuardLogic.Evaluate`（単体テスト対象）にあります。
- 実装: [`src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs)

> **範囲外（ダンプ照合 2026-11-20、v1.2.9 現行化）。** 止めているのは `SaveTrackRecord` 1 つだけです。`ITrackRecordModule` 実装は現在 `UserDataLoader+INNER_TrackRecordModule` の 1 つだけなので他の記録保存経路はありません。ただしリザルト画面 `ResultViewer` の `RewardVolts`（ボルト報酬 → `INNER_CurrencyModule.AddVolts`）、`UpdateStatistics`（統計）、`CheckAchievement`（実績）はカスタム曲でもそのまま動きます。`UnlockAll` がオンなら `GetVolts` が 999,999 に固定されボルト影響は体感できず、実績はゴールドバーグエミュレータのためオフラインに留まります。リザルト画面 (`ResultClear`/`ResultFail`) は別シーンですが `SaveGuardLogic.ShouldPreservePlaySession` がリザルトシーンまでセッションを維持するため、将来遮断が必要になったら `INNER_CurrencyModule.AddVolts`/`ResultViewer.UpdateStatistics` Prefix をカスタムプレイ判定と紐付ければ対応できます。

## パッチ対象の解決 & フック状態の要約 (`HookHealth`)

すべての `[HarmonyPatch]` クラスは対象メソッドを `Prepare()` で探し、機能別の適用数を `HookHealth` に報告します
([`PatchTargetSupport.PrepareTargets`](../STARGAZER%20custom%20chart/src/Hooks/Support/Common/PatchTargetSupport.cs)、
[`HookHealth.cs`](../STARGAZER%20custom%20chart/src/Core/HookHealth.cs))。

```csharp
private static readonly List<MethodBase> Targets = new List<MethodBase>();
private static bool Prepare() => PrepareTargets(Targets, specs, "FeatureName");
private static IEnumerable<MethodBase> TargetMethods() => Targets;
```

- **段階分離 (`HookPhase`)**: 共用ディスパッチャ (`InvocationPatches.cs`) は `InvocationPrefixPatches` と `InvocationPostfixPatches` に分かれ、各対象に本当に必要な側（Prefix または Postfix）1 つだけを付けます。ハンドラーのない空の反対側トランポリンと `object[]` ボクシングコストをなくすためです。
- **論理名ディスパッチ**: `PrepareTargets` が実際にパッチされた `MethodBase` → `PatchSpec.LogicalName` を登録し、`HookPrefix`/`HookPostfix` はランタイムメソッド名ではなく論理名で `HookKind` を決めます。よって代替名 (`WithAlternates`、例: `FetchJacektImage` → `FetchJacketImage`) やラムダ代替解決で結ばれたメソッドも元のハンドラーへ正確にルーティングされます。
- **安全なスキップ**: 対象が 1 つも見つからない場合、`Prepare()` が `false` を返して**そのクラスだけ**をスキップします。`TargetMethods()` が空リストを返すと Harmony が `"Undefined target method"` 例外を投げて `PatchAll` 全体が止まるため、絶対に空リストを返してはいけません。
- **状態要約およびアップデート検知**: すべてのパッチ（遅延パッチ含む）の試行完了後、`HookHealth.LogSummary()` が `[Health]` ブロックで全機能の `(適用数 / 期待数)` を 1 回出力し、`GameAssembly.dll`・`global-metadata.dat` のサイズ・更新日時 (`savecustomkey/.game-fingerprint`、v2 形式 `v2|ga=…|meta=…`) が前回実行と違えば変わったファイル名とともにゲームアップデート警告と確認手順を案内します。比較規則は純粋ロジック `GameVersionLogic`（単体テスト対象）にあり、v1 指紋 (`サイズ:Ticks`) と `meta=none`（ファイル未検出）は誤警告を防ぐため GameAssembly 部分のみ比較し、`ga=none` なら初回実行 (`FirstRun`) として扱います。
- **Steam ビルド確認**: `steamapps/appmanifest_3446490.acf` の `buildid` が `GameVersionLogic.PinnedSteamBuildId` と異なる場合、アップデート待機中（`TargetBuildID` が `0`/空でなく `buildid` と異なるか、`StateFlags` に `SteamStateFlagUpdatePendingMask` (`2 | 256 | 512 | 1024 | 1048576 | 2097152 | 4194304`) ビットあり — `StateFlags` は uint32 なので `long` でパース）である場合、`AutoUpdateBehavior≠1` かつ読み取り専用でもない場合にそれぞれ警告します（ACF がなければ Steam 外の保存コピーとみなして静かに通過）。
- **主要機能エスカレーション**: `HookHealth.CriticalFeatures`（現在 `기록 보호(SaveGuard)`、`공용 훅(Prefix)`）が失敗/一部であるか、`OnLateInitializeMelon` 後も一度も報告されない場合（`PatchAll` 中断の疑い）は `[Health][CRITICAL]` Error ログを別途出力します。
- **ディスパッチャ表自己検査**: 起動時に `ValidateInvocationHookTable` が `InvocationPatchSpecs` ↔ `HookKindsByLogicalName` ↔ `PrefixHookKinds`（段階）↔ `FocusedHarmonyInvocationMethods` の食い違いを `PatchResolutionLogic.FindDispatchTableMismatches` で検出し `[HookPatch][table]` Error で通知します（フックは掛かったのにハンドラーが `HookKind.None` に落ちるサイレント故障の防止）。

## その他実測メモ

- `INNER_TrackData._metaData` はフィールドではなく **auto-property** です。フィールド検索を先にすると失敗します。
- `SoundPlayer` の実際の名前空間は `Il2CppStarlike.Sound` です。`Il2CppStargazer.Starlike` という名前空間は存在しません。
- IL2CPP は参照型ジェネリックメソッドのネイティブ実装を共有し得ます。`Action<List<ITrackData>>.Invoke` に掛けたパッチが `Action<AudioClip>.Invoke` 呼出にも掛かって誤ったログが出た事例があります。引数型を確認するガードが必要です。
