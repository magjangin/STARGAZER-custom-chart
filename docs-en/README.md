[한국어](../docs/README.md) · [English](README.md) · [日本語](../docs-ja/README.md) · [简体中文](../docs-zh-CN/README.md)

> This is a translation of the Korean document.

# Documentation Index

Documents in this folder fall into three categories depending on their purpose.

| Prefix | Role | Update Policy |
| --- | --- | --- |
| `GUIDE_` | User guide. Read by people using the mod. | Updated when features change |
| `REFERENCE_`, `*_REFERENCE` | Ongoing factual reference (structure / rules / API). | Updated when facts change |
| `WORKLOG_` | Dated measurement and verification logs. Preserves the evidence behind conclusions. | Append-only, never edited |

Because `WORKLOG` aims to **preserve the reasoning available on that day**, it is not edited even if conclusions later change.
Instead, current facts are kept in `GUIDE`/`REFERENCE`, and any overturned conclusions are explicitly noted there.

---

## User Guides

- [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md) — Creating custom songs (albums): `hwa` folder layout, `info.txt`, `savecustomkey/config.txt` settings

## Reference Docs

- [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) — Rules for converting BMS files into game charts (channel/lane mapping, fraction mapping, long notes, extended sound IDs)
- [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md) — Which hook does what from putting a custom track into the song list through playback
- [REFERENCE_ALL_PERFECT.md](REFERENCE_ALL_PERFECT.md) — All-Perfect judgment system architecture and 4-stage hooking (zeroing timing delta, head judgment, result buffer aggregation, UI effects)
- [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) — What the `decompiled/` folder is, what is accurate vs absent, and how to regenerate it
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) — Track metadata structure
- [CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md) — Why IL2CPP cast and wrapper code is needed
- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) — Clarification that this repository does not use native hooks

## Agent Handover (`docs/handover/`)

- [AGENTS.md](../AGENTS.md) — Project hub (target build, invariant rules, build commands, detailed document routing)
- [game-environment.md](../docs/handover/game-environment.md) — Target game version, Steam ACF/Goldberg preservation setup, IL2CPP runtime backend & static analysis assets
- [hooking-targets.md](../docs/handover/hooking-targets.md) — 12-stage core hooking target classes, methods, and patch-type mapping table
- [rationale.md](../docs/handover/rationale.md) — Core design rationale, Save Guard, Dual-Wrapper, caching & multilingual design
- [dead-ends.md](../docs/handover/dead-ends.md) — Record of failed approaches (Dead Ends 1–26)
- [build-and-deploy.md](../docs/handover/build-and-deploy.md) — Build/test/deploy, game update response checklist, live smoke tests, quick troubleshooting map
- [CHANGELOG.md](../CHANGELOG.md) — Version-by-version changelog

## Worklogs (`docs/archive/`)

| Date | Document | Topic |
| --- | --- | --- |
| 2026-05-07 | [TODAY_WORK_2026-05-07](../docs/archive/TODAY_WORK_2026-05-07.md) | Pointer doc. Contents migrated to 2026-05-08 WORKLOG_01/02 |
| 2026-05-08 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-08.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-08.md) | Stabilization & hooking / note structure |
| 2026-05-09 | [TODAY_WORK_2026-05-09](../docs/archive/TODAY_WORK_2026-05-09.md) | Pointer doc. Contents in 2026-05-09 WORKLOG_01/02 below |
| 2026-05-09 | [WORKLOG_01](../docs/archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-09.md), [WORKLOG_02](../docs/archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-09.md) | Operational standards summary |
| 2026-07-09 | [WORKLOG_03](../docs/archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md) | Area structure confirmed, BMS injection feasibility verified |
| 2026-08-08 | [WORKLOG_04](../docs/archive/WORKLOG_04_CUSTOM_TRACK_PIPELINE_2026-08-08.md) | BMS parser implementation, album layout, jacket/difficulty display, 4 pitfalls |

## Note: Decompiled Materials

Type and member signatures from the game assemblies live in `decompiled/` at the repository root (the entire folder is excluded from git and regenerated with [scripts/decompile.ps1](../scripts/decompile.ps1)). See [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) for details.
Method bodies are absent, so "what this method does internally" must be confirmed with runtime probes or logs.
