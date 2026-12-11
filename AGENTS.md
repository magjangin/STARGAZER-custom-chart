# Sixtar Gate: STARGAZER Custom Chart — 에이전트 인수인계 및 프로젝트 가이드

> 본 문서는 멀티 에이전트 협업 및 유지보수를 위한 프로젝트 지침서입니다.
> 게임 영구 보존(Preservation), 리버스 엔지니어링 내역, 런타임 훅 아키텍처 및 실패했던 접근법(Dead Ends)을 기록합니다.

---

## 1. 대상 게임 버전 & 영구 보존 (Game Environment & Preservation)

- **게임 명칭**: 식스타 게이트: 스타게이저 (Sixtar Gate: STARGAZER)
- **설치 디렉터리**: `H:\steam\steamapps\common\Sixtar Gate STARGAZER`
- **Steam App ID**: `3446490`
- **Steam Build ID**: `21205351`
- **Steam Depot / Manifest**: Depot `3446491` / Manifest `9032179953170623906`
- **Unity 엔진 버전**: `2022.3.50f1` (x64)
- **Steam ACF 설정**: `H:\steam\steamapps\appmanifest_3446490.acf`
  - 자동 업데이트 방지를 위해 `AutoUpdateBehavior`를 `1`로 고정하거나 읽기 전용 속성 유지.
  - ⚠️ **2026-11-19·11-20 실측: 실제 파일은 `AutoUpdateBehavior=0`(항상 최신 유지), 읽기 전용 아님** — 위 고정이 적용돼 있지 않다. 모드가 기동 시 `[Health] Steam 자동 업데이트가 막혀 있지 않습니다` 경고로 알린다. 사용자가 직접 `1` + 읽기 전용으로 바꿀 것(에이전트는 Steam 파일을 임의로 고치지 않는다).
  - 런타임 확인: `HookHealth.CheckSteamBuild`가 `buildid`를 `GameVersionLogic.PinnedSteamBuildId`(`21205351`)와 비교하고 업데이트 대기 여부(`GameVersionLogic.IsUpdatePending`: `TargetBuildID`가 `0`/빈 값이 아니면서 다르거나 `StateFlags` & `SteamStateFlagUpdatePendingMask`(`2 | 256 | 512 | 1024 | 1048576 | 2097152 | 4194304`))도 경고한다. 2026-11-23 실측 ACF: `StateFlags=4`, `buildid=TargetBuildID=21205351`. **고정 빌드를 바꾸면 이 상수와 본 문서를 함께 갱신할 것.** (한쪽만 고치면 단위 테스트 `RepositoryConsistencyTests`가 실패한다 — v1.2.36~)
- **MelonLoader 버전 (2026-11-19 실측)**: `v0.7.3 Open-Beta`, Runtime `net6`, 게임 버전 문자열 `1.0.7.001`.
- **오프라인 영구 보존 (Goldberg Emulator)**:
  - 플러그인 위치: `Sixtar Gate STARGAZER_Data\Plugins\x86_64\` 및 게임 루트 디렉터리
  - 바이너리 사양: `SteamInternal_SteamAPI_Init` 심볼을 지원하는 골드버그 빌드 (`steam_api64.dll`, 7.3MB GSE 바이너리).
    - ⚠️ 일반 Goldberg 0.2.5 릴리즈(1.6MB)는 최신 Steamworks.NET의 `SteamInternal_SteamAPI_Init` 심볼이 없어 `EntryPointNotFoundException`이 발생하므로 반드시 해당 심볼이 포함된 빌드를 유지해야 함.
  - App ID 구성: 루트 및 플러그인 폴더 내 `steam_appid.txt` (`3446490`) 배치 완료

---

## 2. 게임 런타임 백엔드 & 디컴파일 분석 자산

- **런타임 백엔드**: **Unity Il2Cpp (x64)** (`GameAssembly.dll`)
- **모드 로더**: **MelonLoader** (Il2Cpp 지원 빌드)
  - 인터롭 어셈블리 생성 위치: `H:\steam\steamapps\common\Sixtar Gate STARGAZER\MelonLoader\Il2CppAssemblies\`
  - 런타임 인터롭 래퍼는 C# 표준 리플렉션과 unmanaged 포인터를 동시 사용
- **정적 분석 및 스켈레톤 추출 경로**:
  - `il2cpp_dump/`: Il2CppDumper 산출물 (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`, `DummyDll/`)
  - `slices/`: `pe_slice.py` 및 `il2cpp_asm.py`를 통한 특정 클래스/메서드 조각 PE 및 어셈블리 디스어셈블리 (.dll, .asm)
  - `decompiled/`: 시그니처 덤프 및 복원 코드 보관
  - `scripts/dump_il2cpp.ps1`: 게임 바이너리 기반 Il2CppDumper 자동 실행
  - `scripts/disasm.ps1`: `il2cpp_asm.py` 기반 메서드/클래스 심볼 주석 어셈블리 덤프
  - `scripts/slice.ps1`: `pe_slice.py` 기반 REA/Ghidra 분석용 조각 PE 추출
  - `scripts/decompile.ps1`: `ilspycmd` + `strip_bodies.py` 시그니처 스켈레톤 추출 파이프라인
  - `scripts/strip_bodies.py`: 메서드 바디를 제거하고 `.cs` 시그니처 스켈레톤만 정제 추출하는 툴
  - `scripts/check_text_hygiene.py`: 추적 중인 소스·문서의 UTF-8·제어 문자 검사(CI·`tools/release.ps1`에서 실행)
  - 주요 분석 어셈블리:
    - `Assembly-CSharp.dll` (게임 코어 루프 및 UI)
    - `Assembly-CSharp-firstpass.dll`
    - `Il2CppMikazuki.dll` (노트 엔진 및 트랙 모델)
    - `Il2CppMikazuki.Player.dll` (플레이어 및 판정 루틴)

---

## 3. 핵심 후킹 타깃 시그니처 & 커스텀 파이프라인

| 파이프라인 단계 | 타깃 클래스 / 메서드 | 후킹 유형 | 동작 및 구현 위치 |
| :--- | :--- | :--- | :--- |
| **곡 목록 주입** | `TrackSelector.Set(List<ITrackData>)` | Postfix | Starting Point 복제본 생성, `hwa/` 폴더 곡 주입, IntPtr 매핑 등록 (`TrackSelectorHookSupport.cs` → `TrackSelectorCollectionSupport.cs`) |
| **자켓 교체** | `TrackLoader+INNER_TrackData.LoadJacketSprite(Action<Sprite>)` | Prefix (`[HarmonyPatch]`) | 커스텀 트랙 판정 시 `return false`로 원본 로딩 차단, 델리게이트 Invoke로 PNG/JPG/JPEG 자켓 전달 |
| **BGM 음원** | `TrackLoader+INNER_TrackData.LoadBGMClip(Action<AudioClip>)` | Prefix (`[HarmonyPatch]`) | `UnityWebRequestMultimedia.GetAudioClip` 비동기 디코딩 및 메모리 캐싱 후 오디오 클립 주입 |
| **프리뷰 음원** | `TrackLoader+INNER_TrackData.LoadPreviewClip(Action<AudioClip>)` | Prefix (`[HarmonyPatch]`) | 프리뷰 전용 오디오 클립 주입 |
| **BMS 차트 주입** | `INNER_PatternLoader._Load_b__5_0(Pattern)`<br>`INNER_PatternLoader.onCompleted` (Dual-Wrapper) | Postfix / Delegate Wrapper | 패턴 로드 직후 `Pattern.Layer.Areas`를 BMS 채보로 런타임 스왑 (`HookNoteProbes.cs` → `HookNoteProbes.BmsInject.cs`). 1차 람다 훅 실패 시 2차 `onCompleted` 이중래퍼가 받으며, Pattern 네이티브 포인터 기준 중복 주입 가드 탑재 |
| **공용 디스패처** | `PatchTargetSupport.InvocationPatchSpecs` 전체 | Prefix **또는** Postfix (`PatchSpec.Phase`) | `InvocationPatches.cs`가 단계별로 한쪽에만 걸고, `HookInvocationSupport.cs`의 `HookSite`(MethodBase별 1회 계산: `HookKind` + 로그 자격 + 스로틀)로 switch 디스패치. 핸들러 없는 로그 전용 훅은 두지 않는다 |
| **난이도 표시 (선택 화면)** | `FocusedTrackViewer.SetTrack/Refresh/FetchJacketImage/LoadPreviewBGM` | Postfix (수동 Patch) | `FocusedTrackViewerProbe.cs`. 화이트리스트 4개만 건다(전 메서드 후킹 금지 — Dead End 9) |
| **난이도 UI** | `FocusedTrackViewer`, `LevelSelector`, `CurrentTrackViewer`, `PlayInfoViewer` | Postfix | 게임 내부 문자열 변조 없이 각 화면의 텍스트 UI 컴포넌트 세터를 직접 호출하여 표시 오버라이드 |
| **올 퍼펙트 판정** | `JudgementExtension.FromTimeDiffernce`<br>`JudgementExtension.TryJudgeHead`<br>`TravelPlayer.INNER_Result.BufferProcess`<br>`JudgementWidget.Watch` | Prefix / Postfix (수동 Patch) | 키 입력 타이밍에 상관없이 BLUESTAR 최고 판정 유도 및 점수/콤보 100% 반영 ([REFERENCE_ALL_PERFECT.md](docs/REFERENCE_ALL_PERFECT.md)). `AllPerfect=false`면 아예 패치하지 않음 |
| **전곡 해금 (Unlock All)** | `TrackLoader.INNER_TrackData.get_IsUnlocked`<br>`TrackLoader.INNER_TrackData.get_LockType`<br>`TrackLoader.INNER_TrackData.get_UnlockCost`<br>`ITrackData.get_IsUnlocked`<br>`ITrackData.get_LockType`<br>`UserDataLoader.INNER_UnlockDataModule.IsUnlocked`<br>`UserDataLoader.INNER_CurrencyModule.GetVolts` | Prefix (수동 Patch) | 모든 트랙의 `IsUnlocked`를 `true`로, `LockType`을 `NONE`으로 고정하여 VOLT REQUIRED/DLC/어드벤처 잠금 및 자켓 자물쇠 UI를 제거하고 999,999 볼트 지급 (`TrackUnlockAllPatch.cs`). `UnlockAll=false`면 아예 패치하지 않음 |
| **기록 보호 (Save Guard)** | `UserDataLoader+INNER_TrackRecordModule.SaveTrackRecord(ITravelResultData)` | Prefix (`[HarmonyPatch]` + 타입 개명 폴백) | 커스텀 곡 플레이 결과가 공식 Starting Point 또는 타 곡 기록에 저장되지 않도록 차단 (`TrackRecordSaveGuardPatch.cs` + `SaveGuardLogic.cs`) |
| **노트 연출 (Note Motion)** | `StargazerNote.Behaviour(Single)`<br>`StargazerLongNote.Behaviour(Single)` | Prefix / Postfix / Finalizer (`[HarmonyPatch]`) | 활성 프레임 오프셋 기반 커스텀 노트 흔들림·속도 카오스 연출 적용 (`NoteMotionPatches.cs` + `NoteMotionSupport.cs` + `NoteMotionLogic.cs`), 비활성 시 미패치 |

---

## 빌드 및 배포 요약

- **출력 경로:** `H:\steam\steamapps\common\Sixtar Gate STARGAZER\Mods\STARGAZER custom chart.dll`
- **빠른 빌드:** `dotnet build -c Release` 또는 `.\build.bat Release`
- **런타임 할당·I/O·생존 가드 규칙:** `STARGAZER custom chart/src/` 런타임 경로에는 `System.Linq`를 두지 않으며(식 트리 컴파일용 `System.Linq.Expressions`만 예외, `RuntimeSrc_DoesNotUseSystemLinq` 테스트로 고정), 외부 파일 읽기는 `FileShare.ReadWrite | FileShare.Delete`를 허용한다. IL2CPP·Unity 객체 경계에서는 `UnwrapAliveIl2Cpp`로 `Pointer != IntPtr.Zero` 및 `UnityEngine.Object` 파괴 여부를 함께 검증한다.
- 전체 빌드/테스트/배포 스크립트 및 릴리즈 절차는 [docs/handover/build-and-deploy.md](docs/handover/build-and-deploy.md) 참고.

---

## GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)

---

## 주제별 상세 문서 (`docs/handover/`)

| 문서 | 언제 읽는가 |
|---|---|
| [rationale.md](docs/handover/rationale.md) | Starting Point 클론 주입, IntPtr 매핑, Save Guard, 이중래퍼, 캐싱·다국어 설계를 볼 때 |
| [dead-ends.md](docs/handover/dead-ends.md) | IL2CPP 람다 후킹, 에셋, Save Guard, 인코딩 등에서 막혔을 때 |
| [build-and-deploy.md](docs/handover/build-and-deploy.md) | 전체 빌드·테스트·배포 체크리스트, 게임 업데이트 대응 체크리스트, 실기 스모크 테스트 절차, 빠른 트러블슈팅 맵이 필요할 때 |
