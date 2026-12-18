[한국어](../docs/README.md) · [English](../docs-en/README.md) · [日本語](../docs-ja/README.md) · [简体中文](README.md)

> 本文档为韩语原版的翻译。

# 文档索引

本文件夹中的文档按性质分为三类。

| 前缀 | 性质 | 更新方式 |
| --- | --- | --- |
| `GUIDE_` | 面向用户的使用说明，供模组使用者阅读。 | 功能变更时更新 |
| `REFERENCE_`, `*_REFERENCE` | 长期参考的事实整理（结构 / 规则 / API）。 | 事实变更时更新 |
| `WORKLOG_` | 特定日期的实测与验证记录，保留得出结论的依据。 | 只追加，不修改 |

`WORKLOG` **旨在保存当时的判断依据**，因此即使日后结论发生变化也不会修改。
相反，最新状态会反映在 `GUIDE`/`REFERENCE` 中，如有被推翻的结论也会在那里注明。

---

## 用户指南

- [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md) — 制作自制曲目（专辑）：`hwa` 文件夹结构、`info.txt`、`savecustomkey/config.txt` 配置

## 参考文档

- [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) — 将 BMS 文件转换为游戏谱面的规则（通道·轨道映射、分数映射、长条、扩展音效 ID）
- [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md) — 从自制曲目出现在列表到播放，各个 Hook 分别做什么
- [REFERENCE_ALL_PERFECT.md](REFERENCE_ALL_PERFECT.md) — 全 Perfect（All-Perfect）判定系统架构及四重 Hook（消除时间误差、头部判定、结果缓冲区汇总、UI 演出）
- [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) — `decompiled/` 文件夹是什么、哪些内容准确、缺少什么、如何重新生成
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) — 曲目元数据结构
- [CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md) — 为什么需要 IL2CPP 转换与包装器代码
- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) — 说明本仓库并不使用原生 Hook

## 代理交接 (`docs/handover/`)

- [AGENTS.md](../AGENTS.md) — 项目总枢（目标构建、不变规则、构建命令、详细文档路由）
- [game-environment.md](../docs/handover/game-environment.md) — 目标游戏版本、Steam ACF/Goldberg 保存环境、IL2CPP 运行时后端与静态分析资产
- [hooking-targets.md](../docs/handover/hooking-targets.md) — 12 阶段核心 Hook 目标类、方法与补丁类型映射表
- [rationale.md](../docs/handover/rationale.md) — 核心设计意图、Save Guard、双重包装器、缓存与多语言设计
- [dead-ends.md](../docs/handover/dead-ends.md) — 失败方案（Dead Ends 1~26）记录
- [build-and-deploy.md](../docs/handover/build-and-deploy.md) — 构建·测试·部署、游戏更新应对清单、实机冒烟测试、快速排障映射
- [CHANGELOG.md](../CHANGELOG.md) — 各版本变更历史

## 工作日志 (`docs/archive/`)

| 日期 | 文档 | 主题 |
| --- | --- | --- |
| 2026-05-07 | [TODAY_WORK_2026-05-07](../docs/archive/TODAY_WORK_2026-05-07.md) | 指针文档。内容已迁移至 2026-05-08 WORKLOG_01/02 |
| 2026-05-08 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-08.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-08.md) | 稳定性·Hook / 音符结构 |
| 2026-05-09 | [TODAY_WORK_2026-05-09](../docs/archive/TODAY_WORK_2026-05-09.md) | 指针文档。内容见下方 2026-05-09 WORKLOG_01/02 |
| 2026-05-09 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-09.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-09.md) | 运行规范整理 |
| 2026-07-09 | [WORKLOG_03](../docs/archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md) | 确定 Area 结构，验证 BMS 注入可行性 |
| 2026-08-08 | [WORKLOG_04](../docs/archive/WORKLOG_04_CUSTOM_TRACK_PIPELINE_2026-08-08.md) | BMS 解析器实现、专辑结构、封面/难度显示、4 个陷阱 |

## 参考：反编译资料

游戏程序集的类型/成员签名位于仓库根目录的 `decompiled/`（整个文件夹不提交到 git，通过 [scripts/decompile.ps1](../scripts/decompile.ps1) 重新生成）。详细信息请参见 [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md)。
由于没有方法体，“该方法内部具体做什么”必须通过运行时探针或日志确认。
