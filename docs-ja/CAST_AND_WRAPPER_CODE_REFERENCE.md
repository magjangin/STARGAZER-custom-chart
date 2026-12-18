[한국어](../docs/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [English](../docs-en/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [日本語](CAST_AND_WRAPPER_CODE_REFERENCE.md) · [简体中文](../docs-zh-CN/CAST_AND_WRAPPER_CODE_REFERENCE.md)

> このドキュメントは韓国語版の翻訳です。

# Cast and Wrapper Code Reference

このドキュメントは、本リポジトリ内の IL2CPP キャストおよびラッパー関連コードがどのような問題を解決するために存在しているかを説明します。

要約すると、このプロジェクトのキャストコードは一般的な C# のアップキャスト／ダウンキャストだけを意味するものではありません。Unity IL2CPP ランタイムにおいて同じネイティブオブジェクトを指すマネージドラッパー（managed wrapper）を再構築したり、IL2CPP デリゲートラッパーの `Invoke` メソッドをリフレクションで呼び出したりするための互換レイヤーです。

## 背景

STARGAZER のゲーム型の大部分は `Il2Cpp...` 名前空間配下のランタイム型です。こうしたオブジェクトは C# コード上ではマネージドオブジェクトに見えますが、内部では IL2CPP ネイティブオブジェクトを指すハンドル（`Pointer`, `m_CachedPtr`, `IntPtr`）を保持しています。

そのため次のような状況が頻繁に発生します。

- ランタイムから受け取ったオブジェクトの C# ラッパー型が、コレクションが要求する型と異なる。
- 実際には同じ IL2CPP オブジェクトなのに、現在のラッパーからは特定のフィールドやプロパティが見えない。
- ゲームコードが渡したコールバックが通常の `Action<T>` に見えるが、実際の型は IL2CPP デリゲートラッパーである。
- public API だけではトラックメタデータやコールバックシグネチャへ安定してアクセスしにくい。

このためコードでは直接参照の代わりにリフレクション、`TryCast<T>`、`IntPtr` コンストラクタ、`Invoke` メソッド探索を組み合わせています。

## 主なファイル

| ファイル | 役割 |
| :--- | :--- |
| `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` | IL2CPP 型検索、`Pointer` ベースの concrete wrapper 生成、メタデータ探索 (`GetTrackMetaDataObject`) |
| `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` | ネイティブポインタ (`IntPtr`) ベースのカスタムトラック識別 (`InjectedCustomTrackAlbums`)、コレクション `Insert` 対象型の確認およびキャスト処理 |
| `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` | トラック/メタデータ複製、IL2CPP identity 検証、ラッパー生成後の writable メンバーコピー |
| `src/Hooks/Support/Sound/CustomBgmSupport.cs` | `AudioClip` ポインタ記述、カスタム BGM/プレビューキャッシュ提供およびコールバック伝達 |
| `src/Hooks/Support/Visual/CustomJacketSupport.cs` | カスタムジャケット `Sprite` キャッシュ提供およびコールバック伝達 |
| `src/Hooks/Support/Common/HookInvocationSupport.cs` | `INNER_PatternLoader.onCompleted` 二重ラッパー (Dual-Wrapper) 設置およびローダー/デリゲート `Pointer` 比較 |
| `src/Hooks/Support/Common/ReflectionSupport.cs` | プロパティ/フィールド/getter キャッシュ照会 (`TryGetMemberValue`)、型ベース唯一メンバーフォールバック (`TryGetMemberByType`)、名前ベースセッター (`TrySetValueByNameCandidates`) |
| `src/Hooks/Support/Common/ReflectionSupport.Instantiation.cs` | IL2CPP ラッパーインスタンス生成キャッシュ (`InstantiateIl2CppObject`)、単一引数コールバック呼び出し (`TryInvokeSingleArgCallback`) |

## キャストフロー

### `CastToConcreteTrackData`

場所: `TrackSelectorReflectionSupport.cs`

`CastToConcreteTrackData(object track, Type targetType)` は `CastToType(track, targetType)` に委譲して安全に concrete wrapper へ変換します。

処理順:

1. すでに `targetType` へ代入可能であれば元のオブジェクトをそのまま返します。
2. IL2CPP の `TryCast<T>()` を優先して試し、`TryCast<T>()` メソッドが存在しない場合にのみネイティブポインタベースの `(IntPtr)` コンストラクタへフォールバックします。
3. 変換できない場合や例外が出た場合、verbose logging が有効なら警告を残して `null` を返します。

この関数はトラック一覧のダンプ、メタデータ修正、トラック複製前の concrete type 確保に使われます。

### `CastToType`

場所: `TrackSelectorCollectionSupport.cs`

`CastToType(object obj, Type targetType)` はコレクションへ値を挿入する前に、コレクションが要求する要素型にオブジェクトを合わせるヘルパーです。

処理順:

1. すでに `targetType.IsAssignableFrom(obj.GetType())` であれば元のオブジェクトをそのまま返します。
2. オブジェクトの型にジェネリック `TryCast<T>()` メソッドがあれば `MakeGenericMethod(targetType)` のうえで呼び出し、その結果をすぐ返します（`TryCast<T>()` が `null` を返した場合は互換性のない型なので `IntPtr` コンストラクタで強制ラップしません）。
3. `TryCast<T>()` メソッド自体が存在しない場合に限り `Pointer` または `m_CachedPtr` を読み取り、対象型の `IntPtr` コンストラクタでラッパーを作ります。
4. すべての変換に失敗した場合は `null` を返し、呼び出し元 (`TryInsertAtStart`) は警告ログを残して元のオブジェクトをフォールバックとして使用します。

## ラッパー生成と複製

### `CloneTrackData`

場所: `TrackSelectorCloningSupport.cs`

`CloneTrackData` は既存トラックをもとに独立したメタデータを持つ新しいトラックラッパーを作るためのフローです。

処理フロー:

1. 元のトラックを `CastToConcreteTrackData` で concrete wrapper に合わせます。
2. `_metaData`, `metaData`, `m_metaData`, `MetaData` 候補から元のメタデータを探します。
3. `CloneMetaData` でメタデータオブジェクトを複製し、シャローコピーされた `artistInfos` の代わりに新しい `Il2CppSystem.Collections.Generic.Dictionary<string, string>` を生成・接続して元の `"Starting Point"` 辞書が改変されないようにします。
4. `CreateTrackDataFromMetaData` で新しいメタデータを受け取る `INNER_TrackData` コンストラクタを呼び出します。
5. メタデータ関連メンバーを除き、元トラックの writable フィールド／プロパティを新トラックへコピーします。
6. 新トラックが元のメタデータではなく新しいメタデータを指しているか検証します。

### `CloneIl2CppObject`

`CloneIl2CppObject` は `InstantiateIl2CppObject(type)` で新しい IL2CPP ラッパーオブジェクトを作り、`CopyFieldsAndProperties` で書き込み可能なメンバーをコピーします。

コピーから除外される代表メンバー (`IsIl2CppInternalMember`):

- 基底宣言型 (`Il2CppObjectBase`, `Il2CppSystem.Object`, `System.Object`) 所属の全メンバー
- `Pointer`
- `m_CachedPtr`
- `pooledPtr`
- `isWrapped`
- `ObjectClass`
- `WasCollected`

これらの値は IL2CPP オブジェクトの内部 identity と寿命管理に関わります。元から新オブジェクトへそのままコピーすると、2 つのラッパーが同じネイティブオブジェクトのように見えたり、不正な寿命状態になったりする恐れがあります。

### `HaveSameIl2CppIdentity`

`HaveSameIl2CppIdentity(left, right)` は 2 つのオブジェクトが同じ IL2CPP identity かどうかを確認します。

まず `Pointer` または `m_CachedPtr` を比較し、ポインタを読めない場合は `ReferenceEquals` へフォールバックします。この比較は複製検証で重要です。新しいメタデータが元と同じポインタを共有していると独立した複製にならないためです。

## デリゲートラッパーと `Invoke` / 二重ラッパー (Dual-Wrapper)

### `TryInvokeSingleArgCallback`

場所: `ReflectionSupport.Instantiation.cs`（呼び出し元: `CustomBgmSupport.cs`, `CustomJacketSupport.cs`）

カスタム BGM/プレビューおよびジャケットローダーはゲームの `LoadBGMClip`, `LoadPreviewClip`, `LoadJacketSprite` に渡されたコールバックを受け取り、ローカルアセット（`AudioClip` または `Sprite`）を渡します。

コールバックオブジェクトが通常の C# `Action<T>` ではなく `Il2CppSystem.Action<T>` ラッパーであるため、次のように処理します。

1. コールバックオブジェクトのランタイム型から public instance `Invoke` メソッドを探し、参照型の単一引数であれば `CompiledMemberHelper.BuildSingleObjectArgMethod` でデリゲートをコンパイルして `CallbackInvokeCache` にキャッシュします。
2. コンパイル済み `FastInvoke` があれば配列割り当てなしで即呼び出し、なければ `invoke.Invoke(callback, new[] { arg })` へフォールバックします。
3. 見つからない場合や失敗した場合は警告ログを残します。

> **注意 (Dead End 7)**: 以前は `TrackLoader` のコールバック型 (`Il2CppSystem.Action<List<ITrackData>>.Invoke`) に直接 Harmony パッチを当てていましたが、IL2CPP が参照型ジェネリックデリゲートのネイティブ実装を共有するため、ゲーム全体の `Action<参照型>` コールバック（音声・スプライト等）にトランポリンが張り付きボトルネックと誤作動が起きました（2026-11-14 削除）。**共有ジェネリックデリゲートの `Invoke` は絶対に Harmony でパッチせず**、下のようにインスタンスフィールドのデリゲート参照を差し替えるかリフレクションでの呼び出しのみを行ってください。

### `TryWrapPatternLoaderOnCompleted`（二重ラッパー / Dual-Wrapper）

場所: `HookInvocationSupport.cs`

BMS 譜面注入の 1 次経路（コンパイラ生成ラムダ `_Load_b__5_0` Postfix）がゲームアップデートで壊れた場合に備える 2 次バックアップ経路です。

1. `INNER_PatternLoader.Load` Prefix でローダーインスタンスの `onCompleted`（`Il2CppSystem.Action<Pattern>`、名前変更時は型ベースの唯一メンバーフォールバック）を読み取ります。
2. マネージドラムダ (`Action<Pattern>`) が先に `ProbeNoteArrayMembers(pattern, "PatternLoader.DualWrapper")` を実行してから元の `origAction.Invoke(pattern)` を呼ぶように包み、これを `Il2CppSystem.Action<Pattern>` へ暗黙変換して `onCompleted` に戻します。
3. `WrappedPatternLoaders[loaderPtr] = wrapper.Pointer` に記録して同じローダーを重複ラップしないようにし、自前ラッパーのポインタを `OwnPatternLoaderWrappers` (`WeakReference<object>`) にも保持してローダー再利用時の再ラップを防ぎつつ、現在プレイ中のラッパーのみ `_activePatternLoaderWrapper` で強参照してシーングラフのリークを防ぎます（ローダー再利用時は既存ラッパーを `_activePatternLoaderWrapper` に再接続）。1 次ラムダ Postfix と 2 次二重ラッパーの両方が実行される場合は `Pattern` のネイティブポインタ (`LastProbedPatternPtr`) で重複譜面注入を遮断します。

なお、`CustomBgmSupport.cs` で `UnityWebRequest.downloadHandler` を取り出す際も、C# の `as DownloadHandlerAudioClip` は基底 IL2CPP ラッパー上で常に `null` になるため `www.downloadHandler?.TryCast<DownloadHandlerAudioClip>()` を使用しています。

## メンバーアクセスヘルパー

### `TryGetMemberValue` & `TryGetMemberByType`

場所: `ReflectionSupport.cs`

IL2CPP ラッパー型はプロパティ、フィールド、getter メソッドの公開方式が型ごとに異なる場合があります。`TryGetMemberValue` はこの違いを吸収するため、`MemberAccessorCache` を通じて次の順で値を探します。

1. 同名の readable property
2. 同名の field
3. `get_{memberName}` 形式の getter method

ゲームアップデートでメンバー名が変わる場合に備え、重要経路では `TryGetMemberByType(instance, expectedTypeShortName, preferredNames...)` を使います。

1. `preferredNames` のいずれかが型に宣言されていれば、名前ベースの検索結果だけを返します（ランタイム値が `null` でも不要な型スキャンを行わない）。
2. `preferredNames` がすべて型から消えた場合にのみ、`expectedTypeShortName`（例: `"ITrackData"`, `"TravelArgs"`, `"List<Area>"`）と一致する**唯一の**メンバー（コンパイラ生成 `<*>`/`k__BackingField` は後順位）を探して `TypeFallbackAccessorCache` にキャッシュし、`[HookPatch][resolve]` 警告を 1 回出します。
3. `expectedTypeShortName` が `"List<T>"` 形式なのに完全一致メンバーがない場合は、要素型 `T` が同じ配列/コレクション（`T[]`, `Il2CppReferenceArray<T>`, `IList<T>` 等）のうち唯一候補へさらに 1 段階フォールバックします。

## 修正時の注意事項

- `Pointer`, `m_CachedPtr`, `pooledPtr`, `isWrapped`, `ObjectClass`, `WasCollected` を通常のデータフィールドのようにコピーしないでください。
- `IntPtr` コンストラクタ呼び出しはネイティブフックではなく、既存 IL2CPP オブジェクトを指す managed wrapper の再構成です。
- `CastToType` は `TryCast<T>()` 失敗または全変換失敗時に `null` を返し、`TryInsertAtStart` が原因警告を出してフォールバックするように動きます。
- `TryCast<T>()` 探索はメソッド名とジェネリック定義の有無に依存します。オーバーロードが増えた場合はパラメータ数とジェネリック条件もあわせて確認する必要があります。
- デリゲートラッパーを呼ぶときは `Invoke` シグネチャが変わる恐れがあるため、呼び出し前に引数の個数と型をログ確認すると安全です。
- 複製後は `HaveSameIl2CppIdentity` で元と新オブジェクトが意図どおり分離されたか確認してください。

## 関連ドキュメント

- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) - `Pointer`/`IntPtr` の使用がネイティブフックを意味しないという説明
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) - トラックメタデータダンプと主要メンバーの説明
