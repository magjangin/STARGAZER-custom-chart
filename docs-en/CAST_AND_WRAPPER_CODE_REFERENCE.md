[한국어](../docs/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [English](CAST_AND_WRAPPER_CODE_REFERENCE.md) · [日本語](../docs-ja/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [简体中文](../docs-zh-CN/CAST_AND_WRAPPER_CODE_REFERENCE.md)

> This is a translation of the Korean document.

# Cast and Wrapper Code Reference

This document explains the problems that the IL2CPP cast and wrapper code in this repository exists to solve.

In short, cast code in this project does not just mean ordinary C# upcasts/downcasts. It is a compatibility layer for reconstructing managed wrappers pointing to the same native object in the Unity IL2CPP runtime, or invoking the `Invoke` method on IL2CPP delegate wrappers via reflection.

## Background

Most game types in STARGAZER are runtime types under the `Il2Cpp...` namespace. Although these objects look like managed objects in C# code, internally they hold a handle (`Pointer`, `m_CachedPtr`, `IntPtr`) pointing to an IL2CPP native object.

As a result, the following situations happen frequently:

- The C# wrapper type of an object received at runtime differs from the element type expected by a collection.
- Even though it is the same underlying IL2CPP object, certain fields or properties are not visible on the current wrapper.
- A callback passed by game code looks like a normal `Action<T>`, but its actual type is an IL2CPP delegate wrapper.
- Public APIs alone cannot reliably access track metadata or callback signatures.

Because of this, the code combines reflection, `TryCast<T>`, `IntPtr` constructors, and `Invoke` method lookup instead of direct references.

## Key Files

| File | Role |
| :--- | :--- |
| `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` | IL2CPP type lookup, `Pointer`-based concrete wrapper creation, metadata lookup (`GetTrackMetaDataObject`) |
| `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` | Native pointer (`IntPtr`)-based custom track identification (`InjectedCustomTrackAlbums`), collection `Insert` target type verification & cast handling |
| `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` | Track/metadata cloning, IL2CPP identity check, copying writable members after wrapper creation |
| `src/Hooks/Support/Sound/CustomBgmSupport.cs` | Describing `AudioClip` pointers, serving cached custom BGM/previews and invoking callbacks |
| `src/Hooks/Support/Visual/CustomJacketSupport.cs` | Serving cached custom jacket `Sprite`s and invoking callbacks |
| `src/Hooks/Support/Common/HookInvocationSupport.cs` | Installing the `INNER_PatternLoader.onCompleted` Dual-Wrapper and comparing loader/delegate `Pointer`s |
| `src/Hooks/Support/Common/ReflectionSupport.cs` | Cached property/field/getter lookup (`TryGetMemberValue`), type-based unique member fallback (`TryGetMemberByType`), name-based setter (`TrySetValueByNameCandidates`) |
| `src/Hooks/Support/Common/ReflectionSupport.Instantiation.cs` | Cached IL2CPP wrapper instantiation (`InstantiateIl2CppObject`), single-argument callback invocation (`TryInvokeSingleArgCallback`) |

## Cast Flows

### `CastToConcreteTrackData`

Location: `TrackSelectorReflectionSupport.cs`

`CastToConcreteTrackData(object track, Type targetType)` delegates to `CastToType(track, targetType)` to safely convert into a concrete wrapper.

Processing order:

1. If already assignable to `targetType`, return the original object as-is.
2. Try IL2CPP `TryCast<T>()` first; only fall back to the native-pointer `(IntPtr)` constructor if no `TryCast<T>()` method exists.
3. If conversion fails or throws, log a warning when verbose logging is enabled and return `null`.

This function is used for track list dumping, modifying metadata, and obtaining a concrete type before cloning a track.

### `CastToType`

Location: `TrackSelectorCollectionSupport.cs`

`CastToType(object obj, Type targetType)` is a helper that coerces an object to the element type required by a collection before inserting into it.

Processing order:

1. If `targetType.IsAssignableFrom(obj.GetType())` already holds, return the original as-is.
2. If the object's type has a generic `TryCast<T>()` method, call `MakeGenericMethod(targetType)` and return its result directly (if `TryCast<T>()` returns `null`, the types are incompatible, so we do not force-wrap via the `IntPtr` constructor).
3. Only when no `TryCast<T>()` method exists at all, read `Pointer` or `m_CachedPtr` and construct a wrapper using the target type's `IntPtr` constructor.
4. If every conversion fails, return `null`, and the caller (`TryInsertAtStart`) logs a warning and falls back to the original object.

## Wrapper Creation and Cloning

### `CloneTrackData`

Location: `TrackSelectorCloningSupport.cs`

`CloneTrackData` is the flow for creating a new track wrapper with independent metadata based on an existing track.

Processing flow:

1. Convert the source track to a concrete wrapper using `CastToConcreteTrackData`.
2. Locate the original metadata across candidates `_metaData`, `metaData`, `m_metaData`, `MetaData`.
3. Clone the metadata object with `CloneMetaData`, and instead of keeping a shallow-copied `artistInfos`, create and attach a new `Il2CppSystem.Collections.Generic.Dictionary<string, string>` so the original `"Starting Point"` dictionary is never mutated.
4. Call the `INNER_TrackData` constructor taking the new metadata via `CreateTrackDataFromMetaData`.
5. Copy writable fields/properties from the original track to the new track, excluding metadata-related members.
6. Verify that the new track points to the new metadata rather than the original metadata.

### `CloneIl2CppObject`

`CloneIl2CppObject` creates a new IL2CPP wrapper object via `InstantiateIl2CppObject(type)` and copies writable members via `CopyFieldsAndProperties`.

Representative members excluded from copying (`IsIl2CppInternalMember`):

- All members declared on base types (`Il2CppObjectBase`, `Il2CppSystem.Object`, `System.Object`)
- `Pointer`
- `m_CachedPtr`
- `pooledPtr`
- `isWrapped`
- `ObjectClass`
- `WasCollected`

These values govern internal IL2CPP object identity and lifetime management. Copying them verbatim from the original into a new object can make two wrappers appear to be the same native object or give them invalid lifetime state.

### `HaveSameIl2CppIdentity`

`HaveSameIl2CppIdentity(left, right)` checks whether two objects share the same IL2CPP identity.

It compares `Pointer` or `m_CachedPtr` first, falling back to `ReferenceEquals` if pointers cannot be read. This comparison is critical for clone verification because if the new metadata shares the same pointer as the original, it is not an independent clone.

## Delegate Wrappers and `Invoke` / Dual-Wrapper

### `TryInvokeSingleArgCallback`

Location: `ReflectionSupport.Instantiation.cs` (callers: `CustomBgmSupport.cs`, `CustomJacketSupport.cs`)

Custom BGM/preview and jacket loaders take callbacks passed to the game's `LoadBGMClip`, `LoadPreviewClip`, and `LoadJacketSprite` and deliver local assets (`AudioClip` or `Sprite`).

Because the callback object is an `Il2CppSystem.Action<T>` wrapper rather than a plain C# `Action<T>`, it is handled as follows:

1. Find the public instance `Invoke` method on the callback object's runtime type; if it takes a single reference-type argument, compile a delegate via `CompiledMemberHelper.BuildSingleObjectArgMethod` and cache it in `CallbackInvokeCache`.
2. If a compiled `FastInvoke` exists, call it directly without array allocation; otherwise fall back to `invoke.Invoke(callback, new[] { arg })`.
3. Log a warning if missing or on failure.

> **Caution (Dead End 7)**: Previously, a Harmony patch was attached directly to the `TrackLoader` callback type (`Il2CppSystem.Action<List<ITrackData>>.Invoke`), but because IL2CPP shares native implementations across reference-type generic delegates, the trampoline attached to every `Action<ref-type>` callback game-wide (audio, sprites, etc.), causing bottlenecks and misfires (removed 2026-11-14). **Never Harmony-patch `Invoke` on a shared generic delegate**; instead swap the delegate reference in an instance field as below or invoke via reflection.

### `TryWrapPatternLoaderOnCompleted` (Dual-Wrapper)

Location: `HookInvocationSupport.cs`

This is the secondary backup path in case the primary BMS chart injection path (Postfix on compiler-generated lambda `_Load_b__5_0`) breaks in a game update.

1. In `INNER_PatternLoader.Load` Prefix, read the loader instance's `onCompleted` (`Il2CppSystem.Action<Pattern>`, falling back to the unique member by type if renamed).
2. Wrap it so a managed lambda (`Action<Pattern>`) first runs `ProbeNoteArrayMembers(pattern, "PatternLoader.DualWrapper")` and then invokes the original `origAction.Invoke(pattern)`, implicitly converting it to `Il2CppSystem.Action<Pattern>` and writing it back to `onCompleted`.
3. Record `WrappedPatternLoaders[loaderPtr] = wrapper.Pointer` to avoid double-wrapping the same loader, store our wrapper pointer in `OwnPatternLoaderWrappers` (`WeakReference<object>`) to prevent re-wrapping even when loaders are reused, and keep a strong reference only to the active play's wrapper in `_activePatternLoaderWrapper` to prevent scene-graph leaks (reconnecting the existing wrapper to `_activePatternLoaderWrapper` on loader reuse). When both the primary lambda Postfix and secondary Dual-Wrapper fire, `Pattern`'s native pointer (`LastProbedPatternPtr`) blocks duplicate chart injection.

Note also that when retrieving `UnityWebRequest.downloadHandler` in `CustomBgmSupport.cs`, plain C# `as DownloadHandlerAudioClip` always yields `null` on the underlying IL2CPP wrapper, so `www.downloadHandler?.TryCast<DownloadHandlerAudioClip>()` is used.

## Member Access Helpers

### `TryGetMemberValue` & `TryGetMemberByType`

Location: `ReflectionSupport.cs`

IL2CPP wrapper types may expose properties, fields, or getter methods differently depending on the type. To absorb this difference, `TryGetMemberValue` searches in the following order via `MemberAccessorCache`:

1. A readable property with the matching name
2. A field with the matching name
3. A getter method named `get_{memberName}`

To survive member renames in game updates, critical paths use `TryGetMemberByType(instance, expectedTypeShortName, preferredNames...)`:

1. If any of `preferredNames` is declared on the type, return only the name-based lookup result (avoiding unnecessary type scans even if the runtime value is `null`).
2. Only when every `preferredNames` entry has vanished from the type, search for the **unique** member matching `expectedTypeShortName` (e.g., `"ITrackData"`, `"TravelArgs"`, `"List<Area>"`) (deprioritizing compiler-generated `<*>`/`k__BackingField`), cache it in `TypeFallbackAccessorCache`, and log a `[HookPatch][resolve]` warning once.
3. If `expectedTypeShortName` has the form `"List<T>"` and no exact match exists, fall back one step further to the unique array/collection candidate sharing element type `T` (`T[]`, `Il2CppReferenceArray<T>`, `IList<T>`, etc.).

## Precautions When Modifying

- Do not copy `Pointer`, `m_CachedPtr`, `pooledPtr`, `isWrapped`, `ObjectClass`, or `WasCollected` as ordinary data fields.
- Calling an `IntPtr` constructor is not a native hook; it reconstructs a managed wrapper pointing to an existing IL2CPP object.
- `CastToType` returns `null` when `TryCast<T>()` fails or all conversions fail, letting `TryInsertAtStart` log a reason warning and fall back.
- Searching for `TryCast<T>()` relies on method name and generic definition check. If overloads are added, parameter count and generic constraints must be checked together.
- When invoking delegate wrappers, the `Invoke` signature can change, so logging argument count and types before invoking is advisable.
- After cloning, verify with `HaveSameIl2CppIdentity` that the original and cloned objects are properly separated.

## Related Documents

- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) — Clarification that using `Pointer`/`IntPtr` does not imply native hooks
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) — Track metadata dump and key member descriptions
