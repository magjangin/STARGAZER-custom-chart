[한국어](../docs/NATIVE_HOOKS_CLARIFICATION.md) · [English](NATIVE_HOOKS_CLARIFICATION.md) · [日本語](../docs-ja/NATIVE_HOOKS_CLARIFICATION.md) · [简体中文](../docs-zh-CN/NATIVE_HOOKS_CLARIFICATION.md)

> This is a translation of the Korean document.

# Native Hooks (Clarification) — Clear Notice

Summary: This repository does not include or use traditional native hooks (P/Invoke, WinAPI, inline patching, MinHook/Detours, etc.). The notes below are written based on a review of the repository.

- Key statement: "This repo uses Harmony + Reflection-based runtime patching (targeting IL2CPP) and has no native (P/Invoke/WinAPI) hook implementations."

Why misunderstandings arise:
- Parts of the code reference `Pointer`, `IntPtr`, `DescribePointer`, or what looks like a `Pointer` constructor. This comes from Unity IL2CPP's pattern where managed "wrapper objects" expose their internal native handle (pointer), and does not signify direct P/Invoke or native memory patching.
- Words like `"injected"` or `"inject"` appear in the codebase. These refer to inserting track data into collections and are unrelated to process injection or native hooks.

Files in the repo easily mistaken for native hooks (examples):
- `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` — `Pointer`/`IntPtr` access
- `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` — Il2Cpp object cloning and `Pointer` comparison
- `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` — `IntPtr` constructor attempt and collection insertion
- `src/Hooks/Support/Sound/CustomBgmSupport.cs` — Describing `AudioClip` pointers and accessing Unity native handles
- `src/Hooks/Support/Common/HookInvocationSupport.cs` — Comparing loader/delegate `Pointer`s in the `onCompleted` Dual-Wrapper (diagnostic `SoundHookSupport.cs` for `PlaySFX` was removed 2026-11-14)
- `src/Hooks/Support/Play/NoteMotionSupport.cs` — Using `Il2CppObjectBase.Pointer` as per-note state key

Brief technical corrections:
- "Using `Pointer`/`IntPtr`" ≠ native hook: An IL2CPP wrapper can expose `IntPtr` to hold or display its native handle. That involves neither native memory patching nor P/Invoke declarations.
- The term "Hook": In this repository, "hook" means pre/post method patching via Harmony (PRE/POST hooks on managed wrapper methods). That is a different category from native byte patching (inline hooks).

Recommended precautions (short note for documentation):
- When auditing or extending this repository, first check for `DllImport`, `extern`, `SetWindowsHookEx`, `MinHook`, `Detours`, etc. None of those native hook implementations exist in the current repo.
- If a native hook is genuinely needed in the future, design a dedicated native module (clear ABI, versioning, test matrix) and perform team sign-off and user disclosure (anti-cheat implications, etc.) beforehand.
