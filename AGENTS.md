# Sixtar Gate: STARGAZER Custom Chart (AGENTS.md)

식스타 게이트: 스타게이저(`Sixtar Gate: STARGAZER`)용 MelonLoader(`v0.7.5`, `net6.0`, Unity `2022.3.50f1` x64 IL2CPP) 커스텀 BMS 채보·음원·자켓 주입 및 영구 보존 모드입니다.
- **Steam App ID**: `3446490` / **Steam Build ID**: `21205351` (Depot `3446491`, Manifest `9032179953170623906`, 게임 `1.0.7.001`)
- **검증 상태**: xUnit(`net8.0`) + `bodycheck`(`net8.0` 도구가 모드 본체를 `net6.0` 참조로 컴파일 검사) + 실기 스모크/플레이 검증 완료 (상세: [CHANGELOG.md](CHANGELOG.md))

> **게시 대기 (2027-01-02):** `v1.9.1`은 코드만 `main`에 있다. 빌드와 오프라인 시험은 통과했지만 게임 점검을 못 해서 태그·릴리스·설치본 교체를 하지 않았다. 지금 게시본은 `v1.9.0`이다. 게임 점검을 통과한 DLL을 다시 빌드하지 말고 그대로 게시한 뒤 이 줄을 지울 것.

## 핵심 불변 규칙 (Always-On Invariants · Do-Not-Touch 보호 구역)

1. **고정 빌드 & 일관성 유지**: `GameVersionLogic.PinnedSteamBuildId`(`21205351`)와 본 문서의 Steam App/Build ID는 항상 일치시켜야 하며(`RepositoryConsistencyTests` 강제), Steam `.acf` 파일은 에이전트가 임의로 수정하지 않는다.
2. **오프라인 영구 보존**: Goldberg Emulator(`SteamInternal_SteamAPI_Init` 지원 7.3MB `steam_api64.dll` + `steam_appid.txt`) 구성을 유지하며 일반 1.6MB 릴리즈로 교체하지 않는다.
3. **IL2CPP 포인터 식별 & 생존 가드**: 커스텀 곡/패턴 동일성은 `TrackID`/`ReferenceEquals`가 아닌 `IntPtr`(`Il2CppObjectBase.Pointer`)로 판정하고, 객체 경계에서는 `UnwrapAliveIl2Cpp`로 `Pointer != IntPtr.Zero` 및 `UnityEngine.Object` 파괴 여부를 함께 검증한다.
4. **런타임 할당·I/O 제약**: `STARGAZER custom chart/src/` 런타임 경로에는 `System.Linq`를 사용하지 않으며(`System.Linq.Expressions`만 예외, 테스트로 고정), 외부 파일 읽기는 `FileShare.ReadWrite | FileShare.Delete`를 허용한다.
5. **기록 보호 & 무(無)패치 원칙**: 커스텀 곡 플레이 결과 및 공식 곡 `AllPerfect`/`AutoPlay` 시 `SaveTrackRecord` 저장을 반드시 차단(fail-closed)하고, 비활성 기능(`AllPerfect`/`UnlockAll`/`NoteMotion`)은 패치하지 않는다.
6. **후킹·폴백·초기화 안전**: 공유 제네릭(`Action<T>.Invoke`) 및 타입 전체 일괄 후킹을 금지하고(화이트리스트·단일 Phase만), 정적 설정·로거 연결은 `OnEarlyInitializeMelon`에서 수행한다.
7. **릴리스·버전 관리 & 텍스트 위생**: GitHub 릴리스에는 zip 대신 빌드된 `.dll` 파일 자체를 개별 에셋으로 첨부하고(2026-12-01 사용자 지시), 패치 번호(`z`)가 50 이상을 넘어가면 마이너 번호(`y`)를 올리고 패치를 `0`으로 초기화한다(2026-12-16 사용자 지시). 커밋 전 `python scripts/check_text_hygiene.py`로 UTF-8·제어 문자·BiDi/C1/파일 중간 BOM을 검사한다.

## 빌드 · 테스트 · 실행

- **빌드**: `dotnet build -c Release` 또는 `.\build.bat Release`
- **단위 테스트**: `dotnet test "STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj" -c Release`
- **net6 검사 & 텍스트 위생**: `dotnet run --project tools/bodycheck -c Release` / `python scripts/check_text_hygiene.py`
- **실기 자동 점검(약 2분, 무음)**: `python tools/playtest/run.py --dll "<시험할 DLL>"` — 연음·변박·변속·정지가 섞인 시험 곡을 게임 안에서 자동 연주해 노트 시각을 계산값과 대조하고, 끝나면 시험 곡·설정을 되돌린다. v1.9.0부터 진행은 모드 안의 `src/Core/SmokeTest.cs`가 하고 스크립트는 `config.txt`에 `SmokeTest=true`만 켠다(v1.9.0 2027-01-02 PASS: 노트 183개, 시각 오차 최대 0.013ms, 시험 곡 없이 켠 실제 곡 576노트도 PASS. v1.8.14 2027-01-01 게시 전 PASS: 노트 183개, 시각 오차 최대 0.013ms. v1.8.8 2026-12-30 MelonLoader 0.7.5에서 게시 전 PASS: 노트 183개, 시각 오차 최대 0.013ms. v1.8.7 2026-12-29 게시 전 PASS: 노트 183개, 시각 오차 최대 0.013ms. v1.8.6 2026-12-28 게시 전 PASS: 노트 183개, 시각 오차 최대 0.013ms. v1.8.5에서는 다른 모드의 이름 `홀드 시작`·`hihat_1 홀드 시작`으로 적은 롱노트 10개도 게임 안에서 `StargazerLongNote`로 나왔고 판정 수·길이가 `hold 시작`과 같음. v1.8.4 2026-12-27, 전각 설정값 `ｔｒｕｅ`와 맥 부속 파일 `._hwa2.bms`를 섞어 넣고 PASS: 183노트, 최대 오차 0.013ms). 해석기만 따로 대조: 무작위 채보 7,700개를 따로 만든 기준 계산과 비교해 차이 0.00ms, 공식 채보 168개(노트 55,406개) 왕복에서 빠진 노트 0개·최대 0.77ms
- **릴리스**: `.\tools\release.ps1` (태그·GitHub 릴리스 생성은 `-Publish`, `local` 백업 미러 리모트가 있으면 `main`·태그도 함께 푸시)
- **배포 경로**: `H:\steam\steamapps\common\Sixtar Gate STARGAZER\Mods\STARGAZER custom chart.dll` (실기 로그: `MelonLoader\Latest.log`)

## 상세 문서 라우팅 (docs/handover/)

| 문서 | 언제 읽는가 |
|---|---|
| [game-environment.md](docs/handover/game-environment.md) | 대상 게임 버전, Steam ACF/Goldberg 보존 환경, IL2CPP 런타임 백엔드·정적 분석 스크립트를 볼 때 |
| [hooking-targets.md](docs/handover/hooking-targets.md) | 12단계 후킹 타깃 클래스·메서드·패치 유형 및 구현 파일 매핑 표를 볼 때 |
| [rationale.md](docs/handover/rationale.md) | Starting Point 클론 주입, IntPtr 매핑, Save Guard, 이중래퍼, HookHealth, 캐싱·다국어 설계를 볼 때 |
| [dead-ends.md](docs/handover/dead-ends.md) | IL2CPP 람다 후킹, 에셋, Save Guard, 인코딩, BGA/일시정지 등 실패했던 접근법(Dead Ends 1~30)을 피할 때 |
| [build-and-deploy.md](docs/handover/build-and-deploy.md) | 전체 빌드·테스트·릴리스 절차, 게임 업데이트 대응 체크리스트, 실기 스모크 테스트, 트러블슈팅 맵 |
| [docs/README.md](docs/README.md) | 기타 기술 레퍼런스(`docs/REFERENCE_*.md`) 및 문서 색인 |
| [REFERENCE_ALL_PERFECT.md](docs/REFERENCE_ALL_PERFECT.md) | 올 퍼펙트 판정 4개 훅 상세 레퍼런스 |
| [README.md](README.md) · [CHANGELOG.md](CHANGELOG.md) | 사용자 소개 및 버전별 변경 이력 |
