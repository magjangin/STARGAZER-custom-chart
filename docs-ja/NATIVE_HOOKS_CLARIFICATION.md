[한국어](../docs/NATIVE_HOOKS_CLARIFICATION.md) · [English](../docs-en/NATIVE_HOOKS_CLARIFICATION.md) · [日本語](NATIVE_HOOKS_CLARIFICATION.md) · [简体中文](../docs-zh-CN/NATIVE_HOOKS_CLARIFICATION.md)

> このドキュメントは韓国語版の翻訳です。

# ネイティブフック（誤解防止）— 明確な案内

要約: 本リポジトリは従来型のネイティブフック（P/Invoke、WinAPI、インラインパッチ、MinHook/Detours 等）を含まず、使用もしていません。以下はリポジトリの精査結果に基づいて作成した説明です。

- 核となる一文: 「本リポは Harmony + Reflection ベースのランタイムパッチ（IL2CPP 対象）を使用しており、ネイティブ（P/Invoke/WinAPI）フック実装はありません。」

なぜ誤解が生じるのか？
- 一部のコードに `Pointer`、`IntPtr`、`DescribePointer`、あるいは `Pointer` コンストラクタ呼び出しに見える箇所があります。これは Unity IL2CPP の「ラッパーオブジェクト」(managed wrapper) が内部のネイティブハンドル（ポインタ）を公開するパターンのためであり、直接の P/Invoke やネイティブメモリパッチを意味するものではありません。
- コード中に `"injected"` や `"inject"` といった語が使われることがあります。これはコレクションへトラックデータを「注入 (insert)」するロジックを指し、プロセスインジェクション／ネイティブフックとは無関係です。

リポ内でネイティブフックと誤解されやすいファイル（例）
- `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` — `Pointer`/`IntPtr` アクセス
- `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` — Il2Cpp オブジェクト複製および `Pointer` 比較
- `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` — `IntPtr` コンストラクタ試行およびコレクション注入
- `src/Hooks/Support/Sound/CustomBgmSupport.cs` — `AudioClip` のポインタ記述および Unity ネイティブハンドル参照
- `src/Hooks/Support/Common/HookInvocationSupport.cs` — `onCompleted` 二重ラッパーにおけるローダー／デリゲート `Pointer` 比較（`PlaySFX` 診断用 `SoundHookSupport.cs` は 2026-11-14 削除）
- `src/Hooks/Support/Play/NoteMotionSupport.cs` — `Il2CppObjectBase.Pointer` をノーツ別状態キーとして使用

簡潔な技術的訂正
- 「`Pointer`/`IntPtr` の使用」= ネイティブフックではない: IL2CPP ラッパーがネイティブハンドルを保持・表示するために `IntPtr` を提供することがあります。これにはネイティブメモリパッチも P/Invoke 宣言も含まれません。
- 「Hook」という用語: 本リポジトリにおける「hook」とは Harmony を通じたメソッド前後パッチ（マネージドメソッドの PRE/POST フック）を意味します。ネイティブバイトパッチ（インラインフック）とは別カテゴリーです。

推奨される注意事項（ドキュメント用短縮案内）
- 本リポジトリを精査・拡張する際は、まず `DllImport`、`extern`、`SetWindowsHookEx`、`MinHook`、`Detours` などの有無を確認してください。現在のリポには該当するネイティブフック実装はありません。
- ネイティブフックが本当に必要になった場合は、独立したネイティブモジュール（明確な ABI、バージョン管理、テストマトリクス）を設計し、事前にチーム合意およびユーザーへの告知（アンチチートへの影響等）を行ってください。
