[한국어](../docs/REFERENCE_DECOMPILED.md) · [English](../docs-en/REFERENCE_DECOMPILED.md) · [日本語](REFERENCE_DECOMPILED.md) · [简体中文](../docs-zh-CN/REFERENCE_DECOMPILED.md)

> このドキュメントは韓国語版の翻訳です。

# 逆コンパイル資料 — ゲームアセンブリ API シグネチャ

リポジトリルートの `decompiled/` フォルダは、STARGAZER (Sixtar Gate: STARGAZER) の IL2CPP インテロプアセンブリを ILSpy で逆コンパイルしたあとメソッド本体を取り除き、**型/メンバーシグネチャだけを残した読み取り専用リファレンス資料**です。

ビルド対象ではなく、**フォルダ全体が `.gitignore` に登録されています。** リポジトリにはこのドキュメントだけが入り、`decompiled/` 内には以下の再生成手順で作った成果物だけを配置します。（ローカルに `decompiled/Directory.Build.props` がある場合は `<EnableDefaultItems>false</EnableDefaultItems>` により MSBuild が逆コンパイル済み `.cs` ファイルをビルド対象と誤認するのを防ぎます。）

## フォルダ構成

| フォルダ | 元 DLL | 内容 |
| --- | --- | --- |
| `Il2CppMikazuki/` | `Il2CppMikazuki.dll` | 譜面データ構造本体 — `Area`, `Note`, `Layer`, `Lane`, `BeatInfo`, `Pattern`, `MikazukiSerializer` |
| `Il2CppMikazuki.Player/` | `Il2CppMikazuki.Player.dll` | 譜面再生/判定側の型 |
| `Assembly-CSharp/` | `Assembly-CSharp.dll` | ゲーム本体 (422 型) |
| `Assembly-CSharp-firstpass/` | `Assembly-CSharp-firstpass.dll` | サードパーティ/プラグイン |
| `.raw/` | — | ILSpy 生出力。本体が必要なときだけ見ればよく、下記の理由から見る機会はほとんどない |

元の場所: `H:\steam\steamapps\common\Sixtar Gate STARGAZER\MelonLoader\Il2CppAssemblies\`

## なぜ本体を消したのか

これらの DLL は MelonLoader の Il2CppInterop が生成した**プロキシ（インテロプ）アセンブリ**であるため、メソッド本体はすべて `IL2CPP.il2cpp_runtime_invoke` でネイティブへ渡すだけの同一スタブです。
ゲームロジックは 1 行も入っていないため読む価値がありません (8.2MB → 0.7MB)。

- **正確なもの**: 型名、継承関係、フィールド/プロパティ/メソッドシグネチャ、コンストラクタオーバーロード、enum 値、デフォルト引数、ジェネリック制約、`[OriginalName]` 属性
- **ないもの**: 実際の実装。「このメソッドが内部で何をしているか」はランタイムプローブ (`src/Probes/`) やネイティブ逆アセンブルで確認する必要がある

シグネチャだけを見て意味を断定してはいけません。フィールド名から役割を推測して外した事例があります
(`StargazerNote.posRef` — [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#速度カオス--進行方向は直接測る))。

### シグネチャ抽出時に除去されるもの

ノイズなので全部捨てます。必要なら `.raw/` で確認してください。

- `NativeFieldInfoPtr_*` / `NativeMethodInfoPtr_*` 静的フィールド
- 静的コンストラクタ、`Type(IntPtr pointer)` インテロプコンストラクタ、`: base(...)` / `: this(...)` 初期化呼び出し
- ジェネリックメソッドごとに生成される `MethodInfoStoreGeneric_*` ネストクラス
- `[CallerCount]`, `[CachedScanResults]`, `[HideFromIl2Cpp]`, `[ObfuscatedName]` 属性
- 全メンバーに付く `unsafe` キーワード

> `.raw/` にはアクセス修飾子がネイティブメソッドポインタ名に残っています
> (`NativeMethodInfoPtr_Positioning_Protected_Void_Single_0` → `protected void Positioning(float)`)。
> リフレクションの `BindingFlags` を決めるときに役立ちます。

## 再生成方法

ILSpy CLI と Python が必要です。

```bash
dotnet tool install -g ilspycmd
```

```bash
powershell -ExecutionPolicy Bypass -File "scripts/decompile.ps1"
```

逆コンパイル (`scripts/decompile.ps1`) → シグネチャ抽出 (`scripts/strip_bodies.py`) の順に実行されます。
`.raw/` だけがある状態で抽出だけやり直すには:

```bash
python scripts/strip_bodies.py "decompiled/.raw/Il2CppMikazuki" "decompiled/Il2CppMikazuki"
```
