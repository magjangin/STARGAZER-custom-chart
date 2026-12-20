[한국어](README.md) · [English](../docs-en/README.md) · [日本語](../docs-ja/README.md) · [简体中文](../docs-zh-CN/README.md)

# 문서 인덱스

이 폴더의 문서는 성격에 따라 세 종류로 나뉩니다.

| 접두어 | 성격 | 갱신 방식 |
| --- | --- | --- |
| `GUIDE_` | 사용자용 사용법. 모드를 쓰는 사람이 읽는다. | 기능이 바뀌면 갱신 |
| `REFERENCE_`, `*_REFERENCE` | 지속적으로 참조하는 사실 정리(구조/규칙/API). | 사실이 바뀌면 갱신 |
| `WORKLOG_` | 특정 날짜의 실측·검증 기록. 결론에 이른 근거를 남긴다. | 추가만 하고 고치지 않음 |

`WORKLOG`는 **그날의 판단 근거를 보존하는 것이 목적**이므로 나중에 결론이 바뀌어도 수정하지 않습니다.
대신 최신 상태는 `GUIDE`/`REFERENCE`에 반영하고, 뒤집힌 결론이 있으면 그쪽에 명시합니다.

---

## 사용자 가이드

- [GUIDE_CUSTOM_ALBUM.md](GUIDE_CUSTOM_ALBUM.md) — 커스텀 곡(앨범) 만들기: `hwa` 폴더 구성, `info.txt`, `savecustomkey/config.txt` 설정

## 참조 문서

- [REFERENCE_BMS_CONVERSION.md](REFERENCE_BMS_CONVERSION.md) — BMS 파일을 게임 차트로 바꾸는 규칙(채널·레인 매핑, 분수 매핑, 롱노트, 확장 사운드 ID)
- [REFERENCE_CUSTOM_TRACK_PIPELINE.md](REFERENCE_CUSTOM_TRACK_PIPELINE.md) — 커스텀 트랙이 목록에 뜨고 재생되기까지 어떤 훅이 무엇을 하는지
- [REFERENCE_ALL_PERFECT.md](REFERENCE_ALL_PERFECT.md) — 올 퍼펙트(All-Perfect) 판정 시스템 구조 및 4중 후킹(시간차 오차 제거, 헤드 판정, 결과 버퍼 집계, UI 연출)
- [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md) — `decompiled/` 폴더가 무엇인지, 무엇이 정확하고 무엇이 없는지, 재생성 방법
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) — 트랙 메타데이터 구조
- [CAST_AND_WRAPPER_CODE_REFERENCE.md](CAST_AND_WRAPPER_CODE_REFERENCE.md) — IL2CPP 캐스트/래퍼 코드가 왜 필요한지
- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) — 이 저장소는 네이티브 훅을 쓰지 않는다는 설명

## 에이전트 인수인계 (`docs/handover/`)

- [AGENTS.md](../AGENTS.md) — 프로젝트 허브(대상 빌드, 불변 규칙, 빌드 명령, 상세 문서 라우팅)
- [game-environment.md](handover/game-environment.md) — 대상 게임 버전, Steam ACF/Goldberg 보존 환경, IL2CPP 런타임 백엔드·정적 분석 자산
- [hooking-targets.md](handover/hooking-targets.md) — 12단계 핵심 후킹 타깃 클래스·메서드·패치 유형 매핑 표
- [rationale.md](handover/rationale.md) — 핵심 설계 의도, Save Guard, 이중래퍼, 캐싱·다국어 설계
- [dead-ends.md](handover/dead-ends.md) — 실패한 접근법(Dead Ends 1~27) 기록
- [build-and-deploy.md](handover/build-and-deploy.md) — 빌드·테스트·배포, 게임 업데이트 대응 체크리스트, 실기 스모크 테스트, 빠른 트러블슈팅 맵
- [CHANGELOG.md](../CHANGELOG.md) — 버전별 변경 이력

## 작업 일지 (`docs/archive/`)

| 날짜 | 문서 | 주제 |
| --- | --- | --- |
| 2026-05-07 | [TODAY_WORK_2026-05-07](archive/TODAY_WORK_2026-05-07.md) | 포인터 문서. 내용은 2026-05-08 WORKLOG_01/02로 이관됨 |
| 2026-05-08 | [WORKLOG_01](archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-08.md), [WORKLOG_02](archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-08.md) | 안정화·후킹 / 노트 구조 |
| 2026-05-09 | [TODAY_WORK_2026-05-09](archive/TODAY_WORK_2026-05-09.md) | 포인터 문서. 내용은 아래 2026-05-09 WORKLOG_01/02 |
| 2026-05-09 | [WORKLOG_01](archive/WORKLOG_01_STABILITY_AND_HOOKS_2026-05-09.md), [WORKLOG_02](archive/WORKLOG_02_NOTE_RUNTIME_FINDINGS_2026-05-09.md) | 운영 기준 정리 |
| 2026-07-09 | [WORKLOG_03](archive/WORKLOG_03_AREA_STRUCTURE_AND_BMS_INJECTION_2026-07-09.md) | Area 구조 확정, BMS 주입 가능성 검증 |
| 2026-08-08 | [WORKLOG_04](archive/WORKLOG_04_CUSTOM_TRACK_PIPELINE_2026-08-08.md) | BMS 파서 구현, 앨범 구조, 자켓/난이도 표시, 함정 4건 |

## 참고: 디컴파일 자료

게임 어셈블리의 타입/멤버 시그니처는 저장소 루트의 `decompiled/`에 있습니다(폴더 전체가 git에 올라가지 않으며,
[scripts/decompile.ps1](../scripts/decompile.ps1)로 재생성합니다). 자세한 내용은 [REFERENCE_DECOMPILED.md](REFERENCE_DECOMPILED.md)를 보세요.
메서드 본문은 없으므로 "이 메서드가 내부에서 뭘 하는가"는 런타임 프로브나 로그로 확인해야 합니다.
