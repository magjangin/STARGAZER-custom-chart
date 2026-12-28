[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# 🌟 STARGAZER Custom Chart (Sixtar Gate: STARGAZER カスタム譜面 MOD)

> **Sixtar Gate: STARGAZER** 向けの、MelonLoader ベースのランタイムフックおよびカスタム譜面対応 MOD です。
>
> このゲームはカスタム譜面を**公式にはサポートしていません。** エディタも Steam ワークショップもありません。
> そのため、この MOD は公式トラックを複製し、ランタイムに譜面を差し替える方式で動作します。

⚠️ **重要なお知らせ**: 本プロジェクトは現在**活発に開発・実験中 (Work In Progress)** のプロジェクトです。実装の状態やゲームのパッチに応じて、ロジックが継続的に更新・変更される可能性があります。

本プロジェクトは、ゲームプレイエンジンの動作を詳細に分析し、カスタムトラックのメタデータと UI 要素をオーバーライドし、安定したオートプレイおよび判定分析ツールを提供するための MOD 制作ソリューションです。

---

## ✨ 主な機能 (Key Features)

### 🎵 カスタム楽曲の追加 (Custom Albums)
* ゲームフォルダの `hwa/` 以下のフォルダ 1 つが楽曲 1 曲になります。公式楽曲「Starting Point」をフォルダの数だけ複製し、楽曲リストの先頭に挿入します。
* タイトル・アーティスト (`info.txt`、なければ BMS ヘッダーの `#TITLE`/`#ARTIST`)、ジャケット (`.png`/`.jpg`/`.jpeg`)、音源・プレビュー (`.ogg`/`.mp3`/`.wav`) をフォルダの内容に置き換えます。難易度の数値は画面表示だけを変更します。
* 音源の形式は拡張子ではなくファイルの内容で判別します。ゲームが再生できない **Ogg Opus・FLAC** は、起動時に `[Album]` 警告と変換方法 (`ffmpeg … -c:a libvorbis`) をログに残し、代わりに公式の音源を再生します。拡張子だけを `.mp3`/`.ogg` に変えた **AAC/M4A** は再生を試みますが、音が出ない可能性があるという警告と変換方法をあわせてログに残します。

### 🎼 BMS 譜面の注入 (BMS Chart Injection)
* カスタム楽曲をプレイすると、パターンが読み込まれた直後に譜面全体をフォルダの `.bms` の内容に置き換えます。
* `cosmic.bms`、`stellar.bms`、`void.bms` (または `*_cosmic.bms` など) を置くと難易度ごとに異なる譜面を使え、なければ既定の `.bms` にフォールバックします。`.bme`/`.bml` 拡張子の譜面も同じ規則で認識します (同じ役割なら `.bms` を優先)。
* BMS の 1 小節をゲームの `Area` 1 つに、小節内の位置を `BeatInfo` の分数にそのまま移し替えます。(小節ごとの BPM 変化 (チャンネル 03/08)、小節長の変更 (チャンネル 02)、標準のロングノーツ (`#LNOBJ`/チャンネル 51~59・61~69)、7K/2P のレーンマッピングに対応)
* `#RANDOM`/`#IF`・`#SWITCH` の分岐がある BMS は 1 番の分岐（`#SETRANDOM n`・`#SETSWITCH n` なら n 番）だけを読みます。毎回同じ譜面になります。

### 🎯 オールパーフェクト判定モード (All-Perfect Mode)
* キー入力時、タイミングの誤差に関係なく必ず最高判定の BLUE (BLUESTAR) に誘導し、結果/スコア/コンボに 100% 反映して演出も固定します。
* `JudgementExtension.FromTimeDiffernce`、`JudgementExtension.TryJudgeHead`、`TravelPlayer.INNER_Result.BufferProcess`、`JudgementWidget.Watch` の 4 重のランタイムパッチを適用します。
* `savecustomkey/config.txt` の `AllPerfect` オプション (既定値 `false`) でオン/オフでき、`AllPerfectCustomOnly` (既定値 `true`) でカスタム楽曲でのみ動作するよう制限します。(`AllPerfectCustomOnly=false` にして公式楽曲で有効にした場合は、公式記録の汚染を防ぐため保存がブロックされます。)

### 🔓 全曲解禁と VOLT 制限の解除 (Unlock All)
* オフラインで永続的に保存された環境でも、VOLT/DLC/アドベンチャーのロックなしで、すべての公式収録曲をすぐにプレイできます。
* `savecustomkey/config.txt` の `UnlockAll` オプション (`true`/`false`、既定値 `true`) で制御し、オフにするとパッチ自体を適用しません。

### 💾 記録の保護 (Save Guard)
* カスタム楽曲は Starting Point の複製なので TrackID が同じです。そのまま保存すると公式の Starting Point の記録を上書きしてしまうため、カスタム楽曲の記録の保存をブロックします。
* ゲームアップデートなどで結果の引数からトラックの抽出に失敗した場合や、抽出したトラックがカスタムトラックとして識別されない場合でも、カスタム楽曲のプレイ中であれば防御的に保存をブロックします。
* 保存モジュールのクラス名が変わっても、ゲーム全体で同じシグネチャの保存メソッドが 1 つだけであれば、自動的に見つけてフックします (型名変更へのフォールバック)。
* 結果画面での VOLT 報酬・統計・実績の集計はブロックしません (VOLT は全曲解禁時に 999,999 で固定、実績はオフライン)。

### ⚙️ 設定 (`savecustomkey/config.txt`)
* オートプレイ (`autoplay`)、オールパーフェクトモード (`AllPerfect`)、全曲解禁 (`UnlockAll`)、ノーツ演出 (揺れ、落下速度のカオス) をオン/オフできます。
* ノーツ演出は描画される位置だけを変え、判定・スコアには影響しません。設定でオフになっている機能 (`AllPerfect`、`UnlockAll`、`NoteMotion`) はランタイムフック自体を適用しないため、オーバーヘッドは 0 です。

### 🛡️ アップデート耐性とフック状態の要約 (`[Health]`)
* **二重経路での譜面注入**: 1 次のコンパイラ生成ラムダ (`_Load_b__5_0`) のシグネチャ探索が失敗しても、2 次の `INNER_PatternLoader.onCompleted` 二重ラッパー (Dual-Wrapper) がパターンを横取りし、ネイティブポインタを基準にした重複ガードで 2 回の注入を防ぎます。
* **型/名前のフォールバック解決**: メソッドの代替名 (`WithAlternates`)、短い型名のフォールバック (`ResolveGameType`)、メンバーの型に基づく唯一候補のフォールバック (`TryGetMemberByType`、コレクションコンテナの変更への対応を含む)、UI セッターの代替名探索を備えています。
* **フック状態の要約とバイナリ指紋の検出**: 起動時に `[Health]` ブロックですべての機能の `(適用数 / 期待数)` を一目で分かるように要約し、`GameAssembly.dll` + `global-metadata.dat` の指紋 (`savecustomkey/.game-fingerprint`) が変わるとゲームアップデートの警告を出力します。Steam ACF の `buildid` が固定ビルド (`21205351`) と異なる場合や、自動アップデートがブロックされていない場合もあわせて警告し、記録の保護 (SaveGuard) がフックされていない場合は `[Health][CRITICAL]` エラーとして別途通知します。楽曲リストに実際に入ったカスタム楽曲の数も `커스텀 곡 주입 (n/전체)` (カスタム楽曲の注入 (n/全体)) としてあわせて表示されます。

### ⏱️ ログのスロットリング (Log Throttling)
* 頻繁に呼ばれるフックポイントのログが溜まらないよう、同じメソッドの呼び出しログは 1 秒あたり最大 3 行までしか残さず (`InvocationLogMaxPerWindow`)、音源・ジャケットの提供や代替解決の警告はキーごとに 1 回 (`LogOnce`) だけ記録します。選曲カーソルの移動のたびに呼ばれるフックで同じ例外が繰り返される場合は、1・10・100…回目だけを残します。

---

## 📂 プロジェクト構成 (Directory Structure)

```text
STARGAZER custom chart/
├── STARGAZER custom chart.slnx          # Visual Studio ソリューションファイル
├── .gitignore                           # ビルド成果物、VS 設定、decompiled/·il2cpp_dump/·slices/ を除外
├── AGENTS.md / CLAUDE.md                # エージェント向け引き継ぎおよびアーキテクチャ・Dead Ends ガイド
├── README.md                            # 本ドキュメント
├── build.bat                            # MOD のビルドと Mods フォルダへの配置スクリプト
├── tools/
│   ├── bodycheck/                       # ゲーム DLL なしで MOD 本体を net6 でコンパイル検査 (CI、独立プロジェクト)
│   └── release.ps1                      # リリース: バージョン確認・ビルド・テスト・DLL パッケージング・タグ・GitHub リリース
├── scripts/
│   ├── dump_il2cpp.ps1                  # Il2CppDumper の自動実行
│   ├── decompile.ps1                    # ゲームアセンブリを decompiled/ に逆コンパイル
│   ├── strip_bodies.py                  # 逆コンパイル結果からシグネチャだけを抽出 (decompile.ps1 が呼び出す)
│   ├── check_text_hygiene.py            # ソース・ドキュメントの UTF-8/制御文字の検査 (CI・release.ps1)
│   ├── disasm.ps1                       # 特定のクラス/メソッドのシンボル注釈付きアセンブリダンプ
│   └── slice.ps1                        # PE 断片の抽出 (静的解析用)
├── docs/                                # ドキュメント (一覧と分類は docs/README.md)
├── STARGAZER custom chart.Tests/        # ゲーム DLL 不要の xUnit 単体テスト (net8.0)
└── STARGAZER custom chart/
    ├── STARGAZER custom chart.csproj    # C# プロジェクトファイル (ビルド後にゲームの Mods フォルダへ自動コピー)
    ├── Properties/                      # アセンブリ情報
    └── src/                             # ソースコード
        ├── Core/                        # MOD のエントリポイント (ModEntry.cs)、フック状態の要約・アップデート検出 (HookHealth.cs)、バージョン判定の純粋ロジック (GameVersionLogic.cs)
        ├── Custom/                      # hwa アルバムのスキャン、info.txt / config.txt の多言語パーサー
        ├── Bms/                         # BMS パーサー (ファイルのタイムスタンプキャッシュを含む)
        ├── Hooks/
        │   ├── Patches/                 # Harmony パッチクラス (Prefix/Postfix 段階に分離した共通フック、判定、ノーツ演出、解禁、記録の保護)
        │   └── Support/                 # パッチから呼ばれる処理 (トラックの注入・複製、ジャケット・音源、難易度表示、ノーツ演出、リフレクション/ターゲット解決)
        └── Probes/                      # FocusedTrackViewer ホワイトリストフックおよび BMS 譜面の注入 (Probes/Notes)
```

---

## 🛠️ 開発・ビルド環境 (Development Environment)

* **言語およびフレームワーク**: C# / .NET 6.0 (MOD 本体) · .NET 8.0 (単体テスト・`bodycheck`)
* **MOD 制作ツール**: MelonLoader, HarmonyLib
* **ターゲットプラットフォーム**: PC Steam (Sixtar Gate: STARGAZER, IL2CPP)

### 💻 ビルドと配置の方法
1. Visual Studio で `STARGAZER custom chart.slnx` ソリューションを開くか、ルートの `build.bat` を実行します。(`tools/bodycheck` は独立プロジェクトのため、必要に応じて別途ビルド/実行します。)
2. ビルド後、`STARGAZER custom chart.csproj` の配置ターゲットがゲームディレクトリ内の `Mods/` フォルダに DLL を自動でコピーします。
3. ゲームに依存しない単体テストは `dotnet test "STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj"` で実行できます。
4. ゲーム DLL なしで MOD 本体が net6.0 でコンパイルできるかは `dotnet run --project tools/bodycheck -c Release` で確認します (CI でも実行されます)。
5. リリースは、ゲームがインストールされた PC で `.\tools\release.ps1` (検証 + `dist\STARGAZER custom chart.dll`) → `.\tools\release.ps1 -Publish` (タグ・GitHub リリース) の順に行います。バージョンは csproj の `<Version>`、`Properties/AssemblyInfo.cs`、`CHANGELOG.md` の `## [버전]` (バージョン) の 3 か所を一緒に上げます。Mods フォルダへのコピーを省略するには `-p:SkipDeploy=true` を指定します。

ビルドには、ゲームフォルダの `MelonLoader/Il2CppAssemblies/` (MelonLoader がゲーム実行時に生成するインターオプ DLL) が必要です。
このフォルダがない場合は、MelonLoader を入れた状態でゲームを一度起動してからビルドしてください。

---

## 📝 ドキュメント (Docs)

ドキュメントの全一覧と分類基準は **[docs-ja/README.md](docs-ja/README.md)** を参照してください。

よく参照されるドキュメント:
* [カスタム楽曲の作り方ガイド](docs-ja/GUIDE_CUSTOM_ALBUM.md) — `hwa` フォルダの構成、`info.txt`、`config.txt`
* [BMS 変換規則](docs-ja/REFERENCE_BMS_CONVERSION.md) — チャンネル・レーンのマッピング、分数のマッピング、ロングノーツ
* [カスタムトラックのパイプライン](docs-ja/REFERENCE_CUSTOM_TRACK_PIPELINE.md) — どのフックが何をするか
* [オールパーフェクト判定システム](docs-ja/REFERENCE_ALL_PERFECT.md) — 4 重のフックによって必ず最高判定に誘導する仕組み
* [変更履歴 (CHANGELOG)](CHANGELOG.md) — リファクタリング・改善・テストの記録 (過去の日誌は `docs/archive/`)

---

## 👥 開発者および貢献者 (Credits)

| 名前 | 役割 |
| --- | --- |
| **화영왕** ([@magjangin](https://github.com/magjangin)) | 企画 · 開発 · 実機検証 |
| **Claude** (Anthropic) | コード作成およびゲーム内部の分析補助 |
| **Antigravity** (Google) | コード作成およびゲーム内部の分析補助 |

ゲームアセンブリの分析には [ILSpy](https://github.com/icsharpcode/ILSpy) を、ランタイムフックには
[MelonLoader](https://github.com/LavaGang/MelonLoader) と [HarmonyLib](https://github.com/pardeike/Harmony) を使用しています。

この MOD はゲームファイルや音源を一切再配布しません。カスタム楽曲の譜面・音源・ジャケットはユーザー自身が用意します。
