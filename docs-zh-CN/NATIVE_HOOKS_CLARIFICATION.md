[한국어](../docs/NATIVE_HOOKS_CLARIFICATION.md) · [English](../docs-en/NATIVE_HOOKS_CLARIFICATION.md) · [日本語](../docs-ja/NATIVE_HOOKS_CLARIFICATION.md) · [简体中文](NATIVE_HOOKS_CLARIFICATION.md)

> 本文档为韩语原版的翻译。

# 原生 Hook（防误解）— 明确说明

摘要：本仓库不包含也不使用传统意义上的原生 Hook（P/Invoke、WinAPI、内联补丁、MinHook/Detours 等）。以下内容基于对本仓库的核查结果编写。

- 核心表述：“本仓库使用基于 Harmony + Reflection 的运行时补丁（面向 IL2CPP），不包含原生（P/Invoke/WinAPI）Hook 实现。”

为何会产生误解？
- 部分代码中会出现 `Pointer`、`IntPtr`、`DescribePointer` 或看似 `Pointer` 构造函数的写法。这是因为 Unity IL2CPP 的“包装器对象”（managed wrapper）对外暴露内部原生句柄（指针）的设计模式，并不代表直接进行 P/Invoke 或原生内存补丁。
- 代码中有时会使用 `"injected"` 或 `"inject"` 等词。这些词指的是向集合中“注入（插入）”曲目数据的逻辑，与进程注入或原生 Hook 无关。

仓库中容易被误认为是原生 Hook 的文件（示例）
- `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` — 访问 `Pointer`/`IntPtr`
- `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` — Il2Cpp 对象复制及 `Pointer` 比较
- `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` — 尝试 `IntPtr` 构造函数及集合注入
- `src/Hooks/Support/Sound/CustomBgmSupport.cs` — 描述 `AudioClip` 指针及访问 Unity 原生句柄
- `src/Hooks/Support/Common/HookInvocationSupport.cs` — 在 `onCompleted` 双重包装器中比较加载器/委托的 `Pointer`（用于诊断 `PlaySFX` 的 `SoundHookSupport.cs` 已于 2026-11-14 删除）
- `src/Hooks/Support/Play/NoteMotionSupport.cs` — 将 `Il2CppObjectBase.Pointer` 用作各音符的状态键

简明技术澄清
- “使用 `Pointer`/`IntPtr`” ≠ 原生 Hook：IL2CPP 包装器为了保存或展示原生句柄而提供 `IntPtr`，并不包含原生内存补丁或 P/Invoke 声明。
- “Hook”术语：在本仓库中，“hook”指的是通过 Harmony 对方法进行前置/后置修补（托管包装方法的 PRE/POST Hook），与原生字节补丁（inline hook）属于不同范畴。

建议注意事项（文档简短指引）
- 审阅或扩展本仓库时，请先检查是否存在 `DllImport`、`extern`、`SetWindowsHookEx`、`MinHook`、`Detours` 等。当前仓库中不存在此类原生 Hook 实现。
- 如果确实需要原生 Hook，请单独设计原生模块（清晰的 ABI、版本管理、测试矩阵），并事先完成团队评审与用户告知（如反作弊影响等）。
