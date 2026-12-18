[한국어](REFERENCE_ALL_PERFECT.md) · [English](../docs-en/REFERENCE_ALL_PERFECT.md) · [日本語](../docs-ja/REFERENCE_ALL_PERFECT.md) · [简体中文](../docs-zh-CN/REFERENCE_ALL_PERFECT.md)

# 올 퍼펙트 (All-Perfect) 판정 시스템 레퍼런스

식스타 게이트: 스타게이저(Sixtar Gate: STARGAZER, IL2CPP x64)의 판정 파이프라인 구조와 올 퍼펙트(All-Perfect) 조작 로직에 대해 정리합니다.

---

## 1. 개요 및 설계 원칙

리듬 게임에서 키 입력 타이밍을 최고 판정으로 유도할 때, 단순 UI 오버라이드만으로는 최종 결과창의 점수/정확도/랭크(BLUE STAR / 100.00%)에 반영되지 않습니다.
반대로 입력 판정만 바꾸고 결과 버퍼나 위젯 연출을 건드리지 않으면 불일치(FAST/SLOW 연출 발생, 점수 누락)가 일어납니다.

따라서 완벽한 올 퍼펙트 환경을 위해 **4중 연계 후킹(4-Stage Pipeline Patch)** 구조를 적용합니다:

```
[노트 입력 발생]
      │
      ▼
1. JudgementExtension.FromTimeDiffernce (Postfix)
      │ ─> 판정(EJudgements)을 BLUE(0)로 강제
      │ ─> judgeTiming 오차를 0.0f로 제거 (FAST/SLOW 억제)
      ▼
2. JudgementExtension.TryJudgeHead (Postfix)
      │ ─> 롱노트/일반노트 헤드 히트 판정 시 BLUE 고정
      ▼
3. TravelPlayer.INNER_Result.BufferProcess (Prefix)
      │ ─> TickEventData.judge = BLUE 강제 주입
      │ ─> 결과 통계, 누적 점수, 콤보에 100% 최고 판정 집계
      ▼
4. JudgementWidget.Watch (Prefix)
      │ ─> TickEventData.judge = BLUE 강제 주입
      │ ─> 인게임 판정 UI 및 블루 스타(BLUE) 이펙트 연출
```

---

## 2. 세부 후킹 지점 및 RVA 정보

기준 게임 빌드: Steam Build ID `21205351` (게임 버전 `1.0.7.001`, Unity `2022.3.50f1`, x64 `GameAssembly.dll`).

| 번호 | 클래스 / 메서드 | RVA | 네이티브 VA | 패치 방식 | 역할 및 처리 내용 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `Stargazer.Play.Extensions.JudgementExtension.FromTimeDiffernce` | `0x437510` | `0x180437510` | **Postfix** | 입력 시간과 노트 시간차 비교 결과에서 `__result = EJudgements.BLUE`, `judgeTiming = 0.0f`로 덮어씀 |
| **2** | `Stargazer.Play.Extensions.JudgementExtension.TryJudgeHead` | `0x437CC0` | `0x180437CC0` | **Postfix** | 레인의 헤드 노트 판정이 성공(`__result == true`)했을 때 `result = EJudgements.BLUE` 고정 |
| **3** | `Stargazer.Play.TravelPlayer.INNER_Result.BufferProcess` | `0x41A070` | `0x18041A070` | **Prefix** | 판정 이벤트 버퍼 처리 시 `te.judge = EJudgements.BLUE`로 덮어써 최종 결과 점수/콤보 100% 반영 |
| **4** | `Stargazer.Play.Widgets.JudgementWidget.Watch` | `0x41CDD0` | `0x18041CDD0` | **Prefix** | 판정 위젯이 이벤트를 감시할 때 `t.judge = EJudgements.BLUE`로 설정하여 BLUE STAR UI 연출 |

---

## 3. 구현 세부 사항

구현 파일: [`JudgeAllPerfectPatch.cs`](../STARGAZER%20custom%20chart/src/Hooks/Patches/Play/JudgeAllPerfectPatch.cs)

### 3.1 동적 패치 초기화 (`Initialize`) 및 패치 격리
대상 타입(`JudgementExtension`, `TravelPlayer`, `JudgementWidget`)은 컴파일 타임 `typeof` 대신 `StargazerCustomChartMod.ResolveGameType`으로 런타임에 해석합니다(네임스페이스 변경 시 짧은 타입명 폴백 포함). 또한 4개 패치가 각각 독립 `try/catch`로 격리되어 있어, 게임 업데이트로 한 타입이나 메서드가 사라지더라도 나머지 패치는 정상적으로 적용됩니다.
`Initialize`는 아래 세 시점에서 불립니다:
- `ModEntry.OnInitializeMelon()`: 모드 로드 시 1차 초기화
- `ModEntry.OnLateInitializeMelon()`: 늦은 초기화 시점 보강
- `ModEntry.OnSceneWasLoaded()`: 플레이 씬 진입 시 확실한 바인딩 보장

4개가 모두 걸릴 때까지는 **빠진 패치만 다시 시도**하고, 이미 건 패치는 이름(`_patched` 집합)으로 기록해 다시 걸지 않습니다.
4개가 모두 걸린 뒤에는 `Initialize`가 바로 반환합니다. 일부만 걸렸다면 로그에
`[JudgePatch] 올 퍼펙트 패치가 N/4개만 적용됐습니다` 경고가 남고, 다음 호출에서 재시도합니다.
(이전에는 성공 개수와 무관하게 첫 호출 뒤 `_initialized`를 켜서, 일부가 실패해도 재시도하지 않았습니다.)

### 3.2 중첩 클래스(Nested Type), 시그니처 대체 해석, 위치 기반 바인딩
- `TravelPlayer+INNER_Result`는 `ResolveGameType` 또는 `PatchResolutionLogic.ResolveNestedType`으로 조회하며, 이름이 바뀌었을 때는 `Result`를 포함하는 **유일한** 중첩 타입으로만 폴백합니다.
- 각 타깃 메서드는 `PatchResolutionLogic.ResolveMethodByShortSignature`를 통해 3단계로 안전하게 해석합니다:
  1. 정확 이름(예: `FromTimeDiffernce` 및 오타 수정 대비 `FromTimeDifference`) + 반환/파라미터 짧은 타입명 및 `ref` 여부 일치
  2. 선호 이름 조각(`TimeDiffer`, `JudgeHead`, `Buffer`, `Watch`) + 반환/파라미터 시그니처가 일치하는 **유일** 후보
  3. 반환/파라미터 시그니처가 일치하는 **유일** 후보 (대체 해석 발생 시 `[JudgePatch][resolve]` 경고 출력)
- 4개 훅 핸들러는 파라미터 이름(`judgeTiming`, `result`, `te`, `t`) 대신 Harmony **위치 기반 바인딩(`__0`, `__2`)**을 사용하여 파라미터 이름 변경이나 메타데이터 스트립에 영향을 받지 않습니다.
- ⚠️ `FromTimeDiffernce`/`TryJudgeHead`는 `JudgementExtension`의 **인스턴스 메서드**입니다(`dump.cs`: `private EJudgements FromTimeDiffernce(...)`, `public bool TryJudgeHead(...)`). 탐색 플래그는 `JudgementExtensionMethodFlags`(`Instance | Static`)를 씁니다. 2026-11-19 리팩터에서 `Static`만 넘겨 두 훅이 조용히 빠졌고(`[Health] 올 퍼펙트 판정: 일부 (2/4)`), 같은 날 실기 로그로 발견해 복구했습니다. 핸들러는 `__result`와 위치 바인딩만 쓰므로 정적/인스턴스 어느 쪽이든 동작합니다.

### 3.3 커스텀 곡 전용 필터 (`SaveGuardLogic.ShouldApplyAllPerfect`) 및 열거형 안전 검증
4개 훅 핸들러는 매 호출마다 `SaveGuardLogic.ShouldApplyAllPerfect`를 통해 판정 적용 여부를 결정합니다:
- `CustomConfig.AllPerfect == true`여야 동작합니다.
- `CustomConfig.AllPerfectCustomOnly == true`(기본값)이면 `StargazerCustomChartMod.IsCustomChartPlayActive && StargazerCustomChartMod.CurrentPlayAlbum is not null`일 때만 올 퍼펙트를 적용해 공식 수록곡은 정상 판정으로 플레이할 수 있습니다.
- `AllPerfectCustomOnly == false`로 공식 곡에도 적용할 경우 `TrackRecordSaveGuardPatch`가 공식 기록 저장을 차단합니다.
- `Initialize` 시 `EJudgements.BLUE`의 런타임 정수 값을 1회 검증하고(v1.2.27부터는 `ResolveGameType`이 고른 열거형이 컴파일 시 인터롭 `EJudgements`와 같은 타입인지도 함께 확인) 게임 업데이트로 열거형 순서가 밀렸을 때 잘못된 판정 값을 쓰지 않고 패치를 안전하게 비활성화합니다. 또한 이미 로드된 어셈블리에 대한 씬 전환마다의 중복 리플렉션 탐색을 어셈블리 수 변화 시에만 재시도하도록 최적화했습니다.

---

## 4. 모드 설정 연동 (`CustomConfig`) 및 무(無)패치 최적화

- **설정 파일 경로**: `savecustomkey/config.txt`
- **설정 키**:
  - `AllPerfect` (기본값: `false`)
  - `AllPerfectCustomOnly` (기본값: `true` — 커스텀 곡에서만 적용. `false`로 공식 곡에도 적용할 경우 `TrackRecordSaveGuardPatch`가 공식 기록 저장을 차단해 랭킹 오염을 방지합니다.)
- **지원 형식**: `true/false`, `1/0`, `on/off`, `yes/no`, `켜기/끄기`, `사용/사용안함`, `是/否`, `开/关`

`FromTimeDiffernce`, `TryJudgeHead`, `BufferProcess`, `Watch` 4개 메서드는 노트 판정마다 호출되는 핫패스입니다.
설정은 게임 시작 시 1회만 읽으므로, `AllPerfect=false`이면 `Initialize`에서 **아예 Harmony 패치를 걸지 않고** `HookHealth.ReportDisabled("올 퍼펙트 판정", "설정으로 꺼짐")`만 기록하여 런타임 트램펄린 오버헤드를 0으로 유지합니다.
