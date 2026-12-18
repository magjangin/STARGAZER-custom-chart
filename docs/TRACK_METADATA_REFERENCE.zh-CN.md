[한국어](TRACK_METADATA_REFERENCE.md) · [English](TRACK_METADATA_REFERENCE.en.md) · [日本語](TRACK_METADATA_REFERENCE.ja.md) · [简体中文](TRACK_METADATA_REFERENCE.zh-CN.md)

> 本文档为韩语原版的翻译。

# Il2CppStargazer Track Metadata Reference

本文档是《Sixtar Gate STARGAZER》游戏内曲目元数据结构及调试分析日志的参考指南。

---

## 1. 采集到的真实调试日志 (Reference Log)

以下日志是在选曲画面访问 `startingpoint`（原曲与复制注入副本）曲目内部数据时捕获并解析的真实运行时转储日志。

> 当初输出该日志的 `[Accessor]` / `[TrackMetaDump]` Hook（显示名 getter Hook）已不在当前代码中。
> 如今不再在 getter 中改显示名，而是直接写入副本元数据。请仅将其视为展示成员结构的历史记录。

```log
[22:17:29.411] [STARGAZER custom chart] [Accessor][TrackDisplayName] trackId=startingpoint result=Starting Point
[22:17:29.412] [STARGAZER custom chart] [TrackMetaDump] caller=Accessor.TrackDisplayNamePostfix metaType=Il2CppStargazer.TrackLoader+INNER_TrackMetaData id=startingpoint display=Starting Point displayEN=? bundle=<none> episode=<none>
[22:17:29.417] [STARGAZER custom chart] [TrackMetaDump] members (20): P:trackid(W)=startingpoint, P:displayName(W)=Starting Point, P:displayNameEN(W)=<null>, P:order(W)=20241015, P:composer(W)=LucaProject, P:licenseCopy(W)=<null>, P:artistInfos(W)=Il2CppSystem.Collections.Generic.Dictionary`2[System.String,System.String], P:category(W)=Original, P:bgaOFfset(W)=0, P:bgaExist(W)=True, P:lockType(W)=<null>, P:unlockValue(W)=<null>, P:levelString(W)=Il2CppSystem.Collections.Generic.Dictionary`2[Il2CppStargazer.Travel.ELevels,System.String], P:_extraLevels(W)=Il2CppSystem.Collections.Generic.List`1[Il2CppStargazer.TrackLoader+INNER_ExtraLevelData], P:ExtraLevelList(R)=Il2CppSystem.Collections.Generic.List`1[System.String], P:ObjectClass(R)=2217587472464, P:Pointer(R)=2226826956288, P:WasCollected(R)=False, F:isWrapped(RW)=False, F:pooledPtr(RW)=2226826956288
```

---

## 2. `INNER_TrackMetaData` 成员分析 (Member Specifications)

`INNER_TrackMetaData` 类（继承自 `Il2CppSystem.Object`）所持有的运行时属性 (`P:`) 与字段 (`F:`) 列表分析。
*(W = 可写，R = 只读，RW = 可读写)*
类型以 `decompiled/Assembly-CSharp/Il2CppStargazer/TrackLoader.cs` 中的签名为准。

| 成员名称 | 类型 / 特征 | 运行时实际示例值 | 用途与说明 |
| :--- | :--- | :--- | :--- |
| **`P:trackid`** (W) | `System.String` | `"startingpoint"` | 识别曲目的唯一 ID（小写字母） |
| **`P:displayName`** (W) | `System.String` | `"Starting Point"` | 游戏内显示的默认曲名 |
| **`P:displayNameEN`** (W) | `System.String` | `<null>` | 英文模式下显示的曲名 |
| **`P:composer`** (W) | `System.String` | `"LucaProject"` | 作曲家名称 |
| **`P:artistInfos`** (W) | `Il2CppSystem.Collections...` | `Dictionary<string, string>` | 按语言代码 (`KR`, `EN`, `JP`, `CN`, `TW`) 区分的艺术家字典 |
| **`P:category`** (W) | `System.String` | `"Original"` | 曲目分类（例如 Original、Licensing 等） |
| **`P:order`** (W) | `System.Int32` | `20241015` | 排序值（通常为发售日期格式） |
| **`P:bgaOFfset`** (W) | `System.Single` | `0` | 用于背景动画 (BGA) 的时间同步偏移调节 |
| **`P:bgaExist`** (W) | `System.Boolean` | `True` | 是否存在 BGA 视频 |
| **`P:licenseCopy`** (W) | `System.String` | `<null>` | 版权声明文字 |
| **`P:lockType`** (W) | `System.String` | `<null>` | 解锁类型控制属性 |
| **`P:unlockValue`** (W) | `System.String` | `<null>` | 解锁所需的条件值 |
| **`P:levelString`** (W) | `Il2CppSystem.Collections...` | `Dictionary<ELevels, string>` | 难度等级标注信息 |
| **`P:_extraLevels`** (W) | `Il2CppSystem.Collections...` | `List<INNER_ExtraLevelData>` | 额外特殊谱面难度数据 |
| **`P:ExtraLevelList`** (R) | `Il2CppSystem.Collections...` | `List<string>` | 只读额外难度列表 |
| **`P:Pointer`** (R) | `System.IntPtr` | `2226826956288` | 内存中 IL2CPP 对象的实际地址指针 |
| **`F:pooledPtr`** (RW) | `System.IntPtr` | `2226826956288` | 池化的内存指针 |
| **`F:isWrapped`** (RW) | `System.Boolean` | `False` | 包装状态标志 |

---

## 3. 制作自制曲目及注入元数据时的提示

* **指针用于识别**：
  `Pointer` 是 IL2CPP 包装器所指向的原生对象地址。本模组不会直接修改内存，仅将其用于区分注入的复制曲目与官方曲目（`Dictionary<IntPtr, (CustomAlbum Album, object TrackRef)>`）
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.zh-CN.md](REFERENCE_CUSTOM_TRACK_PIPELINE.zh-CN.md#识别自制曲目--对象同一性))。
* **字典结构字段 (`artistInfos` 独立复制)**：
  由于 `artistInfos` 是 `Il2CppSystem.Collections.Generic.Dictionary<string, string>`，若复制时沿用浅拷贝则会覆写官方 `"Starting Point"` 字典。当前代码（`TrackSelectorCloningSupport`·`TrackSelectorReflectionSupport`，v1.2.9~v1.2.10）会新建一个 `Il2CppSystem.Collections.Generic.Dictionary<string, string>`，把原字典中所有语言键及 `KR`/`EN`/`JP`/`CN`/`TW` 键都填上自制艺术家（自 v1.2.31 起也会覆盖原字典里的其他语言键 — 即使更新新增语言键也不会漏出官方艺术家），即使替换失败也不会原地篡改原字典。
* **不能修改 `levelString`**：
  修改后进入曲目就会卡死在加载画面（2026-08-08 实测）。难度仅覆盖 UI 显示
  ([REFERENCE_CUSTOM_TRACK_PIPELINE.zh-CN.md](REFERENCE_CUSTOM_TRACK_PIPELINE.zh-CN.md#难度显示))。
