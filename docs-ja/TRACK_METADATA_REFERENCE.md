[한국어](../docs/TRACK_METADATA_REFERENCE.md) · [English](../docs-en/TRACK_METADATA_REFERENCE.md) · [日本語](TRACK_METADATA_REFERENCE.md) · [简体中文](../docs-zh-CN/TRACK_METADATA_REFERENCE.md)

> このドキュメントは韓国語版の翻訳です。

# Il2CppStargazer Track Metadata Reference

このドキュメントは `Sixtar Gate STARGAZER` ゲーム内のトラックメタデータ構造およびデバッグ解析ログの参照ガイドです。

---

## 1. 収集された実デバッグログ (Reference Log)

以下のログは、選曲画面で `startingpoint`（オリジナルおよび複製注入分）トラックの内部データへアクセスした際に検知・パースされた実際のランタイムダンプログです。

> このログを出力した `[Accessor]` / `[TrackMetaDump]` フック（表示名ゲッターのフック）は現在のコードにはありません。
> 現在は表示名をゲッターで変えず、複製本のメタデータへ直接書き込みます。メンバー構造を示す過去の記録としてのみご覧ください。

```log
[22:17:29.411] [STARGAZER custom chart] [Accessor][TrackDisplayName] trackId=startingpoint result=Starting Point
[22:17:29.412] [STARGAZER custom chart] [TrackMetaDump] caller=Accessor.TrackDisplayNamePostfix metaType=Il2CppStargazer.TrackLoader+INNER_TrackMetaData id=startingpoint display=Starting Point displayEN=? bundle=<none> episode=<none>
[22:17:29.417] [STARGAZER custom chart] [TrackMetaDump] members (20): P:trackid(W)=startingpoint, P:displayName(W)=Starting Point, P:displayNameEN(W)=<null>, P:order(W)=20241015, P:composer(W)=LucaProject, P:licenseCopy(W)=<null>, P:artistInfos(W)=Il2CppSystem.Collections.Generic.Dictionary`2[System.String,System.String], P:category(W)=Original, P:bgaOFfset(W)=0, P:bgaExist(W)=True, P:lockType(W)=<null>, P:unlockValue(W)=<null>, P:levelString(W)=Il2CppSystem.Collections.Generic.Dictionary`2[Il2CppStargazer.Travel.ELevels,System.String], P:_extraLevels(W)=Il2CppSystem.Collections.Generic.List`1[Il2CppStargazer.TrackLoader+INNER_ExtraLevelData], P:ExtraLevelList(R)=Il2CppSystem.Collections.Generic.List`1[System.String], P:ObjectClass(R)=2217587472464, P:Pointer(R)=2226826956288, P:WasCollected(R)=False, F:isWrapped(RW)=False, F:pooledPtr(RW)=2226826956288
```

---

## 2. `INNER_TrackMetaData` メンバー分析 (Member Specifications)

`INNER_TrackMetaData` クラス（`Il2CppSystem.Object` 継承）が保持するランタイムプロパティ (`P:`) およびフィールド (`F:`) の一覧分析です。
*(W = 書き込み可、R = 読み取り専用、RW = 読み書き可)*
型は `decompiled/Assembly-CSharp/Il2CppStargazer/TrackLoader.cs` のシグネチャ基準です。

| メンバー名 | 型 / 特徴 | ランタイム実測例値 | 用途および説明 |
| :--- | :--- | :--- | :--- |
| **`P:trackid`** (W) | `System.String` | `"startingpoint"` | 曲を識別する固有 ID（英小文字） |
| **`P:displayName`** (W) | `System.String` | `"Starting Point"` | ゲーム内で表示される基本曲名 |
| **`P:displayNameEN`** (W) | `System.String` | `<null>` | 英語モードで表示される曲名 |
| **`P:composer`** (W) | `System.String` | `"LucaProject"` | 作曲家名 |
| **`P:artistInfos`** (W) | `Il2CppSystem.Collections...` | `Dictionary<string, string>` | 言語コード (`KR`, `EN`, `JP`, `CN`, `TW`) 別アーティスト表示辞書 |
| **`P:category`** (W) | `System.String` | `"Original"` | 曲カテゴリ（例: Original、Licensing 等） |
| **`P:order`** (W) | `System.Int32` | `20241015` | 並び順値（主にリリース日形式） |
| **`P:bgaOFfset`** (W) | `System.Single` | `0` | バックグラウンドアニメーション (BGA) のオフセット時間同期調整用 |
| **`P:bgaExist`** (W) | `System.Boolean` | `True` | BGA 映像の有無 |
| **`P:licenseCopy`** (W) | `System.String` | `<null>` | ライセンス表記文言 |
| **`P:lockType`** (W) | `System.String` | `<null>` | 解禁タイプ制御プロパティ |
| **`P:unlockValue`** (W) | `System.String` | `<null>` | 解禁に必要な要求条件値 |
| **`P:levelString`** (W) | `Il2CppSystem.Collections...` | `Dictionary<ELevels, string>` | 難易度等級表記情報 |
| **`P:_extraLevels`** (W) | `Il2CppSystem.Collections...` | `List<INNER_ExtraLevelData>` | 追加特殊パターン難易度データ |
| **`P:ExtraLevelList`** (R) | `Il2CppSystem.Collections...` | `List<string>` | 読み取り専用エクストラレベルリスト |
| **`P:Pointer`** (R) | `System.IntPtr` | `2226826956288` | メモリ内 IL2CPP オブジェクト実アドレスポインタ |
| **`F:pooledPtr`** (RW) | `System.IntPtr` | `2226826956288` | プールされたメモリポインタ |
| **`F:isWrapped`** (RW) | `System.Boolean` | `False` | ラップ有無フラグ |

---

## 3. カスタム曲制作およびメタデータ注入時のヒント

* **ポインタは識別用**:
  `Pointer` は IL2CPP ラッパーが指すネイティブオブジェクトのアドレスです。本 MOD はメモリを直接書き換えず、注入した複製トラックを公式トラックと区別するため (`Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)>`) にのみ使用します
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#カスタムトラックの識別--オブジェクト同一性))。
* **辞書構造フィールド (`artistInfos` 独立複製)**:
  `artistInfos` は `Il2CppSystem.Collections.Generic.Dictionary<string, string>` であるため、複製時にシャローコピーをそのまま使うと公式 `"Starting Point"` 辞書が上書きされます。現在のコード（`TrackSelectorCloningSupport`・`TrackSelectorReflectionSupport`、v1.2.9~v1.2.10）は新しい `Il2CppSystem.Collections.Generic.Dictionary<string, string>` を生成して元からあった全言語キーおよび `KR`/`EN`/`JP`/`CN`/`TW` キーにカスタムアーティストを入れ（v1.2.31 からは元の他言語キーも上書き — アップデートで言語キーが増えても公式アーティストが漏れない）、置き換えに失敗しても既存辞書をその場で改変しません。
* **`levelString` は変えてはいけません**:
  値を変えると曲突入後のローディングで停止します（2026-08-08 実測）。難易度は UI 表示のみ上書きします
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#難易度表示))。
