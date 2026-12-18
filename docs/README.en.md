[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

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

- [GUIDE_CUSTOM_ALBUM.en.md](GUIDE_CUSTOM_ALBUM.en.md) — Creating custom songs (albums): `hwa` folder layout, `info.txt`, `savecustomkey/config.txt` settings

## Reference Docs

- [REFERENCE_BMS_CONVERSION.en.md](REFERENCE_BMS_CONVERSION.en.md) — Rules for converting BMS files into game charts (channel/lane mapping, fraction mapping, long notes, extended sound IDs)
- [REFERENCE_CUSTOM_TRACK_PIPELINE.en.md](REFERENCE_CUSTOM_TRACK_PIPELINE.en.md) — Which hook does what from putting a custom track into the song list through playback
- [REFERENCE_ALL_PERFECT.en.md](REFERENCE_ALL_PERFECT.en.md) — All-Perfect judgment system architecture and 4-stage hooking (zeroing timing delta, head judgment, result buffer aggregation, UI effects)
- [REFERENCE_DECOMPILED.en.md](REFERENCE_DECOMPILED.en.md) — What the `decompiled/` folder is, what is accurate vs absent, and how to regenerate it
- [TRACK_METADATA_REFERENCE.en.md](TRACK_METADATA_REFERENCE.en.md) — Track metadata structure
- [CAST_AND_WRAPPER_CODE_REFERENCE.en.md](CAST_AND_WRAPPER_CODE_REFERENCE.en.md) — Why IL2CPP cast and wrapper code is needed
- [NATIVE_HOOKS_CLARIFICATION.en.md](NATIVE_HOOKS_CLARIFICATION.en.md) — Clarification that this repository does not use native hooks

## Agent Handover (`docs/handover/`)

- [AGENTS.md](../AGENTS.md) — Project hub (target build, invariant rules, build commands, detailed document routing)
- [game-environment.md](handover/game-environment.md) — Target game version, Steam ACF/Goldberg preservation setup, IL2CPP runtime backend & static analysis assets
- [hooking-targets.md](handover/hooking-targets.md) — 12-stage core hooking target classes, methods, and patch-type mapping table
- [rationale.md](handover/rationale.md) — Core design rationale, Save Guard, Dual-Wrapper, caching & multilingual design
- [dead-ends.md](handover/dead-ends.md) — Record of failed approaches (Dead Ends 1–26)
- [build-and-deploy.md](handover/build-and-deploy.md) — Build/test/deploy, game update response checklist, live smoke tests, quick troubleshooting map
- [CHANGELOG.md](../CHANGELOG.md) — Version-by-version changelog

## Worklogs (`docs/archive/`)

| Date | Document | Topic |
| --- | --- | --- |
| 2026-05-07 | [TODAY_WORK_2026-05-07](archive/TODAY_WORK_2026-05-07.md) | Pointer doc. Contents migrated to 2026-05-08 WORKLOG_01/02 |
| 2026-05-08 | [WORKLOG_01](archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-08.md), [WORKLOG_02](archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-08.md) | Stabilization & hooking / note structure |
| 2026-05-09 | [TODAY_WORK_2026-05-09](archive/TODAY_WORK_2026-05-09.md) | Pointer doc. Contents in 2026-05-09 WORKLOG_01/02 below |
| 2026-05-09 | [WORKLOG_01](archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-09.md), [WORKLOG_02](archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-09.md) | Operational standards summary |
| 2026-07-09 | [WORKLOG_03](archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md) | Area structure confirmed, BMS injection feasibility verified |
| 2026-08-08 | [WORKLOG_04](archive/WORKLOG_04_CUSTOM_TRACK_PIPELINE_2026-08-08.md) | BMS parser implementation, album layout, jacket/difficulty display, 4 pitfalls |

## Note: Decompiled Materials

Type and member signatures from the game assemblies live in `decompiled/` at the repository root (the entire folder is excluded from git and regenerated with [scripts/decompile.ps1](../scripts/decompile.ps1)). See [REFERENCE_DECOMPILED.en.md](REFERENCE_DECOMPILED.en.md) for details.
Method bodies are absent, so "what this method does internally" must be confirmed with runtime probes or logs.
