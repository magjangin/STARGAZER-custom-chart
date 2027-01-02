# STARGAZER — 빌드 및 배포 워크플로

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

---

## 빌드 및 배포 워크플로

- **솔루션 / 프로젝트**: `STARGAZER custom chart.slnx` / `STARGAZER custom chart/STARGAZER custom chart.csproj`
- **테스트 프로젝트**: `STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj` (`net8.0` xUnit, 게임 DLL 불필요)
- **독립 도구 프로젝트** (`.slnx` 외부): `tools/bodycheck/bodycheck.csproj` (`net8.0`)
- **타깃 프레임워크**: `.NET 6.0` (`net6.0`, 모드 본체) / `.NET 8.0` (`net8.0`, 단위 테스트·도구)
- **빌드 및 테스트 명령**:
  ```powershell
  .\build.bat Release
  dotnet test "STARGAZER custom chart.Tests/STARGAZER custom chart.Tests.csproj" -c Release
  ```
- **모드 본체 net6 컴파일 검사 (게임 DLL 불필요, CI 연동)**: `dotnet run --project tools/bodycheck -c Release` (`--self-test`로 검사기 자체 확인, `--interop "<게임>\MelonLoader\Il2CppAssemblies"`로 로컬 전체 검사). 단위 테스트(net8)는 통과하는데 본체(net6)만 깨지는 Dead End 17 유형과 모드 내부 오타를 CI에서 잡는다. 게임 인터롭에 걸린 오류는 거르므로 게임 API 이름 검사는 못 한다(PC 빌드 몫).
- **저장소 일관성 테스트 (단위 테스트에 포함)**: `RepositoryConsistencyTests`가 AGENTS.md §1의 Steam App ID·Build ID와 `GameVersionLogic` 상수가 같은지, CHANGELOG의 `## [x.y.z]` 제목이 중복 없이 내림차순이고 맨 위가 csproj `<Version>`과 같은지 본다. 고정 빌드를 바꾸거나 버전을 올릴 때 한쪽만 고치면 여기서 걸린다.
- **텍스트 위생 검사 (CI·release.ps1 연동)**: `python scripts/check_text_hygiene.py` — git이 추적하는 소스·문서가 UTF-8인지, 탭·CR·LF 외의 C0 제어 문자/DEL이 없는지 본다. 셸 heredoc으로 문서를 고치다 `\a`가 BEL(0x07)로 들어간 사고(v1.2.26 수정)의 재발 방지용. v1.5.0부터 C1 제어 문자(U+0080~U+009F, 인코딩 오인 흔적)·BiDi 서식 문자(Trojan Source)·파일 중간 U+FEFF와 확장자 없는 `.gitignore`/`.gitattributes`/`.editorconfig`도 검사한다. 걸리면 `파일:줄:열: 제어 문자 U+XXXX`(또는 `C1 제어 문자`/`보이지 않는 서식 문자`)로 위치를 알려 준다.
- **릴리즈 (`tools/release.ps1`, 게임 설치 PC에서 실행 — 빌드에 게임 DLL이 필요해 GitHub Actions에서는 불가)**:
  ```powershell
  .\tools\release.ps1            # 버전 일치 확인 + Release 빌드(SkipDeploy) + 단위 테스트 + bodycheck(인터롭 포함) + 텍스트 위생 검사 → dist\STARGAZER custom chart.dll, 노트 초안
  .\tools\release.ps1 -Publish   # 위 + main=origin/main·깨끗한 트리 확인 → 태그 v<버전> 푸시 → gh release create
  ```
  네이티브 명령 성공 여부는 종료 코드로만 본다(`Invoke-Native` / `Invoke-GitQuery`로 PS 5.1 stderr 중단·오프라인 dry-run·기존 로컬 태그 삭제 방지 처리). 태그 푸시 후 릴리즈 생성만 실패하면 스크립트가 출력하는 `gh release create …` 명령으로 마무리. 버전 기준은 csproj `<Version>`이며 `Properties/AssemblyInfo.cs` `MelonInfo`·`CHANGELOG.md` `## [<버전>]`이 다르면(또는 CHANGELOG 항목이 비어 있으면) `-Publish` 시 중단한다. 이미 있는 태그면 중단하므로 먼저 세 곳의 버전을 올릴 것. DLL 파일을 그대로 올린다. 배포 복사를 건너뛰려면 `-p:SkipDeploy=true`. `-Publish`는 `local` 리모트(로컬 백업 미러 `H:\local-repos\*.git`)가 있으면 origin 태그 푸시 직후 `main`과 새 태그 `refs/tags/v<버전>`도 거기에 푸시한다(풀코스 4회차~, 실패해도 경고만 남기고 릴리즈는 계속 — 경고의 수동 명령으로 마무리). 오프라인 dry-run의 `git fetch` 실패도 `Invoke-GitQuery`로 경고 후 계속한다(예전 `git fetch … 2>$null`은 PS 5.1 + `$ErrorActionPreference='Stop'`에서 stderr 한 줄로 스크립트가 멈췄음 — Dead End 26).
- **배포 산출물 위치**:
  - `STARGAZER custom chart\bin\Release\net6.0\STARGAZER custom chart.dll`
  - 배포 경로: `H:\steam\steamapps\common\Sixtar Gate STARGAZER\Mods\STARGAZER custom chart.dll`
- **로그 확인**:
  - `H:\steam\steamapps\common\Sixtar Gate STARGAZER\MelonLoader\Latest.log`
  - 게임 업데이트 후 첫 확인 순서: `[Health][CRITICAL]`/`[HookPatch][table]`(Error) → `[HookPatch][attr] target not found` → `[HookPatch][resolve]`(대체 해석 발생) → `[DualWrapper]` → `[FocusedTrackViewerProbe]` → `[Health]`.
  - 실기 자동 점검: `python tools/playtest/run.py` — 모드 안의 `src/Core/SmokeTest.cs`(설정 `SmokeTest=true`일 때만, v1.9.0부터. 그 전에는 따로 넣던 `Driver.cs`)가 타이틀 → 곡 선택 → 자동 연주 → 결과 화면을 게임 함수로 넘기고, `run.py`가 시험 곡을 만들어 노트 시각을 따로 계산한 값과 비교한다(2026-12-24, v1.7.0: 183개 오차 0.013ms 이내).
  - 실기 스모크 테스트(에이전트용): 게임 exe를 직접 실행 → `Latest.log`에 `Registered mono type MelonLoader.Support`가 찍힌 뒤 몇 초 기다려 `[Health]` 요약을 읽고 프로세스 종료. 골드버그라 Steam 클라이언트를 거치지 않는다.
    - 창 없이 부팅만 확인하려면 `-batchmode -nographics --melonloader.hideconsole`로 띄운다(2026-12-22 확인: 훅·`[Health]`·프리로드까지 그대로 진행됨). 소리는 나므로 볼륨 믹서에서 그 프로세스를 음소거할 것.
    - ⚠️ `Latest.log`는 실행마다 같은 이름으로 덮어써지고 Windows 파일 터널링 때문에 `CreationTime`도 이전 값이 유지된다. 실행 직후 폴링하면 **지난 실행의 로그**에서 `Registered mono type`을 찾아 너무 일찍 종료할 수 있다(2026-11-26 실측). 실행 전에 `Latest.log`를 지우거나 이름을 바꾸고, 새 파일에 `[Health] 훅 상태 요약`이 나올 때까지 기다릴 것. `MelonLoader\Logs\`에 실행별 사본도 남는다.
- **게임 업데이트 대응 체크리스트** (순서대로):
  1. Steam 자동 업데이트가 걸렸다면 `[Health] GameAssembly.dll / global-metadata.dat 이(가) 지난 실행과 다릅니다` 및 `[Health] Steam BuildID … 가 고정 빌드 … 와 다릅니다` 경고가 뜬다. 고정 빌드(Build ID `21205351`)라면 `고정 빌드와 일치합니다`가 떠야 정상. `[Health][CRITICAL]`이나 `[HookPatch][table]` Error가 있으면 그것부터 고칠 것.
  2. 로그에서 `[HookPatch][attr] target not found` → `[HookPatch][resolve]`(대체 해석) → `[DualWrapper]` → `[FocusedTrackViewerProbe]` → `[Health]` 요약 순으로 본다.
  3. `[Health]` 가 "일부/실패"면 해당 기능의 `PatchSpec`(PatchTargetSupport.cs) 또는 수동 패치 대상 이름을 `dump_game_reference` 등으로 재확인.
  4. 인터롭 어셈블리(`MelonLoader\Il2CppAssemblies\`)가 재생성됐으면 빌드부터 다시 해서 컴파일 오류(타입/멤버 이동)를 확인. 수동 패치 3종(Judge·UnlockAll·FocusedTrackViewer)은 타입 해석을 `ResolveGameType`으로 하지만, Judge/UnlockAll 핸들러 시그니처가 `EJudgements`/`TickEventData`/`ELockType`을 직접 참조하므로 해당 enum/이벤트 타입이 이동·삭제되면 여기서 먼저 깨진다.
  5. 커스텀 곡을 실제로 1곡 플레이해 `[BmsInject] 완료`, `[SaveGuard]`, `[CustomLevel][Result]` 확인.
- **알려진 한계 (BGM 첫 로드 실패, 2026-11-23 감사)**: 커스텀 음원 디코딩이 처음 실패하면 그 사이 대기열에 있던 콜백은 `null` AudioClip을 받는다(원본 로더는 이미 `return false`로 건너뜀). 이후 요청은 `CustomBgmFailedCache`로 원본(공식 Starting Point 음원)에 위임된다. 원본 재호출 폴백(우회 플래그 + `__originalMethod.Invoke`)은 실기 검증 수단이 없어 보류 — `[CustomBgm] 커스텀 BGM 로드에 실패했습니다` 로그가 보이면 음원 파일(ogg/mp3/wav)부터 확인할 것. v1.2.32부터는 Ogg Opus·FLAC을 디코딩 전에 걸러(`AudioFormatLogic.Sniff`) 콜백을 걸지 않고 바로 원본으로 위임하므로, 이 경로의 `null` 콜백은 "형식은 맞는데 Unity가 디코딩에 실패한" 경우만 남는다. 확장자만 바꾼 AAC/M4A는 Windows Unity 디코딩 여부를 실기로 확인하지 못해 막지 않고(`AudioFormatLogic.DescribeUncertain`) 경고만 남기므로, 이 경로에 들어갈 수 있다 — `[CustomBgm] … AAC/M4A(MP4) 형식입니다` 경고 뒤 로드 실패가 보이면 변환이 답이다.
- **알려진 한계**: `JudgeAllPerfectPatch`/`TrackUnlockAllPatch`의 `Initialize()`는 `ResolveGameType`으로 런타임 해석·격리되지만, 개별 훅 핸들러 시그니처는 `EJudgements`/`TickEventData`/`ELockType`을 직접 참조한다. 인터롭에서 해당 enum/이벤트 타입이 이동·삭제되면 재빌드 시 컴파일 오류로 드러난다. 재빌드 없이 실행해 `ResolveGameType`이 짧은 이름 폴백으로 다른 `EJudgements`/`ELockType`을 고르면(v1.2.27~) 값 검증 전에 타입 동일성부터 확인해 올 퍼펙트 전체 / LockType 패치 2개를 건너뛰고 `[JudgePatch]`·`[UnlockAllPatch]` 경고를 남긴다.
- **빠른 트러블슈팅 인수인계 맵 (증상 → 로그 태그 → 확인할 파일)**:
  - **커스텀 곡이 목록에 안 뜸** → `[Album]`, `[TrackSelector.Set]` → `src/Custom/CustomAlbumRegistry.cs`, `src/Hooks/Support/TrackSelector/TrackSelectorHookSupport.cs`, `TrackSelectorCloningSupport.cs`, `CustomTrackInjectionLogic.cs` (재진입 때 `재사용 N`이 앨범 수와 같고 `현재 트랙 수`가 늘지 않아야 정상)
  - **자켓/BGM/프리뷰가 원본으로 나옴** → `[CustomJacket]`, `[CustomBgm]` → `src/Hooks/Support/Visual/CustomJacketSupport.cs`, `src/Hooks/Support/Sound/CustomBgmSupport.cs`
  - **BMS 채보가 주입되지 않음** → `[HookPatch][resolve]`, `[DualWrapper]`, `[NoteProbe]`, `[BmsInject]`(완료 로그의 `notesFailed`가 0이 아니거나 `레인 UID를 N개만`/`Area N개를 … 넣지 못했습니다` 경고면 생성 경로 문제) → `src/Hooks/Support/Common/HookInvocationSupport.cs`, `src/Probes/Notes/HookNoteProbes.cs`, `HookNoteProbes.BmsInject.cs`
  - **난이도 숫자가 원본으로 표시됨** → `[FocusedTrackViewerProbe]`, `[CustomLevel]` → `src/Probes/Track/FocusedTrackViewerProbe.cs`, `src/Hooks/Support/LevelSelector/LevelSelectorDisplaySupport.cs`
  - **공식 기록 오염/저장 차단 이상** → `[SaveGuard]`, `[Health][CRITICAL]`, `[HookPatch][resolve] … 시그니처 탐색` → `src/Hooks/Patches/UserData/TrackRecordSaveGuardPatch.cs`, `SaveGuardLogic.cs`, `PatchTargetSupport.Resolution.cs`(`ResolveTargetMethodByTypeScan`), `PatchTargetSupport.TypeLookup.cs` (`트랙 불일치` 경고가 반복되면 결과 데이터의 `PlayTrack`이 주입 객체와 다른 포인터인지부터 확인)
  - **올 퍼펙트 / 전곡 해금 / 오토플레이 미동작** → `[JudgePatch]`, `[UnlockAllPatch]`, `[PlayerBaseAutoPlay]`, `[Health]` → `JudgeAllPerfectPatch.cs`, `TrackUnlockAllPatch.cs`, `HookInvocationSupport.cs`, `HookHealth.cs` (올 퍼펙트 2/4면 Dead End 13 — static/instance 플래그부터)
  - **업데이트 경고가 거짓으로 뜸 / 안 뜸** → `[Health]` → `src/Core/GameVersionLogic.cs`(비교 규칙), `HookHealth.CheckBinaryFingerprint`/`CheckSteamBuild`, `savecustomkey/.game-fingerprint`
- **GitHub 릴리스 배포 규칙**:
  - **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
  - 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)
  - **버전 관리 규칙 (SemVer 마이너 승격)**: 패치 번호(`x.y.z`의 `z`)가 50 이상을 넘어가면 마이너 번호(`y`)를 올리고 패치를 `0`으로 초기화한다(예: `1.2.74` → `1.3.0`). (2026-12-16 사용자 지시)
- **런타임 할당·I/O·생존 가드 규칙**:
  - `STARGAZER custom chart/src/` 런타임 경로에는 `System.Linq`를 두지 않으며(식 트리 컴파일용 `System.Linq.Expressions`만 예외, `RuntimeSrc_DoesNotUseSystemLinq` 테스트로 고정), 외부 파일 읽기는 `FileShare.ReadWrite | FileShare.Delete`를 허용한다.
  - IL2CPP·Unity 객체 경계에서는 `UnwrapAliveIl2Cpp`로 `Pointer != IntPtr.Zero` 및 `UnityEngine.Object` 파괴 여부를 함께 검증한다.
- **변경 이력**: [CHANGELOG.md](../../CHANGELOG.md) 참고 (과거 작업 일지는 `docs/archive/` 보관).
