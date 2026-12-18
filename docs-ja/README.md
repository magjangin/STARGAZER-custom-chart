[한국어](../docs/README.md) · [English](../docs-en/README.md) · [日本語](README.md) · [简体中文](../docs-zh-CN/README.md)

> このドキュメントは韓国語版の翻訳です。

# ドキュメントインデックス

このフォルダのドキュメントは性質によって 3 種類に分かれます。

| 接頭辞 | 性質 | 更新方針 |
| --- | --- | --- |
| `GUIDE_` | ユーザー向けの使い方。MOD を使う人が読む。 | 機能が変わったら更新 |
| `REFERENCE_`, `*_REFERENCE` | 継続的に参照する事実の整理（構造 / 規則 / API）。 | 事実が変わったら更新 |
| `WORKLOG_` | 特定日の実測・検証記録。結論に至った根拠を残す。 | 追記のみで修正しない |

`WORKLOG` は**その日の判断根拠を保存することが目的**であるため、あとから結論が変わっても修正しません。
代わりに最新の状態は `GUIDE`/`REFERENCE` に反映し、覆った結論があればそちらに明記します。

---

## ユーザーガイド

- [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md) — カスタム曲（アルバム）の作り方：`hwa` フォルダ構成、`info.txt`、`savecustomkey/config.txt` 設定

## リファレンスドキュメント

- [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) — BMS ファイルをゲーム譜面へ変換する規則（チャンネル・レーンマッピング、分数マッピング、ロングノーツ、拡張サウンド ID）
- [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md) — カスタムトラックが曲リストに載って再生されるまで、どのフックが何をするか
- [REFERENCE_ALL_PERFECT.md](REFERENCE_ALL_PERFECT.md) — オールパーフェクト (All-Perfect) 判定システム構造および 4 重フック（時間差誤差除去、ヘッド判定、結果バッファ集計、UI 演出）
- [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) — `decompiled/` フォルダとは何か、何が正確で何がないか、再生成方法
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) — トラックメタデータ構造
- [CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md) — IL2CPP キャスト/ラッパーコードがなぜ必要か
- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) — 本リポジトリはネイティブフックを使用しないという説明

## エージェント引き継ぎ (`docs/handover/`)

- [AGENTS.md](../AGENTS.md) — プロジェクトハブ（対象ビルド、不変ルール、ビルドコマンド、詳細ドキュメントへのルーティング）
- [game-environment.md](../docs/handover/game-environment.md) — 対象ゲームバージョン、Steam ACF/Goldberg 保存環境、IL2CPP ランタイムバックエンド・静的解析資産
- [hooking-targets.md](../docs/handover/hooking-targets.md) — 12 段階の主要フック対象クラス・メソッド・パッチ種別マッピング表
- [rationale.md](../docs/handover/rationale.md) — コア設計意図、Save Guard、二重ラッパー、キャッシュ・多言語設計
- [dead-ends.md](../docs/handover/dead-ends.md) — 失敗したアプローチ (Dead Ends 1~26) の記録
- [build-and-deploy.md](../docs/handover/build-and-deploy.md) — ビルド・テスト・配置、ゲームアップデート対応チェックリスト、実機スモークテスト、クイックトラブルシューティングマップ
- [CHANGELOG.md](../CHANGELOG.md) — バージョン別変更履歴

## 作業日誌 (`docs/archive/`)

| 日付 | ドキュメント | トピック |
| --- | --- | --- |
| 2026-05-07 | [TODAY_WORK_2026-05-07](../docs/archive/TODAY_WORK_2026-05-07.md) | ポインタドキュメント。内容は 2026-05-08 WORKLOG_01/02 へ移行 |
| 2026-05-08 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-08.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-08.md) | 安定化・フック / ノーツ構造 |
| 2026-05-09 | [TODAY_WORK_2026-05-09](../docs/archive/TODAY_WORK_2026-05-09.md) | ポインタドキュメント。内容は下記 2026-05-09 WORKLOG_01/02 |
| 2026-05-09 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-09.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-09.md) | 運用基準の整理 |
| 2026-07-09 | [WORKLOG_03](../docs/archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md) | Area 構造確定、BMS 注入可能性の検証 |
| 2026-08-08 | [WORKLOG_04](../docs/archive/WORKLOG_04_CUSTOM_TRACK_PIPELINE_2026-08-08.md) | BMS パーサー実装、アルバム構造、ジャケット/難易度表示、落とし穴 4 件 |

## 参考：逆コンパイル資料

ゲームアセンブリの型/メンバーシグネチャはリポジトリルートの `decompiled/` にあります（フォルダ全体は git に上げず、[scripts/decompile.ps1](../scripts/decompile.ps1) で再生成します）。詳細は [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) を参照してください。
メソッド本体はないため、「このメソッドが内部で何をしているか」はランタイムプローブやログで確認する必要があります。
