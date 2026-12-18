[한국어](CAST_AND_WRAPPER_CODE_REFERENCE.md) · [English](CAST_AND_WRAPPER_CODE_REFERENCE.en.md) · [日本語](CAST_AND_WRAPPER_CODE_REFERENCE.ja.md) · [简体中文](CAST_AND_WRAPPER_CODE_REFERENCE.zh-CN.md)

> 本文档为韩语原版的翻译。

# Cast and Wrapper Code Reference

本文档说明仓库中与 IL2CPP 转换及包装器（wrapper）相关的代码是为了解决什么问题而存在的。

简而言之，本项目的转换代码不仅指普通的 C# 向上/向下转型，它还是一个兼容层，用于在 Unity IL2CPP 运行时中重新构造指向同一原生对象的托管包装器（managed wrapper），或通过反射调用 IL2CPP 委托包装器的 `Invoke` 方法。

## 背景

STARGAZER 中的游戏类型大多位于 `Il2Cpp...` 命名空间下，属于运行时类型。这类对象在 C# 代码中看似托管对象，但内部持有指向 IL2CPP 原生对象的句柄（`Pointer`、`m_CachedPtr`、`IntPtr`）。

因此经常会出现以下情况：

- 运行时收到的对象其 C# 包装器类型与集合要求的元素类型不一致。
- 实际上是同一个 IL2CPP 对象，但在当前包装器上看不到某些字段或属性。
- 游戏代码传入的回调看似普通的 `Action<T>`，但真实类型是 IL2CPP 委托包装器。
- 仅靠 public API 难以稳定访问曲目元数据或回调签名。

为此，代码中没有使用直接引用，而是结合了反射、`TryCast<T>`、`IntPtr` 构造函数以及 `Invoke` 方法查找。

## 主要文件

| 文件 | 作用 |
| :--- | :--- |
| `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` | IL2CPP 类型查找、基于 `Pointer` 创建具体包装器、元数据查找 (`GetTrackMetaDataObject`) |
| `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` | 基于原生指针 (`IntPtr`) 识别自制曲目 (`InjectedCustomTrackAlbums`)、集合 `Insert` 目标类型检查与转换处理 |
| `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` | 曲目/元数据复制、IL2CPP identity 校验、创建包装器后复制可写成员 |
| `src/Hooks/Support/Sound/CustomBgmSupport.cs` | 描述 `AudioClip` 指针、提供自制 BGM/试听缓存并触发回调 |
| `src/Hooks/Support/Visual/CustomJacketSupport.cs` | 提供自制封面 `Sprite` 缓存并触发回调 |
| `src/Hooks/Support/Common/HookInvocationSupport.cs` | 安装 `INNER_PatternLoader.onCompleted` 双重包装器 (Dual-Wrapper) 及比较加载器/委托的 `Pointer` |
| `src/Hooks/Support/Common/ReflectionSupport.cs` | 属性/字段/getter 缓存查询 (`TryGetMemberValue`)、基于类型的唯一成员回退 (`TryGetMemberByType`)、按名称设值 (`TrySetValueByNameCandidates`) |
| `src/Hooks/Support/Common/ReflectionSupport.Instantiation.cs` | IL2CPP 包装器实例创建缓存 (`InstantiateIl2CppObject`)、单参数回调调用 (`TryInvokeSingleArgCallback`) |

## 转换流程

### `CastToConcreteTrackData`

位置：`TrackSelectorReflectionSupport.cs`

`CastToConcreteTrackData(object track, Type targetType)` 委托给 `CastToType(track, targetType)` 以安全地转换为具体包装器类型。

处理顺序：

1. 若已经可赋值给 `targetType`，原样返回。
2. 优先尝试 IL2CPP 的 `TryCast<T>()`，仅在不存在 `TryCast<T>()` 方法时才回退到基于原生指针的 `(IntPtr)` 构造函数。
3. 若无法转换或抛出异常，在开启详细日志时记录警告并返回 `null`。

该函数用于转储曲目列表、修改元数据，以及在复制曲目前获取具体类型。

### `CastToType`

位置：`TrackSelectorCollectionSupport.cs`

`CastToType(object obj, Type targetType)` 是在向集合插入值之前，将对象适配为集合所需元素类型的辅助函数。

处理顺序：

1. 若 `targetType.IsAssignableFrom(obj.GetType())` 已成立，原样返回。
2. 若对象类型上存在泛型 `TryCast<T>()` 方法，则调用 `MakeGenericMethod(targetType)` 并直接返回其结果（若 `TryCast<T>()` 返回 `null`，说明类型不兼容，不会再用 `IntPtr` 构造函数强行包装）。
3. 仅当完全不存在 `TryCast<T>()` 方法时，才读取 `Pointer` 或 `m_CachedPtr`，并使用目标类型的 `IntPtr` 构造函数创建包装器。
4. 若所有转换均失败则返回 `null`，调用方（`TryInsertAtStart`）会输出警告日志并回退使用原对象。

## 包装器创建与复制

### `CloneTrackData`

位置：`TrackSelectorCloningSupport.cs`

`CloneTrackData` 用于基于现有曲目创建一个拥有独立元数据的新曲目包装器。

处理流程：

1. 用 `CastToConcreteTrackData` 将源曲目转换为具体包装器。
2. 从 `_metaData`、`metaData`、`m_metaData`、`MetaData` 候选中查找源元数据。
3. 用 `CloneMetaData` 复制元数据对象，并新建一个 `Il2CppSystem.Collections.Generic.Dictionary<string, string>` 挂载来代替浅拷贝的 `artistInfos`，避免篡改原本的 `"Starting Point"` 字典。
4. 通过 `CreateTrackDataFromMetaData` 调用接收新元数据的 `INNER_TrackData` 构造函数。
5. 除元数据相关成员外，将源曲目的可写字段/属性复制到新曲目。
6. 校验新曲目指向的是新元数据而非源元数据。

### `CloneIl2CppObject`

`CloneIl2CppObject` 通过 `InstantiateIl2CppObject(type)` 创建新的 IL2CPP 包装器对象，并用 `CopyFieldsAndProperties` 复制可写成员。

被排除在复制之外的代表性成员 (`IsIl2CppInternalMember`)：

- 声明在基类（`Il2CppObjectBase`、`Il2CppSystem.Object`、`System.Object`）上的所有成员
- `Pointer`
- `m_CachedPtr`
- `pooledPtr`
- `isWrapped`
- `ObjectClass`
- `WasCollected`

这些值参与 IL2CPP 对象的内部 identity 与生命周期管理。若从源对象原样复制到新对象，可能导致两个包装器看似同一原生对象，或处于错误的生命周期状态。

### `HaveSameIl2CppIdentity`

`HaveSameIl2CppIdentity(left, right)` 用于检查两个对象是否具有相同的 IL2CPP identity。

先比较 `Pointer` 或 `m_CachedPtr`，若无法读取指针则回退到 `ReferenceEquals`。该比较在复制校验中非常关键，因为如果新元数据与源对象共享同一指针，就不算独立副本。

## 委托包装器与 `Invoke` / 双重包装器 (Dual-Wrapper)

### `TryInvokeSingleArgCallback`

位置：`ReflectionSupport.Instantiation.cs`（调用方：`CustomBgmSupport.cs`、`CustomJacketSupport.cs`）

自制 BGM/试听与封面加载器接收传给游戏 `LoadBGMClip`、`LoadPreviewClip`、`LoadJacketSprite` 的回调，并传入本地资源（`AudioClip` 或 `Sprite`）。

由于回调对象不是普通 C# `Action<T>` 而是 `Il2CppSystem.Action<T>` 包装器，处理方式如下：

1. 在回调对象的运行时类型中查找 public instance `Invoke` 方法；若为单一引用类型参数，则用 `CompiledMemberHelper.BuildSingleObjectArgMethod` 编译委托并缓存到 `CallbackInvokeCache`。
2. 若已有编译好的 `FastInvoke`，无需分配数组直接调用；否则回退到 `invoke.Invoke(callback, new[] { arg })`。
3. 若找不到或失败则记录警告日志。

> **注意 (Dead End 7)**：以前曾直接对 `TrackLoader` 的回调类型（`Il2CppSystem.Action<List<ITrackData>>.Invoke`）打 Harmony 补丁，但因为 IL2CPP 会共享引用类型泛型委托的原生实现，跳板挂到了整个游戏的所有 `Action<引用类型>` 回调（音频、Sprite 等）上，导致性能瓶颈与误触发（2026-11-14 移除）。**绝对不要用 Harmony 修补共享泛型委托的 `Invoke`**，应像下面这样替换实例字段中的委托引用或仅通过反射调用。

### `TryWrapPatternLoaderOnCompleted`（双重包装器 / Dual-Wrapper）

位置：`HookInvocationSupport.cs`

这是为防止 BMS 谱面注入的主路径（编译器生成的 lambda `_Load_b__5_0` Postfix）在游戏更新后失效而准备的次级备用路径。

1. 在 `INNER_PatternLoader.Load` Prefix 中读取加载器实例的 `onCompleted`（`Il2CppSystem.Action<Pattern>`，改名时回退到按类型匹配的唯一成员）。
2. 将其包装为托管 lambda（`Action<Pattern>`）：先执行 `ProbeNoteArrayMembers(pattern, "PatternLoader.DualWrapper")`，再调用原 `origAction.Invoke(pattern)`，隐式转换为 `Il2CppSystem.Action<Pattern>` 后写回 `onCompleted`。
3. 在 `WrappedPatternLoaders[loaderPtr] = wrapper.Pointer` 中登记，避免对同一加载器重复包装；把自制包装器指针也存入 `OwnPatternLoaderWrappers`（`WeakReference<object>`），这样即使加载器被复用也不会再次包装，同时仅用 `_activePatternLoaderWrapper` 强引用当前游玩中的包装器以防场景图泄漏（复用加载器时将既有包装器重新连到 `_activePatternLoaderWrapper`）。当一级 lambda Postfix 与二级双重包装器同时触发时，借助 `Pattern` 的原生指针（`LastProbedPatternPtr`）阻止重复注入谱面。

顺便一提，在 `CustomBgmSupport.cs` 中取出 `UnityWebRequest.downloadHandler` 时，直接用 C# 的 `as DownloadHandlerAudioClip` 在底层 IL2CPP 包装器上总会得到 `null`，因此使用 `www.downloadHandler?.TryCast<DownloadHandlerAudioClip>()`。

## 成员访问辅助工具

### `TryGetMemberValue` & `TryGetMemberByType`

位置：`ReflectionSupport.cs`

IL2CPP 包装器类型对属性、字段、getter 方法的暴露方式因类型而异。`TryGetMemberValue` 通过 `MemberAccessorCache` 按以下顺序查找以抹平差异：

1. 同名的可读属性
2. 同名的字段
3. 形如 `get_{memberName}` 的 getter 方法

为应对游戏更新导致的成员改名，关键路径使用 `TryGetMemberByType(instance, expectedTypeShortName, preferredNames...)`：

1. 只要 `preferredNames` 中任意一个存在于该类型上，就只返回按名称查找的结果（即使运行时值为 `null` 也不做无谓的类型扫描）。
2. 仅当所有 `preferredNames` 都从该类型中消失时，才查找与 `expectedTypeShortName`（如 `"ITrackData"`、`"TravelArgs"`、`"List<Area>"`）匹配的**唯一**成员（编译器生成的 `<*>`/`k__BackingField` 靠后排序），缓存在 `TypeFallbackAccessorCache` 中并输出 1 次 `[HookPatch][resolve]` 警告。
3. 若 `expectedTypeShortName` 形如 `"List<T>"` 却没有精确匹配的成员，则继续回退到元素类型同为 `T` 的数组/集合（`T[]`、`Il2CppReferenceArray<T>`、`IList<T>` 等）中的唯一候选。

## 修改注意事项

- 不要将 `Pointer`、`m_CachedPtr`、`pooledPtr`、`isWrapped`、`ObjectClass`、`WasCollected` 当作普通数据字段复制。
- 调用 `IntPtr` 构造函数并不是原生 Hook，而是为指向现有 IL2CPP 对象重建托管包装器。
- `CastToType` 在 `TryCast<T>()` 失败或全部转换失败时返回 `null`，让 `TryInsertAtStart` 在输出原因警告后回退。
- 查找 `TryCast<T>()` 依赖方法名与是否为泛型定义。若后续出现重载，需要同时检查参数数量和泛型约束。
- 调用委托包装器时，`Invoke` 签名可能会变化，调用前建议打印参数数量和类型以策安全。
- 复制完成后，请使用 `HaveSameIl2CppIdentity` 确认源对象与新对象已按预期分离。

## 相关文档

- [NATIVE_HOOKS_CLARIFICATION.zh-CN.md](NATIVE_HOOKS_CLARIFICATION.zh-CN.md) - 说明使用 `Pointer`/`IntPtr` 并不代表使用了原生 Hook
- [TRACK_METADATA_REFERENCE.zh-CN.md](TRACK_METADATA_REFERENCE.zh-CN.md) - 曲目元数据转储及主要成员说明
