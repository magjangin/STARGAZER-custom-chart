[한국어](../docs/REFERENCE_DECOMPILED.md) · [English](../docs-en/REFERENCE_DECOMPILED.md) · [日本語](../docs-ja/REFERENCE_DECOMPILED.md) · [简体中文](REFERENCE_DECOMPILED.md)

> 本文档为韩语原版的翻译。

# 反编译资料 — 游戏程序集 API 签名

仓库根目录的 `decompiled/` 文件夹，是将 STARGAZER (Sixtar Gate: STARGAZER) 的 IL2CPP 互操作程序集用 ILSpy 反编译后剔除方法体、**仅保留类型/成员签名的只读参考资料**。

它不是构建目标，**整个文件夹已加入 `.gitignore`。** 仓库中只保留本文档，`decompiled/` 内仅存放按下方重新生成步骤生成的产物。（若本地存在 `decompiled/Directory.Build.props`，其中的 `<EnableDefaultItems>false</EnableDefaultItems>` 会阻止 MSBuild 将反编译 `.cs` 文件误判为构建源码。）

## 文件夹结构

| 文件夹 | 源 DLL | 内容 |
| --- | --- | --- |
| `Il2CppMikazuki/` | `Il2CppMikazuki.dll` | 谱面数据结构本体 — `Area`、`Note`、`Layer`、`Lane`、`BeatInfo`、`Pattern`、`MikazukiSerializer` |
| `Il2CppMikazuki.Player/` | `Il2CppMikazuki.Player.dll` | 谱面播放/判定侧类型 |
| `Assembly-CSharp/` | `Assembly-CSharp.dll` | 游戏本体（422 个类型） |
| `Assembly-CSharp-firstpass/` | `Assembly-CSharp-firstpass.dll` | 第三方/插件 |
| `.raw/` | — | ILSpy 原始输出。仅在需要方法体时查看，因下方原因几乎不会用到 |

源位置：`H:\steam\steamapps\common\Sixtar Gate STARGAZER\MelonLoader\Il2CppAssemblies\`

## 为什么删掉了方法体

这些 DLL 是 MelonLoader 的 Il2CppInterop 生成的**代理（互操作）程序集**，所有方法体都是通过 `IL2CPP.il2cpp_runtime_invoke` 转发给原生代码的相同存根。
里面一行真正的游戏逻辑都没有，没有阅读价值（8.2MB → 0.7MB）。

- **准确的**：类型名、继承关系、字段/属性/方法签名、构造函数重载、enum 值、默认参数、泛型约束、`[OriginalName]` 特性
- **缺失的**：实际实现。“这个方法内部具体做什么”必须通过运行时探针 (`src/Probes/`) 或原生反汇编来确认

绝不能光看签名就断定含义。曾有根据字段名猜测作用却猜错的实例
(`StargazerNote.posRef` — [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md#速度混乱--直接测量行进方向))。

### 提取签名时会移除的内容

全是噪声因此全部丢弃。如有需要请查看 `.raw/`。

- `NativeFieldInfoPtr_*` / `NativeMethodInfoPtr_*` 静态字段
- 静态构造函数、`Type(IntPtr pointer)` 互操作构造函数、`: base(...)` / `: this(...)` 初始化调用
- 每个泛型方法生成的 `MethodInfoStoreGeneric_*` 嵌套类
- `[CallerCount]`、`[CachedScanResults]`、`[HideFromIl2Cpp]`、`[ObfuscatedName]` 特性
- 附着在所有成员上的 `unsafe` 关键字

> `.raw/` 中的原生方法指针名称里保留了访问修饰符
> (`NativeMethodInfoPtr_Positioning_Protected_Void_Single_0` → `protected void Positioning(float)`)。
> 决定反射 `BindingFlags` 时很有用。

## 重新生成方法

需要 ILSpy CLI 与 Python。

```bash
dotnet tool install -g ilspycmd
```

```bash
powershell -ExecutionPolicy Bypass -File "scripts/decompile.ps1"
```

依次执行反编译 (`scripts/decompile.ps1`) → 签名提取 (`scripts/strip_bodies.py`)。
如果已有 `.raw/` 只需重新提取签名：

```bash
python scripts/strip_bodies.py "decompiled/.raw/Il2CppMikazuki" "decompiled/Il2CppMikazuki"
```
