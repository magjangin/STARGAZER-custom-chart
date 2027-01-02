# Changelog

> 릴리즈 버전 항목은 `## [x.y.z] - 날짜` 형식으로 쓴다. `tools/release.ps1`이 이 항목을 찾아 GitHub 릴리즈 노트 본문으로 쓴다(csproj `<Version>`·`AssemblyInfo.cs` MelonInfo와 버전이 같아야 함). 날짜 항목은 작업 기록이다.

## [1.9.3] - 2027-01-02

장문 파일·테스트 분할, 순수 탐색 로직 분리, 중복 헬퍼 통합, 안전성·성능·업데이트 내성 보강 및 단위 테스트 확장을 진행했습니다. 플레이 동작은 그대로입니다.

### 리팩토링
- **긴 파일 분할 (전 소스 484줄 이하, 전 테스트 496줄 이하)**:
  - `PatchTargetSupport.Resolution.cs` → `PatchTargetSupport.TypeLookup.cs`(타입 해석·짧은 이름 색인) 분리
  - `SafeTextReader.cs` → `SafeTextReader.FileIo.cs`(파일 공유 읽기·원자적 쓰기·줄 스트리밍) 분리 및 `TryGetEncodingPair` 중복 제거
  - `PatchResolutionLogicTests.cs` → `PatchResolutionLogicTests.DispatchAndTypes.cs`(디스패처·중첩 타입·생성자·열거형 검증) 분리
- **순수 로직 추출**: `CustomAlbum.Discovery.cs`의 확장자 순위·난이도 접미사·이미지 판별 순수 규칙을 `AlbumDiscoveryLogic.cs`로 분리했습니다.
- **중복 통합·메서드 분해**:
  - `HookInvocationSupport.DualWrapper`가 기존 `FindUniqueCandidate<T>`를 재사용하고, `ReflectionSupport.Instantiation.DescribeParameters`가 `JoinWithSeparator<T>`를 재사용하도록 통합했습니다.
  - `TrackUnlockAllPatch`의 `IsParameterlessConcreteGetter`·`WarnIfTargetTypePresent`·`WarnOnce` 중복을 통합하고(깨진 인터롭 `ReturnType` 예외 격리 포함), `JudgeAllPerfectPatch.ForceBlueJudgement`에서 `ForceBlueTickData`를 분리했습니다.
  - `CustomBgmSupport`에서 `CollectPinnedBgmPaths`·`AddPinnedAlbumAudioPaths`, `CustomBgmSupport.Loader`에서 `MapSniffedAudioType`·`CacheDecodedAudioClip` 헬퍼를 분리했습니다.

### 안정성 · 성능 · 업데이트 내성
- `SmokeTest`: `playtest-notes.txt` 저장을 `SafeTextReader.WriteAllTextAtomic`으로 교체하고 `tracks[i]`/`note`에 IL2CPP `Pointer != IntPtr.Zero` 생존 가드를 보강했습니다.
- `CustomBgaSupport.Sync`: `TryStartBgaPlayback`·`CorrectBgaDrift`에 `double.IsFinite(videoLength)` 가드를 일관되게 추가했습니다(1회 조회).
- `PatchResolutionLogic.MethodMatching.PickSingleArgumentConstructor`: 첫 생성자가 정확히 일치할 때 `assignable` 리스트를 지연 할당하도록 줄였습니다.
- `ReflectionSupport.Instantiation.TryInvokeSingleArgCallback`: 리플렉션 폴백에 `[ThreadStatic]` 1인자 버퍼를 재사용하고 `finally`에서 비워 참조 누수를 막았습니다.
- `HookInvocationSupport`: `FindAutoPlaySetter`에 `!IsGenericMethodDefinition && !ContainsGenericParameters` 가드를 추가하고 `BuildInvocationSignature`의 `StringBuilder` 초기 용량을 128로 잡았습니다.
- `CustomBgmSupport`·`TrackSelectorHookSupport`·`FocusedTrackViewerProbe`: 예외 로그를 `FormatExceptionMessage`로 통일했습니다.

### 테스트
- `AlbumDiscoveryLogicTests`(26건), `BmsControlFlowTests`(5건), `PatchResolutionLogicTests.DispatchAndTypes`(3건: 디스패처 테이블 정합성·상태 머신 클로저·중첩 타입 해석) 단위 테스트를 추가했습니다(460 → 494개 통과).

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시): Release 빌드(`-warnaserror -p:SkipDeploy=true`) 경고 0·오류 0, 단위 테스트 494/494 통과, `tools/bodycheck`(`--self-test` 및 게임 인터롭 포함) 통과, `scripts/check_text_hygiene.py` 통과.

## [1.9.2] - 2027-01-02

구조 정리·중복 제거·리소스 정리 진단 통일·순수 로직 단위 테스트 보강을 진행했습니다. 플레이 동작은 그대로입니다.

### 리팩토링
- **긴 파일 분할**: `CustomAlbum.cs` → `CustomAlbum.Discovery.cs`(탐색·순위 헬퍼), `NoteMotionSupport.cs` → `NoteMotionSupport.Helpers.cs`(상태·레인·프레임·프루닝 헬퍼)로 분리해 모든 `src/` 파일을 426줄(비공백 기준) 이하로 정리했습니다.
- **중복 통합·메서드 분해**:
  - `HookRuntimeSupport.FormatKeyValuePairs<TValue>` 공용화로 `HookNoteProbes.BmsInject`·`LevelSelectorDisplaySupport`·`CustomAlbumRegistry`의 키-값 요약 포맷터 중복을 제거했습니다.
  - `FileStampPathLogic.IsDisallowedFileName`을 추출해 `CustomAlbum`·`CustomAlbumRegistry`·`HasDisallowedRelativePathSegment`의 AppleDouble(`._*`)·Windows 예약 장치명 필터를 통합했습니다.
  - `CustomConfig.Load`를 `ApplyCoreSettings`·`ApplyNoteMotionSettings`·`ApplyDiagnosticAndCacheSettings`로 분해하고, `EndsWithNewLine` 바이트 판별을 순수 메서드 `BufferEndsWithNewLine`으로 분리했습니다.
  - `CompiledMemberHelper.TryGetInstanceMethodParams`, `ApplyTemplateExpressionHolder`, `FindUniqueCandidate<T>`, `FindMatchingMember<TMember>`, `ChartHasAnyNotes`, `FormatSkippedChannels` 헬퍼로 리플렉션·BMS 주입 보일러플레이트를 정리했습니다.
  - `PatchTargetSupport.Resolution.PickBestByNameAndSignature`가 후보 0건일 때 중간 리스트를 할당하지 않도록 줄였고, `TrackSelectorReflectionSupport.cs`의 미사용 `using System.Collections.Generic;`을 제거했습니다.

### 개선
- `CustomBgmSupport.EvictBgmCacheEntry`가 `DisposeQuietly`를 재사용하고, `CustomBgaSupport.CleanupCustomBga`·`CustomJacketSupport.EvictJacketCacheEntry`의 정리 실패도 `LogRepeatedHookFailure`로 일관되게 기록하도록 바꿨습니다.
- `CustomJacketSupport.TryReadJacketBytes`의 중복 길이 검증을 `ValidateJacketLength`로 통합하고, `RecordRecentServedJacket`이 `RemoveRecentServedJacket`을 재사용하도록 정리했습니다.

### 테스트
- `FileStampPathLogic.IsDisallowedFileName`(12건), `CustomConfig.BufferEndsWithNewLine`(18건), `CustomAlbum` BGA 경로 탈출·예약명·BMS 헤더 폴백·차트 우선순위·PMS 제외(5건) 단위 테스트를 추가했습니다(425 → 460개 통과).

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시): Release 빌드(`-warnaserror -p:SkipDeploy=true`) 경고 0·오류 0, 단위 테스트 460/460 통과, `tools/bodycheck`(`--self-test` 및 게임 인터롭 포함) 통과, `scripts/check_text_hygiene.py` 통과.

## [1.9.1] - 2027-01-02

### 수정
- BMS 머리줄의 이름과 값 사이가 전각 공백(　)이나 줄바꿈 없는 공백이면 그 줄을 못 읽던 것을 고쳤습니다.

### 내부
- 결과 화면 난이도 표시, 게임 목록 접근, 곡 폴더 읽기, 노트 움직임의 긴 함수를 나눴습니다(동작은 그대로).

### 확인
- 이 버전으로 게임을 켜서 확인했습니다. 시험 곡의 노트 183개가 모두 최고 판정이고 시각 오차는 최대 0.013ms입니다. 시험 425개 통과. 손으로 직접 친 판정은 확인하지 않았습니다.

## [1.9.0] - 2027-01-02

### 추가
- 무인 점검(스모크 테스트)을 모드 안에 합쳤습니다. `savecustomkey/config.txt`에서 `SmokeTest=true`로 두고 게임을 켜면 소리 없이 커스텀 곡 하나를 자동 연주해 결과 화면까지 가 보고, 로그에 `[SmokeTest] PASS` 또는 `FAIL`을 남깁니다. 기본은 꺼짐이고, 기록은 저장되지 않습니다. 창이 뒤로 가면 게임이 일시정지하니 끝날 때까지 앞에 두어야 합니다.
- 점검할 때 `Mods`에 잠깐 넣던 도우미 모드(`zz_playtest.dll`)는 없앴습니다.

### 변경
- 처음 켤 때 설정 파일 끝에 `SmokeTest=false`가 덧붙습니다. 쓰던 값과 다른 줄은 그대로입니다.

### 개선
- 게임 업데이트로 판정·해금 값의 번호가 바뀌었는지 보는 검사를 한 함수(`PatchResolutionLogic.DescribeEnumMismatch`)로 모았습니다. 이름이 그대로인데 번호만 바뀐 경우까지 잡습니다.

### 리팩토링
- 판정 훅을 표로 바꾸고, 기록 저장 차단·앨범 주입을 작은 함수로 나눴습니다.
- 모드 본문 점검 도구 `tools/bodycheck`를 STARTRAIL과 같은 파일로 합치고, 게임마다 다른 값만 `BodyCheckConfig.cs`에 남겼습니다.

### 확인
- 이 버전으로 게임을 켜서 확인했습니다. 시험 곡은 노트 183개가 모두 최고 판정이고 시각 오차는 최대 0.013ms입니다. 시험 곡 없이 켰을 때는 실제 곡(576노트)이 끝까지 모두 최고 판정이었습니다. 시험 423개와 `bodycheck` 통과.

## [1.8.15] - 2027-01-02

600줄을 넘던 소스·테스트 파일을 분할하고 중복 I/O·세터 호출·긴 초기화 함수를 정리했습니다. 플레이 동작은 그대로입니다.

### 리팩토링
- **600줄 초과 파일 0건 달성**: `CustomBgaSupport.cs` → `CustomBgaSupport.Sync.cs`, `BmsChart.PostProcess.cs` → `BmsChart.Helpers.cs`, `LevelSelectorDisplaySupport.cs` → `LevelSelectorDisplaySupport.Setters.cs`, `BmsChartTests.EdgeCases.cs` → `BmsChartTests.BpmAndLimits.cs`로 분할했습니다.
- **중복 I/O·헬퍼 통합**: 음원 헤더 판별을 `AudioFormatLogic.SniffFile`(부분 읽기 루프 포함)로 통합하고 `CustomAlbum`·`CustomBgmSupport.Loader`에서 재사용했으며, `CustomJacketSupport`가 `SafeTextReader.ReadStreamChunk`를 공유하도록 정리했습니다.
- **긴 메서드 분해**: `LevelSelectorDisplaySupport`의 단일 문자열 세터 캐시 호출을 `TryInvokeCachedStringSetter`로 통합하고 `ApplyCustomLevelDisplay`, `JudgeAllPerfectPatch.Initialize`, `TrackUnlockAllPatch.Initialize`, `HookNoteProbes.BmsInject.TryBuildMeasureArea`, `SafeTextReader.DetectStreamEncoding`, `CustomBgmSupport.Loader.StartCustomAudioClipLoad`, `CustomBgaSupport.Sync`의 시각 클램프·탐색 헬퍼를 분리했습니다.

### 개선
- `JudgeAllPerfectPatch`·`TrackUnlockAllPatch`의 열거형 검증 실패 시 `[Health]` 상태 문구를 원인별로 정확히 구분했습니다(`타입 불일치` / `값 변경됨` / `검증 실패`).

### 테스트
- `AudioFormatLogic.SniffFile`(빈 파일·짧은 파일·공유 쓰기 핸들·512바이트 초과) 및 `SafeTextReader.ReadStreamChunk`(오프셋·EOF) 단위 테스트를 추가했습니다(416 → 418개 통과).

## [1.8.14] - 2027-01-01

곡 정보 파일을 더 너그럽게 읽습니다. 플레이 동작은 그대로입니다.

### 개선
- 같은 곡 폴더를 다른 커스텀 차트 모드와 함께 쓸 수 있게, `info.txt`의 이름표를 일곱 모드가 같은 목록으로 읽습니다. 붙여 쓴 `곡제목`과 중국어 번체·일본어 이름표를 새로 받습니다.

### 리팩토링
- 롱노트 낱말 판별과 인코딩 표시(BOM) 판별을 표로 바꾸고, 함수 찾기(`PatchResolutionLogic.MethodMatching`)·값 쓰기(`BuildSetter`)·곡 목록 반영(`TrackSelectorReflectionSupport`)·롱노트 끝 짝짓기(`PromoteLnObjPairs`)를 작은 함수로 나눴습니다.

### 확인
- 채보·글자·곡 정보 무작위 입력 24,000건을 이전 버전과 견줘 결과가 같습니다. 시험 416개(4개 추가) 통과.

## [1.8.13] - 2027-01-01

리팩토링 중심이며 플레이 동작은 그대로입니다.

### 리팩토링
- 열두 파일의 긴 함수를 단계별로 나눴습니다: 노트 주입(`HookNoteProbes`), 배경음·배경 영상(`CustomBgmSupport.Loader`·`CustomBgaSupport`), 곡 목록(`TrackSelectorCollectionSupport`·`TrackUnlockAllPatch`), 훅 호출(`HookInvocationSupport`), 함수 찾기(`PatchResolutionLogic.MethodMatching`), 인코딩 판별(`SafeTextReader.EncodingDetection`), 노트 움직임(`NoteMotionSupport`).

### 개선
- 정리 과정에서 난 오류를 조용히 삼키지 않고 로그에 남깁니다(`DisposeQuietly`).

### 확인
- 무작위 입력 61,500건을 이전 버전과 견줘 결과가 같습니다. 시험 412개, `bodycheck`(게임 인터롭 포함) 통과.

## [1.8.12] - 2026-12-31

### 수정
- 게임 타입을 확인하다 한 번 실패한 답(클래스 포인터가 아직 없거나 예외가 난 경우)을 실행 내내 기억하던 것을 고쳤습니다. 이제 확정된 답만 기억하므로, 로딩 중 한 번 실패해도 다음에 다시 확인합니다(1.8.10에서 캐시를 넣으며 생긴 문제).

### 리팩토링
- 100줄이 넘던 함수를 단계별로 나눴습니다: 컬렉션 읽기(`EnumerateCollectionItems`), 객체 생성(`InstantiateIl2CppObject`), 곡 선택 화면 난이도 표시(`ApplyCustomLevelDisplayToFocusedViewer`).
- `BmsControlFlow.cs`의 100줄 넘는 분기 처리 함수를 `BranchState` 클래스로 나눴습니다. `#RANDOM`·`#IF`·`#SWITCH`를 읽는 결과는 그대로입니다(이전 버전과 제어 구문 6,000개, 실제·무작위 채보 1,500여 개를 견줘 차이 0). 여덟 모드가 namespace만 다른 같은 파일을 씁니다.

## [1.8.11] - 2026-12-31

### 리팩토링
- **코어·로더·서빙·주입 긴 메서드 분리 (`HookHealth`·`GameVersionLogic`·`SafeTextReader`·`CustomJacketSupport`·`TrackSelectorHookSupport`·`HookInvocationSupport.DualWrapper`):** `TryBuildSummaryLocked`/`ClassifyEntryState`, `TryParseAcfKeyValueLine`, `TryDetectBomEncoding`, `ClearMissingJacketState`/`TryGetCachedJacket`, `CollectClonePointers`, `TryResolvePatternActionMemberByName`/`TryResolvePatternActionMemberByType` 헬퍼를 분리했습니다.
- **중복 코드 제거 (`SafeTextReader`·`HookHealth`):** `ReadAllTextShared`를 공용화해 `HookHealth`의 지문·ACF 읽기 중복을 제거하고, `DecodeBytes`에서 `TryDetectBomEncoding`을, `ReadAllLines`에서 `ReadStreamChunk`를 재사용했습니다.

### 감사 · 보강
- **안정성·생존 가드·원자적 쓰기 (`SafeTextReader`·`CustomBgaSupport`·`CustomBgmSupport.Loader`):** `WriteAllTextAtomic`의 임시 파일명을 PID+GUID로 고유화하고 누락된 부모 폴더를 생성하며, `UpdateBgaPauseAndDrift`에 `VideoPlayer` 포인터 생존 가드와 `videoLength` 유한값 검증(1회 조회)을 추가하고, `CompletePendingCustomBgmCallbacks`에서 `AudioClip` 생존을 확인한 뒤 콜백을 호출합니다.
- **업데이트 내성 (`PatchResolutionLogic.MethodMatching`·`ReflectionSupport.TypeAndSetter`):** `FilterMethodsByNameAndReturn`의 반환 타입 조회를 예외 격리하고, `ContainsOrdinal`이 `Ordinal` 비교자 `HashSet`만 고속 경로를 쓰도록 보장하며, `ResolveMemberSetter` 메서드 폴백에 `!method.IsGenericMethodDefinition` 가드를 추가했습니다.
- **성능 (`SafeTextReader`·`HookHealth`):** `DetectStreamEncoding`의 8KB 프로브 버퍼를 `ArrayPool<byte>.Shared` 대여/반납으로 교체하고, `TryBuildSummaryLocked`의 정렬 델리게이트를 `static`으로 바꿨습니다.
- **I/O·경로 방어 (`SafeTextReader`·`FileStampPathLogic`):** `ReadAllTextShared`에 `MaxTextFileBytes` 크기 상한을 추가하고, `IsWindowsReservedDeviceName`에 Microsoft 명세의 `COM0`/`LPT0` 및 위첨자 숫자(`¹²³`) 예약 장치명을 추가했습니다.

### 테스트
- 단위 테스트 7건 추가(총 412건 통과): `SafeTextReaderTests.WriteAllTextAtomic_CreatesMissingParentDir_AndLeavesNoTmpFiles`, `ReadAllTextShared_ReadsWithWriteHandleOpen_AndRejectsOversizedFile`, `FileStampPathLogicTests.IsWindowsReservedDeviceName_CoversZeroAndSuperscriptDigits` 및 기존 `COM0` 기대값 갱신(`true`).

## [1.8.10] - 2026-12-31

2차 10회차 풀코스 감사·리팩토링(동작 유지, 구조·진단·성능·경로 방어·테스트 보강).

### 리팩토링
- `NoteMotionSupport.cs`: 프레임 공백 임계치(`FrameGapThreshold = 5`) 상수화 및 `IsAliveRectTransform`·`ResolveActiveNoteTransform` 헬퍼 분리(활성 프레임 틱 기반 프루닝·생존 가드 보존).
- `PatchResolutionLogic.MethodMatching.cs`·`TrackUnlockAllPatch.cs`: `NarrowPool`·`FindSingleEnumGetter` 추출로 후보 탐색·열거형 게터 중복 제거.
- `HookNoteProbes.Collection.cs`·`PatchTargetSupport.Resolution.cs`·`JudgeAllPerfectPatch.cs`: `FindCollectionMethod`·`JoinWithSeparator<T>` 추출 및 `ForceBlueJudgement` 조기 반환 평탄화.

### 감사 · 보강
- 예외 진단 일관화(`ReflectionSupport.cs`, `ModEntry.cs`, `CustomBgmSupport.Loader.cs`, `TrackSelectorCollectionSupport.cs`, `TrackSelectorCloningSupport.cs`, `JudgeAllPerfectPatch.cs`, `TrackUnlockAllPatch.cs`, `HookHealth.cs`): `FormatExceptionMessage`를 `internal`로 공용화하고 `TargetInvocationException` 언래핑 적용.
- `SafeTextReader.EncodingDetection.cs`: `DetectLegacyEncoding`의 GB18030 점수 분기에서 누락된 `bestScore = score;` 갱신 수정.
- 업데이트 내성·생존 가드(`PatchResolutionLogic.MethodMatching.cs`, `TrackSelectorCollectionSupport.cs`): `FindUniqueMethodAcrossTypes`의 `SafeGetMethods` 통일, `RegisterInjectedCustomTrack`의 `UnwrapAliveIl2Cpp` 생존 가드 추가.

### 성능 · 플랫폼/경계
- `PatchTargetSupport.Resolution.cs`: `IsConcreteIl2CppClass` 결과 캐시(`ConcurrentDictionary<Type, bool>`) 추가.
- `ReflectionSupport.TypeAndSetter.cs`: `ResolveMemberSetter`에서 쓰기 가능 프로퍼티·필드 정규화를 exact/partial 탐색 전에 1회만 수행.
- `CustomBgmSupport.Loader.cs`: `ResolveAudioType` 확장자 비교를 무할당 `ReadOnlySpan<char>`로 교체.
- `FileStampPathLogic.cs`·`CustomAlbum.cs`·`CustomAlbumRegistry.cs`: 무할당 `IsWindowsReservedDeviceName(ReadOnlySpan<char>)` 및 `HasDisallowedRelativePathSegment` 추가, `info.txt` 상대 `bga=` 전 세그먼트와 앨범 하위 디렉터리의 AppleDouble(`._*`)·Windows 예약 장치 이름 차단.
- `CustomConfig.Serialization.cs`: `AppendMissingEntries`가 `FileShare.ReadWrite | FileShare.Delete` 공유 모드로 쓰도록 통일.

### 테스트 · 검증
- 단위 테스트 15건 추가(총 405건 통과): `FileStampPathLogicTests.HasDisallowedRelativePathSegment`, `CustomAlbumTests.TryLoad_SkipsAppleDoubleInfoBga_AndFallsBackToCandidate`, `CustomConfigTests.LoadFromFolder_AppendsMissingEntriesWithSharedHandleOpen`.
- Release 빌드(`-p:SkipDeploy=true`) 경고 0 / 오류 0, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과. 실기 미확인.

## [1.8.9] - 2026-12-31

1~9회차 풀코스 감사·리팩토링(동작 유지, 구조·안정성·테스트 보강).

### 리팩토링
- 파서·차트·레지스트리 긴 메서드 분리(`BmsChart.cs`, `BmsChart.Measures.cs`, `CustomAlbumRegistry.cs`).
- BMS 주입·트랙 주입·커스텀 BGA·자켓 긴 메서드 분리(`HookNoteProbes.BmsInject.cs`, `TrackSelectorHookSupport.cs`, `CustomBgaSupport.cs`, `CustomJacketSupport.cs`).
- `SafeDestroyUnityObject`·`CollectAlbumPreloadPaths`(`HookRuntimeSupport.cs`), `TryValidateStrict`(`SafeTextReader.EncodingDetection.cs`), `FormatKeyValueSummary`(`CustomAlbumRegistry.cs`)로 중복 코드 정리.

### 감사 · 보강
- 예외 진단 로그 일관화(`ModEntry.cs`, `CustomBgmSupport.Loader.cs`, `TrackSelectorCollectionSupport.cs`, `TrackSelectorHookSupport.cs`, `CustomJacketSupport.cs`): `FormatExceptionMessage` 통일, `CastToType` 실패 1회 경고, 코루틴 종료 시 `SafeDestroyUnityObject` 재사용.
- IL2CPP 생존 가드 보강(`TrackSelectorCollectionSupport.cs`, `TrackSelectorReflectionSupport.cs`, `HookInvocationSupport.DualWrapper.cs`, `CustomBgaSupport.cs`): `TryCast`·포인터 경계 `UnwrapAliveIl2Cpp` 및 `IntPtr.Zero` 검사 추가.
- 성능·문화권 안전성(`GameVersionLogic.cs`, `SafeTextReader.EncodingDetection.cs`, `LevelSelectorDisplaySupport.cs`): ACF 키 파싱을 동적 정규식 대신 `ReadOnlySpan<char>` 줄 스캔으로 교체, `Encoding.Default` 폴백을 `Utf8NoBom`으로 명시, UI 세터 리플렉션 폴백에 `[ThreadStatic]` 1인자 버퍼 재사용.
- 파일 I/O·경로 방어(`SafeTextReader.cs`, `CustomConfig.cs`, `HookHealth.cs`, `FileStampPathLogic.cs`, `CustomAlbum.cs`): `WriteAllTextAtomic`(BOM 없는 UTF-8, `.tmp` → `File.Move`) 공용화 및 Windows 예약 장치명(`CON`/`PRN`/`AUX`/`NUL`/`COM1~9`/`LPT1~9`) 필터 추가.

### 테스트
- 단위 테스트 23건 추가(총 390건 통과): `FileStampPathLogicTests.IsWindowsReservedDeviceName`, `GameVersionLogicTests.TryReadAcfValue_HandlesLineEndingsWhitespaceAndMalformedLines`, `SafeTextReaderTests.WriteAllTextAtomic`.

## [1.8.8] - 2026-12-30

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### 리팩토링
- 마디를 변속·정지 자리에서 나누는 176줄짜리 함수를 변속 합치기·구간 만들기·노트 배정으로 나눴습니다(`BmsChart.PostProcess.cs`). 무작위로 만들거나 일부러 망가뜨린 채보 3,000개에서 고치기 전과 결과가 모두 같습니다.

### 검증
- **게임에서 확인(2026-12-30, MelonLoader 0.7.5):** 시험 곡을 자동 연주해 PASS(노트 183개, 시각 오차 최대 0.013ms, 최고 판정이 아닌 노트 0개).

## [1.8.7] - 2026-12-29

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### 리팩토링
- 466줄짜리 채보 읽기 함수를 정의 읽기(`BmsChart.Definitions.cs`)와 마디·노트 읽기(`BmsChart.Measures.cs`)로 나눴습니다. 무작위 채보 3,000개, 일부러 망가뜨린 채보 1,500개, 설치된 실제 채보 29개에서 고치기 전과 결과가 모두 같습니다.
- 훅 상태 기록 함수 두 벌을 하나로 합쳤습니다(`HookHealth.cs`).

### 검증
- **게임에서 확인(2026-12-29):** 시험 곡을 자동 연주해 PASS(노트 183개, 시각 오차 최대 0.013ms, 놓침 0).

## [1.8.6] - 2026-12-28

**분기가 있는 채보를 넣어도 노트가 겹치지 않습니다.**
- **`#RANDOM`/`#IF`·`#SWITCH` 분기가 있는 채보에서 모든 분기의 노트가 한꺼번에 들어가 겹치던 문제 (`BmsChart.Parsing.cs`):** 경고만 남기고 모든 분기를 합쳤습니다. 이제 1번 분기(`#SETRANDOM n`·`#SETSWITCH n`이면 n번)만 읽어 매번 같은 차트가 나옵니다. 분기를 푸는 `BmsControlFlow.cs`는 리듬게임 모드 여덟 곳이 같은 파일을 씁니다.
- **테스트·검증:** 회귀 테스트 1건 추가(총 367건 통과). 무작위로 만든 분기 구조 20만 개를 따로 계산한 답과 맞춰 모두 같았고, 짝이 깨진 입력 30만 개에서 예외가 없었습니다. 설치된 곡에는 분기가 있는 채보가 없어 지금 곡은 달라지지 않습니다.

## [1.8.5] - 2026-12-28

**다른 게임 모드의 차트를 넣어도 롱노트가 제대로 나옵니다.**
- **다른 게임 모드에서 가져온 차트의 롱노트가 단타 두 개로 나오던 문제 (`BmsChart.PostProcess.cs`):** 롱노트를 `#WAV` 이름으로 알아보는데 모드마다 받는 이름이 달랐습니다. DEFLATE·PLATiNA LAB·PUMP IT UP RISE 차트의 `홀드 시작`·`홀드 끝`을 이제 이 모드도 읽습니다. 쓰던 `hold 시작`·`hold 끝`은 그대로입니다.
- **테스트·검증:** 회귀 테스트 1건 추가(총 366건 통과). 무작위 차트 3,900개를 격자 배율·빈 마디·BPM과 마디 길이를 함께 바꾼 변형과 비교해 노트 시각이 모두 같았고, 설치된 실제 곡 4개도 같았습니다.

## [1.8.4] - 2026-12-27

**맥에서 옮긴 곡과 전각으로 적은 설정값을 제대로 읽습니다.**
- **전각 숫자·쉼표 소수점 설정이 게임 안에서는 무시되던 문제 (`CustomConfig.Serialization.cs`):** `０．６`·`１`을 읽으려고 쓴 `string.Normalize(FormKC)`는 게임 안의 .NET(Invariant 모드)에서 아무것도 바꾸지 않습니다. 시험은 보통 환경에서 돌아 통과했습니다. 직접 바꾸는 `TextNormalizer`로 옮기고, 테스트 프로젝트도 게임과 같은 모드로 돌립니다.
- **맥에서 옮긴 곡 폴더에서 엉뚱한 파일을 고르던 문제 (`CustomAlbum.cs`):** macOS가 USB·네트워크 폴더에 남기는 부속 파일(`._chart.bms`)은 확장자가 진짜와 같고 이름순 맨 앞이라, 진짜 대신 골라져 노트 없는 곡이 됐습니다. 이제 `._`로 시작하는 파일은 무시합니다. `__MACOSX` 폴더도 곡으로 세지 않습니다.
- **맥에서 압축한 곡의 한글이 깨지던 문제 (`SafeTextReader.cs`):** 맥은 한글을 자모로 풀어(`ㅂㅗㅁ`) 저장해, 폴더 이름으로 만든 제목이 깨져 보이고 `제목`·`hold 시작` 같은 낱말을 알아보지 못했습니다. 읽을 때 한 글자로 합칩니다.
- **테스트·검증:** 회귀 테스트 9건 추가(총 365건 통과). Release 빌드(SkipDeploy)·`tools/bodycheck`·텍스트 위생 검사 통과.

## [1.8.3] - 2026-12-27

**설정 파일에서 다른 커스텀 모드와 같은 표기를 읽습니다.**
- **설정 파일의 켜기/끄기 낱말과 구분자를 다른 커스텀 모드와 맞춤 (`CustomConfig.Serialization.cs`):** 모드마다 받는 낱말이 달라, 한 모드에서 되던 `사용`·`켬`·`启用` 같은 값이 다른 모드에서는 기본값으로 돌아갔습니다. 이제 일곱 모드가 같은 낱말 목록을 쓰고, `//`로 시작하는 줄과 값 뒤의 `// 메모`도 주석으로 봅니다. 전에는 `AutoPlay = 1 // 메모`가 해석되지 않아 기본값(꺼짐)이 됐습니다.
- **테스트·검증:** 회귀 테스트 17건 추가(총 356건 통과). Release 빌드(SkipDeploy)·`tools/bodycheck`·텍스트 위생 검사 통과.

## [1.8.2] - 2026-12-26

**10회차 심층 풀코스 — 극대 BPM 상한 가드·폴백 0바이트 자켓 제외·BGA 시작/재개 경계값 가드·오토플레이 필드 폴백 보호·SaveGuard 설정 캡처 안전성을 보강했습니다.**
- **BMS 극대 BPM 차단(`BmsChart.Parsing.cs`):** `IsValidBpm` 헬퍼로 `#BPM` / `#BPMxx` / 채널 08 참조 BPM을 일원 검증하고 상한(`MaxValidBpm = 1e12`) 및 `beatMs > 0` 조건을 추가해, `1e308` 같은 극대 BPM이 `60000.0 / bpm` 언더플로(0 수렴) 및 float 변환 오버플로를 일으키는 위험을 차단했습니다.
- **0바이트 폴백 자켓 제외(`CustomAlbum.cs`):** `FindJacket`의 폴백 이미지 스캔에도 `IsNonEmptyFile`을 적용해, 이름 후보와 `info.txt bga=` 처리와 동일하게 빈 이미지 파일을 건너뛰고 정상 이미지를 선택하도록 일관화했습니다.
- **BGA 최초 재생·재개 경계값 가드(`CustomBgaSupport.cs`):** 최초 재생 시작 시 `musicSource.time`에 `double.IsFinite` 가드와 `BgaSyncLogic.IsPastVideoEnd` 검사를 추가해, 짧은 BGA나 준비 지연으로 음원이 이미 영상 끝을 지난 경우 `Play()`가 0초부터 틀린 싱크로 재생되지 않도록 보강했습니다. 일시정지 해제 경로의 `resumeTime`에도 `double.IsFinite` 가드를 추가했습니다.
- **업데이트 내성 필드 폴백 보호(`HookInvocationSupport.cs`):** `TryEnablePlayerBaseAutoPlay`의 필드 폴백에도 `!candidate.IsInitOnly && !candidate.IsLiteral` 조건을 추가해 읽기전용/상수 필드가 쓰기 대상으로 선택되지 않도록 `v1.7.1` 가드와 일관화했습니다.
- **SaveGuard 설정 캡처 안전성(`TrackRecordSaveGuardPatch.cs`):** `Prefix` 진입부에서 `AllPerfect` / `AllPerfectCustomOnly` / `AutoPlay`를 지역 변수에 한 번만 읽어 `try`와 `catch`에서 공유해 중복 읽기를 줄이고 `catch` 내 설정 재조회 예외로 인한 fail-open 위험을 차단했습니다.
- **테스트·검증:** `TryParse_ExtremeHugeBpm_IsIgnored`, `TryLoad_SkipsZeroByteFallbackJacketImage` 회귀 테스트 2건 추가(총 339건 통과). Release 빌드(SkipDeploy)·`tools/bodycheck`(인터롭 포함)·텍스트 위생 검사 통과. 실기 미확인.

## [1.8.1] - 2026-12-26

**10회차 심층 풀코스 — 정지 세그먼트 끝 경계값 가드·0바이트 명시 BGA 필터·지문 원자적 쓰기·`OnUpdate`/생성자 조회 예외 격리를 보강했습니다.**
- **BMS 정지 세그먼트 경계값(`BmsChart.PostProcess.cs`):** `InsertStopSegments`에서 정지 위치(`pos`)가 구간 끝(`end`)과 `1e-9` 이내일 때 길이 0(또는 극소) 뒷 세그먼트를 무조건 삽입하지 않도록 `end > pos + 1e-9` 가드를 추가해, `ToPreciseFraction`이 존재하지 않는 `1/192` 마디를 만드는 회귀 위험을 차단했습니다.
- **0바이트 명시 BGA 파일 무시(`CustomAlbum.cs`):** `ResolveBgaPath`에서 `info.txt`의 `bga=` 상대 경로가 가리키는 파일도 `IsNonEmptyFile`로 검사해, 후보 파일 탐색과 동일하게 빈 영상 파일을 건너뛰고 유효한 후보로 폴백하도록 일관화했습니다.
- **원자적 지문 쓰기 & 프레임 훅 격리(`HookHealth.cs`, `ModEntry.cs`):** `CheckBinaryFingerprint`가 `.game-fingerprint`를 `.tmp`에 쓴 뒤 `File.Move(..., overwrite: true)`로 원자적 교체하고 실패 시 `.tmp`를 정리하도록 보강했습니다. `OnUpdate`에서 `CacheNoteMotionFrame()` 예외가 같은 프레임의 `UpdateCustomBga()`까지 건너뛰지 않도록 `try/catch`로 격리했습니다.
- **업데이트 내성 리플렉션 격리(`TrackSelectorCollectionSupport.cs`, `HookNoteProbes.BmsInject.Metadata.cs`):** `CastToType`의 `IntPtr` 생성자 조회와 `GetOrBuildBeatInfoMeta`/`GetOrBuildNotePropertyMeta`의 기본 생성자 조회(`SafeGetDefaultConstructor`)를 `try/catch`로 감싸 깨진 인터롭 타입 예외가 캐시 등록·폴백 경로를 중단시키지 않도록 방어했습니다.
- **테스트·검증:** `InsertStopSegments_NearEndOfSegment_DoesNotEmitZeroLengthTail`, `TryLoad_SkipsZeroByteInfoBga_AndFallsBackToNonEmptyCandidate` 회귀 테스트 2건 추가. Release 빌드(SkipDeploy)·단위 테스트·`tools/bodycheck`(인터롭 포함)·텍스트 위생 검사 통과. 실기 미확인.

## [1.8.0] - 2026-12-26

**마이크로 인터랙션·진단 피드백·극단값 방어를 보강했습니다(10회차 풀코스).**
- **커브/난이도 표시 전환 일관성(`LevelSelectorDisplaySupport.cs`):** `FocusedTrackViewer`에서 공식 곡이나 레벨 정보가 없는 커스텀 곡으로 전환할 때 동일 프레임 디바운스 키(`_lastFocusedTrackPtr`, `_lastFocusedViewerFrame`)를 초기화해, 같은 프레임 안에서 커스텀 → 공식 → 커스텀 재방문 시 난이도 표시 덮어쓰기가 생략되지 않도록 수정했습니다.
- **BGA 준비 지연 진단 피드백 & 드리프트 가드(`CustomBgaSupport.cs`):** `VideoPlayer.Prepare`가 15초 이상 완료되지 않으면 코덱/파일 손상 확인 안내 경고를 1회 남기도록 보강했습니다. 드리프트 보정 경로도 `double.IsFinite` 가드 및 `BgaSyncLogic.IsPastVideoEnd` 재사용으로 일관화했습니다.
- **노트 모션 극단값 가드(`NoteMotionLogic.cs`):** `ComputeChaosOffset`에 곱셈 오버플로(`Infinity`/`NaN`) 방지와 최대 오프셋 상한(`MaxChaosOffsetPx = 100000f`) 클램프를 추가하고, `SmoothVelocity`가 비유한(`NaN`/`Infinity`) 샘플·상태를 전파하지 않도록 방어했습니다.
- **BMS 극단 저속 BPM 방어(`BmsChart.Parsing.cs`):** `#BPM` / `#BPMxx`에 `double.IsFinite(60000.0 / bpm)` 검사를 추가해 `1e-308` 같은 극소 값이 `60000.0 / bpm`에서 `Infinity`로 넘치지 않도록 차단했습니다.
- **테스트·검증:** `NoteMotionLogicTests` 2건, `BmsChartTests.EdgeCases` 1건 추가(총 335건 통과). Release 빌드(`-p:SkipDeploy=true`) 경고 0 / 오류 0, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과. 실기 미확인.

## [1.7.1] - 2026-12-24

> **게임에서 확인 (2026-12-25):** `tools/playtest`로 시험 곡(연음·변박·변속·정지)을 자동 연주해 노트 183개의 시각이 모두 맞음(최대 오차 0.013ms). 손으로 친 판정은 확인하지 않음.

**10회차 풀코스 감사 — `#STOP` 극대값 상한 가드, 채널 09 사운드 ID 인터닝, 리플렉션 `IsLiteral` 상수 필드 제외를 보강했습니다.**
- **BMS 파서(`BmsChart.cs`, `BmsChart.Parsing.cs`):** 채널 02의 `MaxMeasureLengthRatio`(`1000.0`)를 공유해 `#STOPxx`에도 `MaxStopUnits`(`192 * 1000 = 192000`) 상한을 두고 초과 시 경고와 함께 무시하도록 보강했습니다(`#STOP01 1e308` 등 극대 정지 구간 방지). 채널 09 정지 참조 키 조회는 채널 08·노트 줄과 동일하게 `GetOrInternSoundId`를 재사용해 불필요한 문자열 할당을 줄였습니다.
- **업데이트 내성(`HookInvocationSupport.DualWrapper.cs`, `ReflectionSupport.TypeAndSetter.cs`, `TrackSelectorCloningSupport.cs`, `TrackSelectorReflectionSupport.cs`, `HookNoteProbes.BmsInject.Meta.cs`, `HookNoteProbes.BmsInject.Metadata.cs`):** 쓰기 가능 필드 탐색·복사·Expression 세터 전 구간에서 `!field.IsInitOnly`와 함께 `!field.IsLiteral`을 명시적으로 확인해 상수 필드가 쓰기 대상으로 선택되지 않도록 방어했습니다.
- **감사 결과 보존(무변경):** `ToPreciseFraction` 분수 계산, `CompiledMemberHelper` 값 타입(`struct BeatInfo`) 가드(Dead End 27), `FileStampPathLogic.ToFileUri` 세그먼트 인코딩(Dead End 23), `CustomBgaSupport` 일시정지/재개 싱크·원본 `fullPath` URL·결과 화면 선 정리(Dead Ends 28~29), 기동 코루틴 첫 프레임 양보(Dead End 30), `SaveGuard` fail-closed 및 `System.Linq` 무사용 불변 규칙 모두 이상 없이 보존했습니다.
- **테스트·검증:** `#STOP` 극대/음수/비유한 거부 테스트 및 `ToFileUri` `+`/`%20` 조합 테스트를 추가했습니다. Release 빌드(SkipDeploy) 경고 0 / 오류 0, 단위 테스트 332건 통과, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과. 실기 미확인.

## [1.7.0] - 2026-12-24

**BMS 정지(`#STOPxx` + 채널 09)를 지원하고, 짧은 변박 마디의 길이가 크게 틀리던 문제를 고쳤습니다.**
- **정지 지원(`BmsChart.Parsing.cs`, `BmsChart.PostProcess.cs`):** 지금까지는 경고만 남기고 무시해, 정지가 있는 차트는 그 뒤 노트가 모두 일찍 나왔음. 이제 정지 자리에서 마디를 나눠 `값/192` 마디 길이의 구간을 끼워 넣음. 길이는 그 자리의 BPM으로 재고(같은 자리 변속이 먼저), 정지와 같은 자리의 노트는 멈추기 전에 침. 겹쳐 적으면 뒤엣것을 씀(sxtg2·STARTRAIL 모드와 같음). 화면 스크롤은 멈추지 않음. `#STOPxx` 정의가 없는 정지는 개수를 경고로 남기고 무시함.
- **마디 길이 분수(`BmsChart.ToPreciseFraction`, `BmsInjectionMath.cs`):** 변박과 변속이 겹치면 마디를 잘게 나누는데, 구간 길이를 분모 192까지만 반올림해 오차가 곡 끝까지 쌓였음. 구간이 정확히 1/384마디면 반올림이 0이 되어 **한 마디 전체 길이**로 바뀌었고, 그 뒤 노트가 최대 1.67초 밀렸음. 분모 192 이하로 맞으면 예전과 같은 값을, 아니면 더 정확한 분수를 씀.
- **검증 방법:** 정확한 시각을 아는 무작위 차트 1,500개(변속·변박·정지, 2자리·3자리)를 넣어 모든 노트의 오차가 0.001ms 이하임을 확인.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 330건 통과, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과. **실기 확인(2026-12-24, 자동 연주):** 변속·변박·정지가 섞인 시험 곡(노트 183개, 정지 9곳)을 결과 화면까지 플레이. 게임이 만든 노트 시각이 계산값과 0.012ms 이하로 같고 183개 모두 판정됨. 직접 친 판정은 미확인.

## [1.6.6] - 2026-12-23

**극단적인 마디 길이 배율(채널 02)로 인해 변속 구간 노트가 뭉치던 경계값 결함을 고쳤습니다.**
- **BMS 파서(`BmsChart.Parsing.cs`):** `#00102:1e308` 같은 초대형 배율은 `double.IsFinite`를 통과한 뒤 `PopulateTimelineMeasures`의 `totalMeasureBeats = MeasureBeats * ratio`에서 `Infinity`가 되어, 마디 중간 변속 시 모든 노트가 첫 서브 마디로 배정될 수 있었습니다. `GRC2`·`sxtg2-update`와 동일하게 상한 `1000.0`을 두고 초과 값은 경고와 함께 기본값 `1.0`으로 처리합니다.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 321건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과. 실기 미확인.

## [1.6.5] - 2026-12-23

**데이터 줄의 콜론 뒤에 빈칸이 있으면 그 줄의 노트가 전부 빠지던 문제를 고쳤습니다.**
- **BMS 파서(`BmsChart.Parsing.cs`):** `#00111: 0101`처럼 콜론 뒤에 빈칸이 있으면 값 길이가 홀수가 되어 경고만 남기고 줄 전체를 건너뛰었음. 노트 줄과 변속 줄(채널 03·08) 모두 빈칸을 떼고 읽음. 다른 모드의 파서와 같은 무작위 차트를 함께 돌려 찾음.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 320건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과, 실제 차트 4개는 v1.6.4와 결과가 같음. 실기 미확인.

## [1.6.4] - 2026-12-23

**영상 길이가 음원과 다른 커스텀 BGA가 재생되지 않던 문제와, 끝난 영상이 일시정지 해제 뒤 처음부터 다시 나오던 문제를 고쳤습니다.**
- **BGA 음원 짝짓기(`CustomBgaSupport.cs`, `BgaSyncLogic.cs`):** 영상과 음원 길이가 10초 넘게 다르면 짝이 되는 BGM을 찾지 못해 BGA가 끝까지 나오지 않았음. 이제 모드가 직접 공급한 이 곡의 음원 클립을 IL2CPP 포인터로 먼저 알아보고, 알아보지 못할 때만 예전 길이 규칙(20초 이상, ±10초)을 씀. 20초보다 짧은 커스텀 곡도 BGA가 나옴.
- **일시정지 해제(`CustomBgaSupport.cs`):** 영상이 음악보다 먼저 끝난 뒤 일시정지했다가 풀면 `VideoPlayer.Play()`가 영상을 처음부터 다시 재생했음. 음악이 영상 끝을 지났으면 마지막 화면을 그대로 둠.
- **판정 열거형 이름 정정(`JudgeAllPerfectPatch.cs`):** `EJudgements`를 옛 이름 `Il2CppStargazer.Play.EJudgements`로 찾아 부팅마다 `[HookPatch][resolve]` 대체 해석 경고가 한 줄 나오던 것을 실제 네임스페이스 `Il2CppStargazer.Travel.EJudgements`로 고침. 짧은 이름 폴백은 그대로라 올 퍼펙트 동작은 같음.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 319건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과. 실기 부팅 확인(2026-12-23, `[Health]` 정상·`EJudgements` 경고 사라짐·BGM/자켓 4곡 프리로드). BGA 재생과 일시정지는 플레이로 확인하지 않음.

## [1.6.3] - 2026-12-21

**커스텀 BGA 리소스 안전성·Unity 생존 가드·탐색 백오프 및 진단 로그를 보강했습니다.**
- **BGA 부분 초기화 누수 차단(`CustomBgaSupport.cs`):** `RenderTexture`·`HwaCustomBgaOverlay`·`VideoPlayer` 생성 직후 정적 필드에 먼저 연결하고 `RenderTexture.IsCreated() || RenderTexture.Create()` 실패 시 즉시 정리하도록 수정해, 초기화 도중 예외가 발생해도 GPU/씬 리소스가 누수되지 않도록 보강.
- **Unity 파괴 객체 생존 가드 통일(`CustomBgaSupport.cs`, `CustomJacketSupport.cs`):** `CustomBgaSupport.cs`의 모든 `UnityEngine.Object` 검사를 `!= null` / `== null` + `Pointer != IntPtr.Zero`로 통일하고, 기존 오버레이 제거 및 자켓 `LoadImage` 실패 정리를 `SafeDestroyUnityObject`로 일원화. (일시정지 감지·재개 싱크 및 결과 화면 `CleanupCustomBga()` 로직은 무변경 보존.)
- **BGA 음원 탐색 백오프 & 안전 로그(`CustomBgaSupport.cs`):** `FindPlayingMusicAudioSource`가 일치 `clipLength`를 함께 반환해 `Play()` 직후 `musicSource.clip.length` 이중 접근을 제거. 준비 완료 후 10초 안에 일치 음원(20s+, ±10s)을 찾지 못하면 `FindObjectsOfType<AudioSource>()` 주기를 `0.05s` → `0.5s`로 완화하고 경고 1회를 남김.
- **업데이트 내성·캐시 상한·진단 로그(`CustomBgaSupport.cs`, `LevelSelectorDisplaySupport.cs`, `CustomConfig.cs`):** `PlayerBase` `jacket`/`darkFilter` 후보에 PascalCase(`Jacket`/`DarkFilter`) 폴백 추가, `FocusedLevelUnitMetaCache` 상한(32) 추가, 기동 `[Config]` 요약 로그에 `BgaEnabled`·`BgmCacheMaxEntries`·`JacketCacheMaxEntries` 출력 추가.
- **검증:** Release 빌드(SkipDeploy) 경고 0 / 오류 0, 단위 테스트 306건 통과, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과. 실기 부팅 확인(2026-12-22, `[Health]` 전 항목 정상·BGM/자켓 4곡 프리로드), 플레이는 미확인.

## [1.6.2] - 2026-12-21

**곡 목록 커서 이동 시 발생하던 프레임 드랍과 결과 화면 BGA 예외(`SEHException`), 기동 로그 스팸을 해결했습니다.**
- **BGM 프리로드 확장(`CustomBgmSupport.cs`):** 전용 프리뷰 파일이 없는 곡도 `BgmCacheMaxEntries`(기본 24) 한도 안에서 기동 시 백그라운드 큐(동시 최대 2개)로 미리 디코딩해, 커서 이동 시 389ms급 `music.ogg` 지연 디코딩 스파이크를 제거. (`MelonLoader 0.7.3`의 `SM_Component.ProcessCoroutineQueue` 순회 중 중첩 `MelonCoroutines.Start` 예외를 피하기 위해 큐 시작 시 첫 프레임 `yield return null;` 추가.)
- **자켓 프레임 분산 프리로드(`CustomJacketSupport.cs`, `ModEntry.cs`):** `JacketCacheMaxEntries`(기본 32) 한도 안에서 대기 프레임마다 1장씩 PNG를 미리 디코딩해 곡 목록 동기 디코딩 스파이크를 제거.
- **`FocusedTrackViewer` 메타데이터 캐싱(`LevelSelectorDisplaySupport.cs`):** 같은 뷰어 인스턴스의 `levelUnitPtr -> (EnumText, UnitObjectName)`을 캐시해 커서 이동마다 반복되던 `ELevels`/`name` 리플렉션과 문자열 할당을 제거.
- **결과 화면 BGA 선(先) 정리(`HookInvocationSupport.cs`):** `PlayInfoViewerShowPlayInfo`에서 `CleanupCustomBga()`를 호출해 씬 전환 중 발생하던 `SEHException`을 차단.
- **로그 스팸 완화:** 곡별 BGM/자켓 프리로드 성공·시작 로그는 `RuntimeProbeLogging`, 곡별 메타데이터 수정 로그는 `TrackSelectorVerboseLogging`이 켜졌을 때만 출력하고 기본 모드에서는 요약 1줄만 출력.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 306건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과, **실기 프리로드(타이틀 진입 1.5s 내 BGM 4곡·자켓 4장 완료, 곡 목록 즉시 캐시 적중) 확인 완료**.

## [1.6.1] - 2026-12-21

**일시정지 메뉴(`PausePopup`) 호출 시 커스텀 BGA(시네마 배경 영상)가 계속 재생되던 버그를 수정했습니다.**
- **원인**: `CustomBgaSupport.cs`의 일시정지 감지가 `Time.timeScale <= 0.0001f`만 확인해, `Time.timeScale`을 내리지 않고 내부 `IsPaused` 및 BGM `AudioSource.Pause()`로 멈추는 STARGAZER의 일시정지 메뉴에서 `VideoPlayer`가 정지하지 않았습니다.
- **수정**:
  - `Time.timeScale <= 0.0001f` 외에 `AudioListener.pause` 및 BGM `AudioSource`의 일시정지 상태(`!isPlaying && 0.01s < time < clipLength - 0.15s`)를 함께 감지해 `videoPlayer.Pause()` 호출.
  - 일시정지 해제(재개) 시 `videoPlayer.time = activeMusicSource.time`으로 싱크를 맞춘 뒤 `videoPlayer.Play()` 호출.
  - `activeMusicSource` / `activeClip` 포인터 및 null 생존 가드 분리.
- **검증**: Release 빌드 경고 0 / 오류 0, 단위 테스트 306건 통과, `scripts/check_text_hygiene.py` 통과, **실기(일시정지 메뉴 호출 시 시네마 정지·재개) 확인 완료**.

## [1.6.0] - 2026-12-20

**커스텀 곡 BGA(시네마 배경 영상) 재생 기능을 추가했습니다.**
- **공식 BGA 잔재 분석 결과(`il2cpp_asm.py`):** `Mikazuki.Player.BGAPlayer`는 플레이 씬에 연결되지 않은 구형 에디터(Mikazuki) 잔재였고, `BackgroundExtension.Extend`도 빈 함수(`ret 0`)였습니다.
- **레이어 & 비율 구성(`CustomBgaSupport.cs`):**
  - `PlayerBase.darkFilter` 바로 뒤(기어/노트 아래)에 `PlayerBase.jacket.rectTransform`과 동일한 크기 + `RectMask2D` 컨테이너(`HwaCustomBgaOverlay`)를 생성해 원본 100% 밝기를 유지하고 좌우 패널 침범을 차단.
  - 단일 `VideoPlayer`의 `RenderTexture` 1장을 `RawImage` 2장(`BgaBgFill` 어두운 꽉 찬 배경 `0.28` + `BgaFgFit` 중앙 16:9 원본)이 공유해 디코딩 1회로 레터박스·좌우 잘림 없이 표시.
  - `VideoPlayer.url`에는 Unity WMF 퍼센트 인코딩 함정을 피하기 위해 `Path.GetFullPath` 원본 경로를 그대로 사용.
- **음원 싱크 연동 & 드리프트 보정:**
  - `PlayerBase.Play` 진입 후 `PlayDelayer` 대기 시간을 고려해, 재생 중인 BGM `AudioSource`(영상 길이와 `10s` 이내 일치)를 감지한 시점의 `musicSource.time`에 맞춰 영상 재생을 시작.
  - 일시정지/재개(`Time.timeScale == 0`) 연동 및 재생 중 `0.5s` 주기 드리프트 검사(`|drift| > 0.25s` 시 자동 재동기화, `1.5s` 쿨타임).
- **앨범 탐색 & 설정(`CustomAlbum.cs`, `CustomTrackInfo.cs`, `CustomConfig.cs`):**
  - `info.txt`의 `bga` / `video` / `movie` / `cinema` / `시네마` / `배경영상` / `영상` 키(앨범 폴더 내부 상대 경로 한정) 및 `bga`/`bg`/`video`/`movie`/`cinema`/`시네마`/`영상` `.mp4`/`.webm` 자동 탐색 지원.
  - `savecustomkey/config.txt`에 `BgaEnabled` (기본 `true`) on/off 옵션만 간결하게 추가.
- **검증:** Release 빌드 경고 0 / 오류 0, 단위 테스트 306건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과, **실기(`유령열차` `1920x1080` `video.mp4` + `music.ogg`) 밝기·위치·비율·싱크 일치 확인 완료**.

## [1.5.3] - 2026-12-20

**올 퍼펙트(`AllPerfect=true`) 보완 — 키를 치지 않아도(원본 `RED` 미스) `RATE` 정확도와 랭크가 `100.00%`까지 정상 상승하도록 수정했습니다.**
- **원인**: `TravelPlayer.INNER_Result.BufferProcess` 디스어셈블 확인 결과, `judgeCounts`·점수는 `TickEventData.judge`를 쓰지만 **`RatioScore`(`RATE` 정확도·랭크)는 `tickData.TickJudgements`(`List<EJudgements>`, 오프셋 `0x38`)를 별도로 순회**해 계산했습니다. 기존 패치는 `data.judge`만 `BLUE`로 바꿔 키를 친 노트만 `RATE`에 반영되고 안 친 노트는 `RED(0.0f)`로 남았습니다.
- **수정**: `JudgeAllPerfectPatch.ForceBlueJudgement`에서 `data.tickData.TickJudgements`의 모든 항목을 `EJudgements.BLUE`로, `TickJudgementsTimings`의 모든 항목을 `0.0f`로 덮어쓰도록 보강(IL2CPP `Pointer != IntPtr.Zero` 생존 가드 포함, LINQ 무사용).
- **검증**: Release 빌드 경고 0, 단위 테스트 306건 통과, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과.

## [1.5.2] - 2026-12-20

**긴급 회귀 수정 — `v1.2.11`~`v1.5.1` 전 커스텀 곡 노트가 시작 지점(0초)에 뭉쳐 쏟아지던 치명적 버그를 수정했습니다.**
- **원인**: `BeatInfo`는 값 타입(`struct`)인데, `v1.2.11`(커밋 `a4fb3ef`)에서 추가된 `CompiledMemberHelper.BuildIntSetter`가 `Expression.Convert(inst, field.DeclaringType)`로 `object`를 언박싱한 임시 복사본의 필드를 대입하고 버려 모든 `Area.length`·`Note.beatInfo`가 `{ BeatSplit: 0, BeatIndex: 0 }`으로 남았습니다.
- **수정**: `HookNoteProbes.BmsInject.Meta.cs`의 `BuildIntSetter` / `BuildObjectSetter` / `BuildDoubleSetter`에 `DeclaringType is { IsValueType: false }` 가드를 추가해 값 타입은 `FieldInfo.SetValue` / `PropertyInfo.SetValue` 폴백으로 boxed 인스턴스 원본을 제자리에서 수정하도록 복구(Dead End 27).
- **검증**: Release 빌드 경고 0, 단위 테스트 306건 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과, **실기(`유령열차` / `どりーむもーど`) 정상 플레이 및 정확도 상승 확인 완료**.

## [1.5.1] - 2026-12-18

풀코스 6회차 — `il2cpp_dump/dump.cs` 기반 12단계 후킹 타깃 검증 및 IL2CPP 경계 생존 가드(`UnwrapAliveIl2Cpp`) 보강 패치 릴리즈입니다.
- **검증**: Release 빌드 경고 0, 단위 테스트 통과, `tools/bodycheck`·`scripts/check_text_hygiene.py` 통과. 실기(게임 실행) 검증은 이번 릴리즈 범위 밖입니다.

### IL2CPP 경계 생존 가드 & `__args` null 방어 보강
- **`CustomJacketLoaderPatch.Prefix` / `CustomBgmLoaderPatch.Prefix`**: Harmony가 `__args == null`을 넘기거나 죽은 IL2CPP 래퍼(`Pointer == IntPtr.Zero`)가 `__instance`로 들어올 때 `NullReferenceException`이 발생하거나 무효 포인터를 조회하던 취약점을 수정(`__args is null` 선행 체크 + `UnwrapAliveIl2Cpp(__instance)`).
- **`CustomBgmSupport.UpdateCustomChartPlayState`**: `travelArgs`와 `track`에 `UnwrapAliveIl2Cpp`를 적용해 무효화된 IL2CPP 객체 접근을 차단.
- **`LevelSelectorDisplaySupport.ApplyCustomLevelDisplayToFocusedViewer`**: `currentTrack`에 `UnwrapAliveIl2Cpp`를 적용해 `Pointer == IntPtr.Zero`인 래퍼가 캐시된 `LevelSelectorAlbum`을 `null`로 덮어쓰던 엣지 케이스를 방지.
- **`TrackSelectorCollectionSupport.TryGetAlbumForTrack`**: `track is null` 대신 `UnwrapAliveIl2Cpp(track)`로 생존 검증을 통일해 파괴된 `UnityEngine.Object`와 무효 포인터를 함께 차단.
- **`il2cpp_dump/dump.cs` 교차 검증**: `TrackSelector.Set`, `INNER_TrackData`(자켓/BGM/프리뷰/해금), `INNER_PatternLoader.(Load/<Load>b__5_0)`, `FocusedTrackViewer`, `LevelSelector`, `CurrentTrackViewer`, `PlayInfoViewer`, `INNER_TrackRecordModule.SaveTrackRecord`, `INNER_UnlockDataModule.IsUnlocked`, `INNER_CurrencyModule.GetVolts`, `JudgementExtension`, `TravelPlayer.INNER_Result.BufferProcess`, `JudgementWidget.Watch`, `StargazerNote`/`StargazerLongNote.Behaviour`, `ELockType`/`EJudgements` 모두 고정 빌드 `21205351` 덤프와 시그니처·열거형 일치 확인.

## [1.5.0] - 2026-12-17

풀코스 5회 반복(1~5회차) 결과를 모은 마이너 릴리즈입니다. `.bme`/`.bml` 차트 인식(신규 기능)이 들어가 마이너 버전을 올렸습니다.
- **검증**: Release 빌드 경고 0, 단위 테스트 306건 통과, `tools/bodycheck`(게임 인터롭 포함)·`scripts/check_text_hygiene.py` 통과. 실기(게임 실행) 검증은 이번 릴리즈 범위 밖입니다.

### 풀코스 1회차 (2026-12-17): 텍스트 위생 검사 확장 및 BMS 헤더 스캔 ASCII 숫자 판정
- **`scripts/check_text_hygiene.py` 검사 범위 확장**: C1 제어 문자(U+0080~U+009F, CP949/Shift-JIS를 Latin-1로 오인한 흔적), BiDi 서식 문자(Trojan Source, CVE-2021-42574), 파일 중간 U+FEFF를 잡고, 확장자 없는 `.gitignore`/`.gitattributes`/`.editorconfig`도 검사합니다. 작업 중 편집 도구가 스크립트에 넣은 BOM 리터럴을 새 검사가 즉시 잡아 고쳤습니다(Dead End 25).
- **`BmsChart.ReadHeaderMetadata` 마디 줄 판정 ASCII 고정**: 조기 탈출 조건이 `char.IsDigit`(전각·아랍 숫자 포함)을 써서, 본 파서가 마디로 보지 않는 줄에서 `#TITLE`/`#ARTIST` 스캔이 먼저 끊길 수 있었습니다. 본 파서와 같은 ASCII 0~9만 인정합니다(`char.IsAsciiDigit`은 .NET 7+라 쓰지 않음).
- **테스트 보강**: `BmsHeaderAndLimitsTests.ReadHeaderMetadata_DoesNotStopOnNonAsciiDigitLine`.
- **문서**: AGENTS.md의 `bodycheck` 설명(net8 도구가 net6 본체를 검사)을 바로잡고, Dead End 25(편집 도구의 `\uXXXX` 이스케이프 리터럴화)를 추가했습니다.
- **업데이트 내성**: 이번 회차 대상(BMS 파서·툴링)에 게임 버전 의존 코드가 없어 변경 없음.

### 풀코스 2회차 (2026-12-17): `.bme`/`.bml` 차트 인식
- **`CustomAlbum.ResolveBmsPaths` 차트 확장자 확장**: 앨범 스캔이 `.bms`만 차트로 인정해, BMS 패키지에 흔한 `.bme`(7/9키 확장)·`.bml`(롱노트)만 든 폴더는 차트 없이 Starting Point 원본 패턴으로 플레이됐습니다. 두 형식은 `.bms`와 문법이 같고 7키 채널(18/19)은 `NormalizeToCoreChannel`이 이미 4레인으로 접으므로 그대로 인식합니다. 같은 역할에 여러 확장자가 있으면 `.bms` → `.bme` → `.bml` 순(난이도 파일은 정확한 이름 `cosmic.*`이 우선)으로 결정적으로 고르고, 여러 개일 때의 경고도 실제 선택 파일을 가리킵니다. `.pms`(팝픈 9키)는 채널 배치가 달라 제외했습니다.
- **테스트 보강**: `CustomAlbumTests.TryLoad_RecognizesBmeAndBmlCharts`, `TryLoad_PrefersBmsOverBmeForSameRole`.
- **문서**: README·`GUIDE_CUSTOM_ALBUM.md` 차트 탐색 규칙 갱신.
- **감사 결과 변경 없음**: `CustomConfig`(로드·누락 키 추가·인코딩 보존), `CustomTrackInfo`, `CustomAlbumRegistry`(스캔은 시작·`TrackSelector.Set` 때만 호출돼 병목 아님)는 이상 없음. 업데이트 내성: 대상 코드에 게임 버전 의존 없음.

### 풀코스 3회차 (2026-12-17): 음원 형식 판별 — AAC ADTS/M4A를 MP3로 오인하던 문제
- **`AudioFormatLogic.Sniff` MPEG 프레임 판정 강화**: 0xFF 뒤 11비트 동기만 보던 검사가 AAC ADTS(12비트 동기 + 레이어 00)까지 MP3로 보고 `AudioType.MPEG`로 요청했습니다. 이제 ADTS는 `AacAdts`, MP4/M4A(`ftyp` 상자)는 `Mp4`로 따로 판별하고, MPEG 프레임은 예약 버전(01)·예약 레이어(00)를 제외합니다.
- **AAC/M4A 재생 불확실 안내 (`DescribeUncertain`)**: Windows Unity의 AAC 디코딩 여부는 실기로 확인하지 못해 Opus/FLAC처럼 막지 않고 확장자대로 시도하되, 시작 시 `[Album]`·로드 시 `[CustomBgm]` 경고로 "소리가 안 나면 Vorbis/MP3로 변환"과 ffmpeg 명령을 남깁니다(유튜브 추출 `.m4a`를 `.mp3`로 이름만 바꾼 경우 등).
- **테스트 보강**: `AudioFormatLogicTests.Sniff_SeparatesAacAndMp4FromMpegFrames`, `DescribeUncertain_OnlyForAacFamily`, `ContradictsExtension` AAC/MP4 케이스 4건.
- **문서**: README·`GUIDE_CUSTOM_ALBUM.md` 코덱 주의, `build-and-deploy.md` BGM 첫 로드 실패 한계에 AAC 경로 추가.
- **줄바꿈 정리**: 이전 회차 편집으로 작업 트리에서 LF가 된 17개 파일을 레포 관례(`core.autocrlf=true`, 작업 트리 CRLF·인덱스 LF)대로 CRLF로 되돌렸습니다(커밋 내용 변화 없음).
- **감사 결과 변경 없음**: `CustomJacketSupport`(크기 상한·실패 캐시·포인터 가드), `FileStampSupport`/`FileStampPathLogic`(스로틀 캐시 상한·file URI), `AssetCacheEvictionLogic`, `CustomBgmSupport` 캐시·프리로드는 이상 없음. 업데이트 내성: 대상 훅은 이미 `PatchSpec` 대체 이름(`LoadBgmClip`/`LoadPreviewBGM`/`LoadJacketImage` 등)과 `TryInvokeSingleArgCallback` 반사 호출이라 추가 작업 없음. 병목: 커서 이동 경로는 캐시 적중 시 사전 조회 3회뿐이라 변경 없음.

### 풀코스 4회차 (2026-12-17): 릴리즈 스크립트 PS 5.1 오프라인 중단 수정·로컬 미러 동기화, Dead End 색인 일관성 테스트
- **`tools/release.ps1` 오프라인 dry-run 중단 수정**: 기본 실행의 `git fetch origin --tags --quiet 2>$null`이 Windows PowerShell 5.1 + `$ErrorActionPreference='Stop'`에서 stderr 한 줄로 종료 오류를 던져, "fetch 실패 시 경고 후 계속" 분기에 닿지 못하고 스크립트가 멈췄습니다(`git fetch nosuchremote 2>$null`로 실측). 종료 코드만 보는 `Invoke-GitQuery`로 바꾸고, 태그 푸시 실패 시 로컬 태그 삭제(`git tag -d`)도 같은 방식으로 감쌌습니다(Dead End 26).
- **`-Publish` 로컬 백업 미러 동기화**: `local` 리모트가 있으면 origin 태그 푸시 직후 `main`과 새 태그를 `local`에도 푸시합니다. 백업은 보조라 실패해도 경고(수동 명령 포함)만 남기고 릴리즈는 계속합니다. 예전에는 문서에만 "수동으로 맞출 것"이라 적혀 있었습니다.
- **`RepositoryConsistencyTests.DeadEnds_NumberingIsContiguous_AndIndexRangesMatch` 추가**: `dead-ends.md` 번호가 1부터 빠짐없이 이어지는지, AGENTS.md·`docs/README.md`의 "Dead Ends 1~N" 색인이 마지막 번호와 같은지 확인합니다(v1.3.19에서 손으로 맞췄던 범위 드리프트 재발 방지).
- **문서**: Dead End 26(PS 5.1 `2>$null` 함정) 추가, 색인 1~26, AGENTS.md 릴리스 줄·`build-and-deploy.md` 릴리즈 절차에 `local` 동기화 반영.
- **감사 결과 변경 없음**: `Core/`(`HookHealth` 지문·ACF 확인, `GameVersionLogic`, `ModEntry` 단계 격리), `Hooks/Patches/`(`TrackRecordSaveGuardPatch` fail-closed 분기, `JudgeAllPerfectPatch`·`TrackUnlockAllPatch` 증분 재시도·열거형 동일성 검사), `scripts/*.ps1`(이미 `Continue` 구간에서 네이티브 호출), CI 워크플로·`build.bat`·csproj 배포 타깃은 이상 없음. 업데이트 내성: 대상 훅은 이미 `ResolveGameType` 짧은 이름 폴백·대체 이름·열거형 값 검증을 갖춰 추가 작업 없음. 병목: 재시도는 어셈블리 수가 바뀔 때만 돌아 변경 없음.

### 풀코스 5회차 (2026-12-17): 핫패스 훅 예외 로그 단계 억제
- **`LogRepeatedHookFailure` + `RepeatedLogLogic`**: 곡 선택 커서 이동·화면 갱신마다 불리는 훅의 바깥 `catch`(`CustomBgmLoaderPatch`/`CustomJacketLoaderPatch` Prefix, `FocusedTrackViewerPostfix`, `LevelSelectorDisplaySupport`의 선택 화면 두 진입점, 공용 `HookPrefix`/`HookPostfix`)가 예외마다 경고·오류를 한 줄씩 남겨, 게임 업데이트로 같은 예외가 반복되면 커서를 움직일 때마다 로그 파일을 썼습니다. 이제 (위치, 예외 형식)별로 1·10·100·1000…번째만 남기고 몇 번째인지 적습니다(키 256개 상한). 메시지 머리 태그(`[CustomBgm]`·`[CustomJacket]`·`[CustomLevel]`·`[HookInvoke]`)는 그대로라 트러블슈팅 맵은 바뀌지 않으며, 공용 훅은 메서드 이름을 함께 적어 어느 훅인지 보입니다.
- **테스트 보강**: `RepeatedLogLogicTests`(경계값 12건 + 1~1000 중 4회).
- **문서**: `rationale.md`(핫패스 예외 로그 억제), README 로그 억제 설명.
- **감사 결과 변경 없음**: `Probes/Notes/HookNoteProbes.BmsInject`(원본 보존 순서·호환성 검사·경고 상한), `TrackSelectorHookSupport`(복제본 재사용·포인터 집합), `FocusedTrackViewerProbe`(화이트리스트·토큰 중복 방지)는 이상 없음. 업데이트 내성: 대상 훅은 이미 대체 이름·형식 폴백을 갖춰 추가 작업 없음(위 로그 억제가 업데이트 직후 로그 폭주를 막는 몫).

## [1.4.0] - 2026-12-17

### 마이너 버전 승격 (`v1.3.19` → `v1.4.0`)
- **마이너 버전 승격**: 누적 13차 감사(`v1.3.1`~`v1.3.19`) 반영에 따른 패치 번호(`19`) 10 초과 정돈 및 마이너 릴리즈 발행.
- **검증 유지**: Release 빌드, 단위 테스트 283건, `tools/bodycheck`, `scripts/check_text_hygiene.py` 전 항목 통과 확인.

## [1.3.19] - 2026-12-16

### 문서 인덱스·AGENTS 불변 규칙 동기화 및 핸드오버 일관성 테스트 추가 (13차 감사 20회차)
- **`docs/README.md` 최신화**: 누락된 `game-environment.md`·`hooking-targets.md` 링크를 추가하고 Dead Ends 범위를 `1~24`로 동기화했습니다.
- **`AGENTS.md` 최신화**: 불변 규칙 7번에 패치 버전 50 이상 시 마이너 승격 규칙을 명문화했습니다.
- **`RepositoryConsistencyTests.AgentsMd_HandoverLinks_ExistAndGameEnvironmentMatchesConstants` 추가**: `AGENTS.md`의 모든 상대 `.md` 링크 실존 여부와 `docs/handover/game-environment.md`의 Steam App/Build ID 일치를 자동 검증하도록 고정했습니다.

## [1.3.18] - 2026-12-16

### 텍스트 위생 검사 범위 확대 및 분석 스크립트 Python 탐색 통일 (13차 감사 19회차)
- **`scripts/check_text_hygiene.py` 확장자 확대**: `.slnx`·`.xml` 파일을 검사 대상에 포함해 솔루션 파일(`STARGAZER custom chart.slnx`)까지 UTF-8·제어 문자 위생을 검증하도록 보강했습니다.
- **`scripts/decompile.ps1`·`disasm.ps1`·`slice.ps1` Python 실행기 폴백 통일**: `tools/release.ps1`과 동일하게 `python` → `python3` → `py` 순으로 탐색하도록 개선했습니다.

## [1.3.17] - 2026-12-16

### 트랙 선택·자켓·포커스 뷰어 할당 최적화 및 제네릭/포인터 가드 보강 (13차 감사 18회차)
- **`TrackSelectorCollectionSupport`·`TrackSelectorReflectionSupport` 정적 후보 배열 재사용**: 트랙 목록 스캔(`GetTrackIdText`)과 메타데이터/아티스트 조회에서 호출마다 생성되던 `params string[]` 후보 배열을 `static readonly` 필드로 끌어올렸습니다.
- **`FocusedTrackViewerProbe.FilterFocusedTrackViewerMethods` 제네릭 필터 일관화**: `IsGenericMethodDefinition`·`ContainsGenericParameters`까지 차단하도록 보강했습니다.
- **`CustomJacketSupport.LoadCustomJacketSprite` `Sprite.Create` 포인터 가드**: 생성된 `Sprite`가 널/해제 포인터일 때 텍스처를 안전하게 파괴하고 실패 캐시에 기록하도록 보강했습니다.

## [1.3.16] - 2026-12-16

### 트랙 복제 IL2CPP 생존 가드 및 순수 선택 로직 널 입력 방어 (13차 감사 17회차)
- **`TrackSelectorCloningSupport` 포인터 가드 보강**: `CopyFieldsAndProperties`의 `source`/`target`과 `CloneTrackData`의 `assignedMeta`에 `UnwrapAliveIl2Cpp`를 적용해 해제된 네이티브 래퍼 복사를 차단했습니다.
- **`CloneSourceSelection.Pick`·`CustomTrackInjectionLogic.FindAlbumsMissingFromList` 널 입력 가드**: 널 컬렉션/셀렉터 입력 시 예외 대신 안전한 기본값을 반환하도록 보강했습니다.
- **테스트 보강**: `CloneSourceSelectionTests.Pick_HandlesNullInputsSafely`를 추가했습니다.

## [1.3.15] - 2026-12-16

### 커스텀 BGM 로더 무할당 스니핑·포인터 가드 및 후보 배열 정적화 (13차 감사 16회차)
- **`CustomBgmSupport.Loader.ResolveAudioTypeForFile` `stackalloc` 전환**: 음원 형식 판별 버퍼를 힙 배열 대신 `stackalloc byte[AudioFormatLogic.SniffLength]`로 전환했습니다.
- **`LoadCustomAudioClipCoroutine` `AudioClip` 포인터 가드 보강**: 캐시 등록 및 `finally` 정리 경로에서 `Pointer != IntPtr.Zero`를 확인해 해제된 네이티브 클립 접근을 차단했습니다.
- **`CustomBgmSupport.UpdateCustomChartPlayState` 정적 후보 배열 재사용**: 플레이 진입마다 생성되던 멤버 후보 배열 3종을 `static readonly` 필드로 끌어올렸습니다.

## [1.3.14] - 2026-12-16

### 노트 연출 비유한수(NaN/Infinity) 방어 강화 (13차 감사 15회차)
- **`NoteMotionLogic.ComputeChaosOffset`·`ComputeSwayOffset` 비유한수 가드 보강**: `velocityX`/`velocityY`/`speedHz`/`phase`/`dampingTime`의 `NaN`/`Infinity` 입력으로 노트가 화면 밖으로 사라지는 현상을 차단했습니다.
- **`NoteMotionSupport.ApplyNoteMotion` 위치 기록 직전 유한성 검증**: `anchoredPosition` 쓰기 전 `float.IsFinite(offsetX) && float.IsFinite(offsetY)`를 확인하도록 보강했습니다.
- **테스트 보강**: `NoteMotionLogicTests.ComputeOffsets_ReturnZeroOnNonFiniteInputs`를 추가했습니다.

## [1.3.13] - 2026-12-16

### 난이도 UI 표시 IL2CPP 생존 가드 및 세터 해석 예외 격리 (13차 감사 14회차)
- **`LevelSelectorDisplaySupport` UI 항목 생존 가드 보강**: `selectionLevel`, `levelItem`, `levelUnit`, `levelText` 획득 시 `UnwrapAliveIl2Cpp`를 적용해 파괴된 Unity UI 오브젝트 접근을 차단했습니다.
- **`ResolveSingleStringSetterMethod` 모호성 폴백 예외 격리**: `AmbiguousMatchException` 이후 `DeclaredOnly` 재조회와 일반 리플렉션 예외까지 격리해 단일 후보 오류가 나머지 후보 탐색을 중단하지 않도록 보강했습니다.

## [1.3.12] - 2026-12-16

### SaveGuard 정적 후보 배열 재사용 및 비활성 세션 커스텀 트랙 차단 회귀 테스트 (13차 감사 13회차)
- **`TrackRecordSaveGuardPatch.Prefix` 후보 배열 재사용**: `SaveTrackRecord` 호출마다 생성되던 `params string[]` 후보 배열을 공용 정적 배열(`ResultPlayDataNames`, `ResultPlayTrackNames`)로 통합해 중복 정의와 할당을 제거했습니다.
- **테스트 보강**: `SaveGuardLogicTests.Evaluate_CustomTrack_AlwaysBlocked`에 `isCustomPlayActive=false` 상태에서도 주입 커스텀 트랙이 무조건 차단되는 회귀 케이스를 추가했습니다.

## [1.3.11] - 2026-12-16

### 전곡 해금 제네릭 게터 필터·진단 보강 및 올 퍼펙트 시그니처 테이블 정적화 (13차 감사 12회차)
- **`TrackUnlockAllPatch` 제네릭 게터 필터 및 `ELockType` 진단 보강**: `PatchGetter`/`FindGetterByName`에서 `IsGenericMethod`·`ContainsGenericParameters`까지 차단하고, `ELockType` 미발견 시 `[Health]` 요약에 `"ELockType 미발견"` 사유를 명시하도록 개선했습니다.
- **`JudgeAllPerfectPatch` 시그니처 후보 배열 정적화**: 지연 재시도 시 매번 생성되던 메서드 이름·파라미터 시그니처 배열을 `static readonly` 필드로 끌어올렸습니다.

## [1.3.10] - 2026-12-16

### 리플렉션 경계 전역 IL2CPP 생존 가드 및 팩토리 인자 재사용 (13차 감사 11회차)
- **`ReflectionSupport` 핵심 진입점 IL2CPP 포인터 가드 통합**: `TryGetMemberValue`, `TryGetMemberByType`, `TrySetValueByNameCandidates` 진입 시 `UnwrapAliveIl2Cpp`를 적용해 모드 전체의 리플렉션 읽기/쓰기가 해제된 네이티브 래퍼·파괴된 Unity 객체를 안전하게 차단하도록 보강했습니다.
- **`InstantiateIl2CppObject` `ScriptableObject` 인자 배열 재사용**: 캐시된 `ScriptableObject.CreateInstance` 팩토리 호출마다 `new object[]` 배열을 새로 할당하던 비용을 클로저당 1회 생성으로 줄였습니다.
- **`PatchTargetSupport.ResolveGameType` 빈 이름 가드 추가**: `string.IsNullOrWhiteSpace(fullName)` 조기 반환을 추가했습니다.

## [1.3.9] - 2026-12-16

### 패치 해석 정규식 타임아웃·제네릭 필터 및 빈 입력 방어 (13차 감사 10회차)
- **`PatchResolutionLogic.LambdaNamePattern` 타임아웃 격리**: 람다 이름 정규식에 1초 타임아웃을 부여하고 `TryParseLambdaName`에서 빈 문자열 및 `RegexMatchTimeoutException`을 안전하게 격리했습니다.
- **`PatchResolutionLogic.FindUniqueMethodAcrossTypes` 제네릭 메서드 필터 보강**: `IsGenericMethodDefinition`뿐 아니라 `IsGenericMethod`·`ContainsGenericParameters`까지 제외해 게임 전체 시그니처 탐색 폴백이 제네릭 메서드를 Harmony 대상으로 넘기지 않도록 보강했습니다.
- **`PickByNamespaceAffinity` 빈 입력 가드 및 테스트 추가**: 빈 기대명/후보 목록에 대한 방어와 단위 테스트를 추가했습니다.

## [1.3.8] - 2026-12-16

### 공용 훅·이중래퍼 포인터 가드 및 LRU 방출 빠른 경로 보강 (13차 감사 9회차)
- **`HookInvocationSupport.TryEnablePlayerBaseAutoPlay` 정리**: 수동 `Pointer == IntPtr.Zero` 검사를 `UnwrapAliveIl2Cpp`로 통합해 파괴된 Unity 객체까지 차단하고, 세터 호출용 인자 배열을 `SingleTrueArg` 정적 재사용으로 전환했습니다.
- **`HookInvocationSupport.DualWrapper` 콜백 포인터 가드**: 비동기 `onCompleted` 래퍼 실행 시 `pattern.Pointer != IntPtr.Zero` 및 `origAction.Pointer != IntPtr.Zero`를 확인해 씬 언로드 후 해제된 네이티브 델리게이트 호출을 방지했습니다.
- **`AssetCacheEvictionLogic.SelectOldestEvictableKey` 빠른 경로**: 빈 캐시 조기 반환 및 `pinnedKeys.Count == 0`일 때 핀 검사 생략을 추가했습니다.
- **테스트 보강**: `AssetCacheEvictionLogicTests.SelectOldestEvictableKey_HandlesEmptyCacheAndEmptyPinnedKeys`를 추가했습니다.

## [1.3.7] - 2026-12-16

### 텍스트 리더·URI 변환 버퍼 및 배열 할당 최적화 (13차 감사 8회차)
- **`SafeTextReader.DecodeBytes` 길이 인자 직접 전달**: `ReadAllLines`의 부분 읽기 시 `Array.Resize` 전체 복사를 제거하고 읽은 길이(`totalRead`)를 직접 디코딩하도록 개선했습니다.
- **`SafeTextReader.DetectStreamEncoding` 소형 파일 프로브 버퍼 축소**: `info.txt`/`config.txt` 등 소형 텍스트 파일 검사 시 무조건 8KB 버퍼를 할당하지 않고 파일 크기에 맞춰 할당하도록 최적화했습니다.
- **`FileStampPathLogic.ToFileUri` 빈 입력 방어 및 무배열 분할**: 빈 경로 입력 시 `string.Empty`를 안전하게 반환하고 `Split('/')` 배열 할당을 `IndexOf('/')` 스캔으로 대체했습니다.
- **테스트 보강**: `FileStampPathLogicTests.ToFileUri_EscapesEverySegmentButKeepsDriveAndHost`에 빈 문자열 케이스를 추가했습니다.

## [1.3.6] - 2026-12-16

### 설정 파일 전각 불리언 파싱 지원 및 오타 제안 정규화 캐싱 (13차 감사 7회차)
- **`CustomConfig.ParseBool` 전각 IME 입력 지원**: `NormalizeNumberText(text).ToLowerInvariant()`를 적용해 한글/CJK IME 전각 입력(`１`, `０`, `ｔｒｕｅ`, `ｆａｌｓｅ`)도 정상적으로 불리언 값으로 해석되도록 개선했습니다.
- **`ConfigEntry.NormalizedKey` 사전 계산**: `FindUnknownKeys`가 알 수 없는 키를 검사할 때마다 알려진 설정 키를 반복 정규화하던 할당을 제거했습니다.
- **테스트 보강**: `CustomConfigTests.LoadFromFolder_ReadsFullWidthBooleanValues`를 추가했습니다.

## [1.3.5] - 2026-12-16

### 커스텀 앨범 0바이트 후보 우회 및 오디오 스니핑 무할당 전환 (13차 감사 6회차)
- **`CustomAlbum.FindFirstCandidate` 0바이트 후보 제외**: `music.ogg`·`jacket.png` 같은 우선 이름 후보가 0바이트 빈 파일일 때 건너뛰고 비어 있지 않은 다음 후보(`music.mp3`·`cover.jpg` 등)로 폴백하도록 보강했습니다.
- **`CustomAlbum.WarnIfUnplayableAudio` `stackalloc` 전환**: 앨범 스캔 시 음원 헤더 스니핑 버퍼를 힙 배열 대신 `stackalloc byte[AudioFormatLogic.SniffLength]`로 전환해 불필요한 할당을 제거했습니다.
- **테스트 보강**: `CustomAlbumTests.TryLoad_SkipsZeroByteNamedMusicAndJacketCandidates`를 추가했습니다.

## [1.3.4] - 2026-12-16

### 노트 프로브·컬렉션 접근자 IL2CPP 포인터 가드 및 정적 멤버 필터 보강 (13차 감사 5회차)
- **`CompiledMemberHelper` 정적 멤버 사전 차단**: `BuildObjectSetter`, `BuildDoubleSetter`, `BuildObjectGetter`, `BuildIntGetter`, `BuildIntIndexerGetter`, `BuildCollectionAdd`, `BuildCollectionClear`에 `IsStatic` 가드를 추가해 정적 멤버 컴파일 시 불필요한 예외 발생을 방지했습니다.
- **`TryGetCollectionCount` IL2CPP 생존 가드 추가**: 진입 시 `UnwrapAliveIl2Cpp`로 해제된 네이티브 컬렉션 래퍼 접근을 차단했습니다.
- **`HookNoteProbes.ProbeNoteArrayMembers` `IntPtr` 중복 배제**: `layersValue`에 `UnwrapAliveIl2Cpp`를 적용하고, `extraLayerAreas` 구성 시 `ReferenceEquals`뿐 아니라 IL2CPP `IntPtr` 동일성까지 비교해 동일 네이티브 `List<Area>`가 보조 레이어로 오인 삭제되지 않도록 보강했습니다.

## [1.3.3] - 2026-12-16

### BMS 주입 경로 IL2CPP 생존 가드·폴백 실패 감지 및 GCD 오버플로 방어 (13차 감사 4회차)
- **`BmsInjectionMath.Gcd` `long.MinValue` 오버플로 방어**: `Math.Abs(long.MinValue)` 예외 가능성을 `ulong` 변환 연산으로 제거했습니다.
- **`HookNoteProbes.BmsInject` IL2CPP 포인터 가드 보강**: `templateLength`, `templateBeatInfo`, `templateProp`, `templateExprHolder`, `notesValue` 획득 시 `UnwrapAliveIl2Cpp`를 적용해 해제된 네이티브 래퍼 접근을 차단했습니다.
- **`TryCreateNoteAtPosition` 폴백 쓰기 결과 검증**: 게임 업데이트로 노트 멤버 이름이 바뀌어 `TargetLaneUid`·`BeatInfo` 폴백 쓰기가 실패했을 때 `true`를 반환해 깨진 노트가 조용히 삽입되지 않고 `notesFailed`로 집계되도록 수정했습니다.
- **테스트 보강**: `BmsInjectionMathTests.Gcd_HandlesNegativeAndZeroInputsSafely`에 `long.MinValue` 케이스를 추가했습니다.

## [1.3.2] - 2026-12-16

### BMS 변속 마디 분할 경계 정확도·단일 패스 배정 및 빈 파일 조기 반환 (13차 감사 3회차)
- **`BmsChart.PostProcess.PopulateTimelineMeasures` 마디 끝점 변속 분리**: `pos >= 1.0 - 1e-9` 위치의 변속이 현재 구간 BPM을 덮어쓰지 않고 `trailingBpm`으로 다음 마디에만 이월되도록 수정했습니다.
- **변속 서브 마디 노트 배정 단일 패스화**: 분할된 서브 마디마다 전체 노트를 반복 순회(`O(S*N)`)하던 구조를 노트당 단일 패스로 정확히 하나의 서브 마디에 배정하도록 개선해 경계 중복/누락 위험과 불필요한 순회를 제거했습니다.
- **`BmsChart.Parsing.TryParseInternal` 빈 파일 조기 반환**: 읽은 줄이 0개일 때 중간 컬렉션 할당 없이 즉시 빈 `BmsChart`를 반환하도록 개선했습니다.
- **테스트 보강**: `BmsChartTests.TryParse_MidMeasureMultiBpmSplit_AssignsEveryNoteToExactlyOneSubMeasure`를 추가했습니다.

## [1.3.1] - 2026-12-16

### Core 업데이트 판정·지문 파싱 및 HookHealth 입력 가드 보강 (13차 감사 2회차)
- **`GameVersionLogic.IsUpdatePending` 음수 `StateFlags` 거짓 경고 차단**: `long.TryParse(..., NumberStyles.Integer)` 대신 `ulong.TryParse(..., NumberStyles.None)`을 사용해 손상된 음수 ACF 값(`-1`, `-2`)이 비트 마스크에 걸려 업데이트 대기로 오판되는 문제를 방지했습니다.
- **`GameVersionLogic.TryGetPart` 무할당 스캔 전환**: `Substring`+`Split('|')` 배열 할당을 `IndexOf` 기반 스캔으로 교체했습니다.
- **`HookHealth.Report`·`ReportCurrent` 빈 키 방어**: `string.IsNullOrWhiteSpace(feature)` 가드를 추가해 잘못된 호출자의 `ArgumentNullException` 전파를 차단했습니다.
- **테스트 보강**: `GameVersionLogicTests`에 음수 `StateFlags` 거부 케이스를 추가했습니다.

## [1.3.0] - 2026-12-16

### 마이너 버전 승격 및 릴리즈 파이프라인·문서 동기화 (13차 감사 1회차)
- **마이너 버전 승격 정책 도입**: 패치 버전이 50 이상을 넘어가면 마이너 버전을 올리는 규칙(`1.2.74` → `1.3.0`)을 `docs/handover/build-and-deploy.md`에 명문화했습니다.
- **`tools/release.ps1` 메타데이터 추출 복구**: `AGENTS.md` 경량화(`docs/handover/` 분리) 이후 `MelonLoader`/`Unity` 버전 정규식이 기본값으로만 폴백되던 문제를 수정해 `docs/handover/game-environment.md` 및 `AGENTS.md`에서 실제 버전을 추출하도록 보강했습니다.
- **선행 누적 변경 포함**: 대용량 파일(600줄 초과) 분할 리팩토링, BMS 단일/변속 마디 분할 개선(`BmsChart.PostProcess`·`BmsInjectionMath`), `AGENTS.md` 경량화 및 `docs/handover/` 구조화 변경을 포함해 릴리즈합니다.

## [1.2.74] - 2026-12-10

### 최종 정리·버전 일관성 테스트 및 문서화 최신화 (12차 감사 15회차)
- **`RepositoryConsistencyTests` `MelonInfo` 버전 일관성 검증 추가**: `Properties/AssemblyInfo.cs`의 `MelonInfo` 버전이 `.csproj` `<Version>` 및 `CHANGELOG.md` 최상단 버전과 일치하는지 단위 테스트에서 자동 검증하도록 보강했습니다.
- **`AGENTS.md` 최신화**: `System.Linq` 금지 테스트 가드 및 `UnwrapAliveIl2Cpp` 생존 검증 규칙을 문서에 반영했습니다.

## [1.2.73] - 2026-12-10

### `FocusedTrackViewerProbe` 정리 및 `System.Linq` 금지 단위 테스트 고정 (12차 감사 14회차)
- **`FocusedTrackViewerProbe` 정리**: `FocusedTrackViewerPostfix`의 중복 IL2CPP/Unity 생존 검사를 `UnwrapAliveIl2Cpp`로 통합하고, `FilterMethodsByName`/`FindAlternateMatchesInPriorityOrder`의 미매칭 빈 리스트 할당을 `EmptyMethods` 정적 재사용으로 제거했습니다.
- **`RepositoryConsistencyTests.RuntimeSrc_DoesNotUseSystemLinq` 추가**: `STARGAZER custom chart/src/` 런타임 경로에 `using System.Linq;`가 재유입되지 않도록 테스트로 고정했습니다.

## [1.2.72] - 2026-12-10

### 자켓 캐시 해제 가드 및 0바이트 파일 조기 차단 (12차 감사 13회차 — `CustomJacketSupport`)
- **`EvictJacketCacheEntry` 네이티브 포인터 가드**: `Sprite`·`Texture2D` 파괴 전 `Pointer != IntPtr.Zero`를 확인해 이미 해제된 네이티브 객체 접근을 방지했습니다.
- **0바이트 자켓 조기 차단**: 빈 이미지 파일(`fileLength <= 0`)일 때 불필요한 `Texture2D` 생성·파괴를 건너뛰고 실패 캐시에 기록하도록 개선했습니다.

## [1.2.71] - 2026-12-10

### 지문 파일 공유 잠금·ACF 정규식 타임아웃 격리 (12차 감사 12회차 — `HookHealth`·`GameVersionLogic`)
- **`HookHealth.CheckBinaryFingerprint` `FileShare.Delete` 적용**: `.game-fingerprint` 읽기에도 `FileShare.ReadWrite | FileShare.Delete`를 적용해 외부 동기화/백업 중 공유 위반을 방지했습니다.
- **`GameVersionLogic.TryReadAcfValue` 타임아웃 예외 격리**: `RegexMatchTimeoutException` 발생 시 예외를 전파하지 않고 `null`을 반환하도록 보강했습니다.

## [1.2.70] - 2026-12-10

### Dual-Wrapper 및 레인 UID 탐색 IL2CPP 포인터 가드 (12차 감사 11회차 — `HookInvocationSupport`·`HookNoteProbes.BmsInject`)
- **`TryWrapPatternLoaderOnCompleted` 생존 가드**: `PatternLoader` 인스턴스(`UnwrapAliveIl2Cpp`)와 `origAction.Pointer != IntPtr.Zero`를 확인해 해제된 로더·델리게이트를 감싸지 않도록 보강했습니다.
- **`ResolveLaneUidsInOrder` 생존 가드**: `Layer.Lanes` 및 각 `Lane` 항목에 `UnwrapAliveIl2Cpp`를 적용해 파괴된 레인 객체 접근을 방지했습니다.

## [1.2.69] - 2026-12-10

### Unity 생존 가드 강화 및 리플렉션 헬퍼 중복 제거 (12차 감사 10회차 — `ReflectionSupport`)
- **`UnwrapAliveIl2Cpp` 파괴된 Unity 객체 감지 추가**: `Il2CppObjectBase.Pointer == IntPtr.Zero`뿐 아니라 `UnityEngine.Object == null`까지 함께 확인해 `Destroy`된 Unity 컴포넌트/에셋을 안전하게 걸러내도록 보강했습니다.
- **`ResolveReadableProperty`·`ResolveWritableProperty` 통합**: 중복된 계층 프로퍼티 탐색 로직을 `ResolveIndexlessProperty` 단일 헬퍼로 통합했습니다.

## [1.2.68] - 2026-12-10

### 경계값 방어 및 테스트 보강 (12차 감사 9회차 — `CustomAlbum`·`BmsChart`)
- **`CustomAlbum.FindLargestAudio` 0바이트 파일 제외**: 빈(0바이트) `.ogg` 파일이 있을 때 비어 있지 않은 `.mp3` 등 유효한 음원 폴백을 가리지 않도록 건너뛰게 했습니다.
- **`BmsChart` 채널 08 `double.IsFinite` 가드 추가**: 확장 BPM 참조(`refBpm`) 적용 시 비유한수(`NaN`/`Infinity`)를 방어했습니다.
- **테스트 보강**: `CustomAlbumTests.TryLoad_SkipsZeroByteOggInFindLargestAudio_AndFallsBackToMp3` 추가.

## [1.2.67] - 2026-12-10

### 트랙 선택·메타데이터 IL2CPP 포인터 가드 보강 (12차 감사 8회차 — `TrackSelectorHookSupport`·`TrackSelectorReflectionSupport`)
- **`TrackSelectorHookSupport.HandleTrackSelectorSetTracks` 생존 가드**: `tracks` 컬렉션 및 순회 항목(`item`)에 `UnwrapAliveIl2Cpp`를 적용해 파괴된 IL2CPP 래퍼가 주입·비커스텀 목록에 섞이지 않도록 보강했습니다.
- **`TrackSelectorReflectionSupport` 포인터 가드**: `CreateClonedArtistInfosDictionary`의 `src.Pointer != IntPtr.Zero` 검사 및 `GetTrackMetaDataObject`의 `UnwrapAliveIl2Cpp` 가드를 추가했습니다.

## [1.2.66] - 2026-12-10

### 콜백·제네릭 메서드 패치 방어 보강 (12차 감사 7회차 — `ReflectionSupport.Instantiation`·`PatchTargetSupport`)
- **`TryInvokeSingleArgCallback` IL2CPP 생존 가드**: 콜백 호출 전 `UnwrapAliveIl2Cpp`로 해제된 IL2CPP 델리게이트 접근을 차단했습니다.
- **`PatchTargetSupport.GetAllMethods` 미완성 제네릭 필터 추가**: `!m.ContainsGenericParameters` 조건을 추가해 열린 제네릭 메서드가 Harmony 패치 후보로 올라오지 않도록 방어했습니다.

## [1.2.65] - 2026-12-10

### 노트 연출 IL2CPP 포인터 가드 및 정리 정확도 강화 (12차 감사 6회차 — `NoteMotionSupport`)
- **`TryGetNoteRectTransform`·`TryGetLaneKey` 포인터 가드 보강**: `Component`, `Transform`, `RectTransform`, `parent`의 Unity `== null` 검사에 더해 `Pointer != IntPtr.Zero`를 확인하도록 보강했습니다.
- **`PruneNoteMotionStates` 생존 판정 보강**: `RectTransform.Pointer != IntPtr.Zero`를 함께 확인해 네이티브 포인터가 해제된 노트 상태가 적시에 정리되도록 개선했습니다.

## [1.2.64] - 2026-12-10

### BMS 템플릿 탐색·컬렉션 열거 IL2CPP 포인터 가드 강화 (12차 감사 5회차 — `HookNoteProbes`)
- **`HookNoteProbes.ProbeNoteArrayMembers` 생존 가드**: `Pattern`, `Layer`, `Area`, `Note` 템플릿 탐색 전 단계에 `UnwrapAliveIl2Cpp`를 적용해 파괴되거나 널 포인터인 IL2CPP 객체가 템플릿으로 선택되지 않도록 보강했습니다.
- **`HookNoteProbes.Collection` 가드 및 할당 정리**: `EnumerateCollectionItems` 진입 시 `UnwrapAliveIl2Cpp`를 확인하고, `GetCollectionAccessor`의 `get_Item` 탐색용 `SingleIntParamTypes`를 정적 재사용하도록 정리했습니다.

## [1.2.63] - 2026-12-10

### BGM 캐시·IL2CPP 포인터 가드 및 I/O 격리 (12차 감사 4회차 — `CustomBgmSupport`)
- **`TryGetCachedCustomBgm` 네이티브 포인터 검증 보강**: 캐시 적중 시 `cached.Clip.Pointer != IntPtr.Zero`를 함께 확인해 파괴된 `AudioClip` 반환을 방지했습니다.
- **`LogBgmDebugFileInfo` 앨범별 예외 격리**: 개별 앨범 음원 파일 조회(`FileInfo`) 중 I/O 예외가 발생해도 나머지 앨범 확인이 중단되지 않도록 격리했습니다.
- **`DescribeAudioClip` 파괴된 클립 가드**: `clip.Pointer == IntPtr.Zero`일 때 즉시 `<AudioClip destroyed>`를 반환하도록 보강했습니다.

## [1.2.62] - 2026-12-10

### IL2CPP 트랙 복제·캐스팅 안전 가드 강화 (12차 감사 3회차 — `TrackSelectorCollectionSupport`·`TrackSelectorCloningSupport`)
- **`TryGetInjectedClone` 생존 검증 보강**: 캐시된 커스텀 트랙 클론 반환 전 `UnwrapAliveIl2Cpp` 및 네이티브 포인터 일치 여부를 확인하고, 무효화된 엔트리는 즉시 정리해 새 클론을 생성하도록 개선했습니다.
- **`CastToType`·`CloneTrackData` 포인터 가드 추가**: `TryCast`/메타데이터 복제 진입 전 `UnwrapAliveIl2Cpp`로 해제된 IL2CPP 래퍼 접근을 차단했습니다.

## [1.2.61] - 2026-12-10

### 중복 제거 및 IL2CPP 포인터 가드 보강 (12차 감사 2회차 — `JudgeAllPerfectPatch`·`LevelSelectorDisplaySupport`)
- **`JudgeAllPerfectPatch` 핸들러 중복 제거**: `BufferProcess_Prefix`와 `JudgementWidget_Watch_Prefix`의 공통 `TickEventData` BLUE 강제 로직을 `ForceBlueJudgement` 헬퍼로 통합했습니다.
- **`LevelSelectorDisplaySupport` IL2CPP 생존 가드·결과 폴백 보강**: `ApplyCustomLevelDisplay`, `ApplyCustomLevelDisplayToFocusedViewer`, `ApplyCustomLevelDisplayToPlayScene`, `HandleResultPlayInfoLevelDisplay` 진입 시 `UnwrapAliveIl2Cpp` 검사를 추가해 파괴된 오브젝트 접근을 차단하고, 결과 화면 `PlayData`/`PlayTrack` 대체 필드 후보(`Args`/`TrackData`)를 보강했습니다.

## [1.2.60] - 2026-12-10

### 파일 I/O 공유 잠금 일관성 강화 (12차 감사 1회차 — `SafeTextReader`·`CustomJacketSupport` `FileShare.Delete` 통일)
- **`SafeTextReader.EnumerateLines` `FileShare.Delete` 허용**: 스트리밍 헤더 스캔 경로에서도 `FileShare.ReadWrite | FileShare.Delete`를 사용하도록 보강해 외부 편집기·동기화 도구의 원자적 파일 교체 중 공유 위반을 방지했습니다.
- **`CustomJacketSupport.LoadCustomJacketSprite` `FileShare.ReadWrite | FileShare.Delete` 적용**: `File.ReadAllBytes` 대신 `FileStream`으로 읽어 외부 도구 점유 중에도 자켓 로딩이 실패하지 않도록 개선했습니다.
- **테스트 보강**: `SafeTextReaderTests.EnumerateLines_AllowsConcurrentWriteAndDeleteShare` 추가.

## [1.2.59] - 2026-12-10

### 최종 정리 및 문서화 (11차 감사 15회차 — `System.Linq` 완전 제거·`AGENTS.md` 최신화)
- **`PatchTargetSupport` 미사용 `System.Linq` 제거**: 모드 본체 소스(`STARGAZER custom chart/src/`) 전체에서 `using System.Linq;` 의존성을 완전히 제거했습니다(식 트리 컴파일용 `System.Linq.Expressions`만 유지).
- **`AGENTS.md` 최신화**: 런타임 `System.Linq` 미사용 원칙 및 외부 파일 읽기 `FileShare.ReadWrite | FileShare.Delete` 규칙을 문서에 반영했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.58] - 2026-12-10

### 파일 I/O 안정성 강화 (11차 감사 14회차 — `SafeTextReader`·`CustomConfig` 공유 잠금 방어)
- **`SafeTextReader`·`CustomConfig` `FileShare.Delete` 허용**: `ReadAllLines`, `DetectFileEncoding`, `DetectWritableEncoding`에서 파일을 열 때 `FileShare.ReadWrite | FileShare.Delete`를 사용해 외부 편집기나 동기화 도구의 원자적 저장·치환 중 공유 위반이 발생하지 않도록 보강했습니다.
- 감사 결과(`FileStampSupport`): 스탬프 캐시 상한(`MaxStampCacheEntries`) 및 예외 폴백이 정상 동작함을 확인했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.57] - 2026-12-10

### 안정성 및 파일 I/O 가드 (11차 감사 13회차 — `HookHealth` 정리·ACF 공유 잠금 방어)
- **`HookHealth` 미사용 `System.Linq` 제거 및 경로 예외 방어**: 불필요한 `using System.Linq;`를 제거하고, `ResolveGameDirectory`의 `Path.GetFullPath` 호출을 `try/catch`로 감싸 예외 시 현재 디렉터리로 폴백하도록 보강했습니다.
- **Steam ACF 읽기 공유 잠금 완화**: `CheckSteamBuild`에서 `appmanifest_*.acf`를 열 때 `FileShare.ReadWrite | FileShare.Delete`를 허용해 Steam 클라이언트의 동시 갱신 중 공유 위반을 방지했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.56] - 2026-12-10

### 업데이트 내성 강화 (11차 감사 12회차 — `TrackRecordSaveGuardPatch` 트랙 추출 폴백 보강)
- **`TrackRecordSaveGuardPatch.Prefix` 멤버 추출 폴백 보강**: `ITravelResultData`에서 `PlayData`/`TravelArgs`가 평탄화되거나 필드명이 바뀌더라도 트랙을 판별할 수 있도록 `Args`/`args`, `TrackData`/`trackData` 후보 및 `result` 직속 `ITrackData` 조회 폴백을 추가했습니다.
- 감사 결과(`SaveGuardLogic`): `ShouldPreservePlaySession`·`ShouldClearLevelSelectorAlbum`·`Evaluate`의 방어적 차단 분기가 정상 동작함을 확인했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.55] - 2026-12-10

### 안정성 강화 (11차 감사 11회차 — `NoteMotionSupport` 핫패스 IL2CPP 포인터 가드)
- **`NoteMotionSupport` 네이티브 포인터 생존 검사 보강**: 매 프레임 호출되는 `RestoreNoteBasePosition`과 `ApplyNoteMotion` 진입 시 `note.Pointer != IntPtr.Zero` 및 `RectTransform.Pointer != IntPtr.Zero` 검사를 추가해 파괴/해제 직후의 노트·트랜스폼 포인터 접근을 차단했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.54] - 2026-12-10

### 리팩터링 및 업데이트 내성 (11차 감사 10회차 — `TrackUnlockAllPatch` 중복 제거·제네릭 가드)
- **`TrackUnlockAllPatch` 중복 패치 적용 로직 통합**: `PatchGetter`와 `PatchMethod`에 중복돼 있던 프리픽스 조회·패치·등록 코드를 `ApplyPrefixPatch` 헬퍼로 통합했습니다.
- **할당 제거 및 제네릭 정의 가드**: `PatchGetter`의 enum getter 폴백 탐색에서 `List<MethodInfo>` 할당을 제거하고, `FindGetterByName`·enum 폴백 탐색에 `!candidate.IsGenericMethodDefinition` 가드를 추가했습니다.
- 감사 결과(`JudgeAllPerfectPatch`): 핫패스 핸들러 4개 모두 `ShouldApplyAllPerfect()`, `Pointer != IntPtr.Zero` 및 `WarnOnce` 예외 격리가 적용되어 있음을 확인했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.53] - 2026-12-10

### 안정성 및 리소스 관리 (11차 감사 9회차 — BGM·자켓 Unity/IL2CPP 생존 가드)
- **`CustomBgmSupport` 포인터 생존 검사**: `StartCustomAudioClipLoad` 캐시 적중 및 `EvictBgmCacheEntry` 파기 시 `AudioClip.Pointer != IntPtr.Zero` 검사를 추가해 네이티브 해제된 클립 재사용·이중 해제를 방지했습니다.
- **`CustomJacketSupport` 포인터 생존·안전 파기 가드**: `CustomJacketCache` 적중 시 `Sprite`/`Texture2D`의 `Pointer != IntPtr.Zero` 검사를 추가하고, 로드 실패 `catch` 정리 경로에 `SafeDestroyUnityObject` 예외 방어를 적용했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.52] - 2026-12-10

### 성능 및 할당 최적화 (11차 감사 8회차 — `BmsChart` 파서 LINQ 제거·사전 용량 예약)
- **`BmsChart.Parse` LINQ 제거**: `#WAV` 3자리 확장 판별과 `#BPM` 자릿수 판별의 `.Any(...)` 호출 3건을 단일 패스 `for` 루프로 대체하고, `lnObjNormalizedIds`·`bpmDefinitions`·`kindBySoundId` 컬렉션에 초기 용량을 예약해 파싱 시 재할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.51] - 2026-12-10

### 성능 및 할당 최적화 (11차 감사 7회차 — `LevelSelector`·`CustomAlbum` LINQ 제거)
- **`LevelSelectorDisplaySupport` LINQ 제거**: `ApplyCustomLevelDisplay`와 `ApplyCustomLevelDisplayToFocusedViewer`의 `info.Levels.Select(...)`를 `FormatLevelSummary`(`StringBuilder`)로 대체했습니다.
- **`CustomAlbumRegistry`·`CustomAlbum` LINQ 제거**: `CustomAlbumRegistry.Scan`의 `.Select(...)` 로그 포맷팅을 `StringBuilder` 헬퍼로, `CustomAlbum.LoadBmsHeaderFallback`의 `.FirstOrDefault()`를 직접 순회로 대체했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.50] - 2026-12-10

### 성능 및 할당 최적화 (11차 감사 6회차 — `PatchResolutionLogic`·`ReflectionSupport` LINQ 제거)
- **`PatchResolutionLogic` LINQ 제거**: `FormatShortTypeName`, `PickUniqueCandidate`, `DescribeMethod`의 `.Select()`, `.Where().ToArray()`를 직접 루프와 `StringBuilder`로 대체해 리플렉션 타깃 해석 시 할당을 줄였습니다.
- **`ReflectionSupport`·`ReflectionSupport.Instantiation` LINQ 제거**: 모호성 경고 및 생성자 시그니처 포맷팅의 `.Select()`를 `StringBuilder` 루프로 대체했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.49] - 2026-12-10

### 성능 및 할당 최적화 (11차 감사 5회차 — `HookNoteProbes` LINQ 제거)
- **`HookNoteProbes.Collection` LINQ 제거**: `GetCollectionAccessor`의 `Count`/`Length`/`get_Item`/`Add`/`Clear` 탐색에서 `.FirstOrDefault(...)` 호출을 직접 `for` 루프로 대체했습니다.
- **`HookNoteProbes.BmsInject` LINQ 제거**: `chart.Measures.Any(...)`, `chart.SoundKinds.Select(...)`, `TryFindUniqueWritableMember`의 `.Where(...).ToArray()`를 직접 루프와 `StringBuilder`로 대체해 곡 시작 BMS 주입 경로의 불필요한 할당을 제거했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.48] - 2026-12-10

### 안정성 및 할당 최적화 (11차 감사 4회차 — `HookInvocationSupport` LINQ 제거·IL2CPP 포인터 가드)
- **`HookInvocationSupport` LINQ 제거**: `ValidateInvocationHookTable`, `TryEnablePlayerBaseAutoPlay`, `BuildInvocationSignature`, `ResolvePatternLoaderOnCompletedMembers`의 `.Select()`, `.ToDictionary()`, `.FirstOrDefault()`, `.Where().ToArray()`를 직접 루프 및 `StringBuilder` 직접 추가 방식으로 대체해 초기화·로깅 할당을 줄였습니다.
- **파괴된 IL2CPP 인스턴스 가드**: `TryEnablePlayerBaseAutoPlay` 진입 시 `Il2CppObjectBase.Pointer == IntPtr.Zero` 검사를 추가했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.47] - 2026-12-10

### 안정성 및 할당 최적화 (11차 감사 3회차 — `TrackSelector` 훅/컬렉션 지원 LINQ 제거)
- **`TrackSelectorHookSupport` LINQ 제거·null 가드**: `EnumerateCollectionItems(tracks, 1).Any()`와 `missingAlbums.Any(...)`를 직접 루프 헬퍼(`HasAnyCollectionItem`, `HasAnyNullClonePtr`)로 대체해 클로저·열거자 할당을 줄이고, `HandleTrackSelectorSetTracks`에 `tracks` null 가드를 추가했습니다.
- **`TrackSelectorCollectionSupport.CastToType` LINQ 제거**: `TryCast` 메서드 탐색의 `.FirstOrDefault(...)`를 직접 `for` 루프로 대체했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.46] - 2026-12-10

### 안정성 및 할당 최적화 (11차 감사 2회차 — `FocusedTrackViewerProbe` LINQ 제거·Unity 생존 검사)
- **`FocusedTrackViewerProbe` LINQ 제거**: `TryApplyFocusedTrackViewerPatches`와 `FindAlternateMatchesInPriorityOrder`의 `.Where(...).ToArray()`를 직접 루프 기반 헬퍼(`FilterFocusedTrackViewerMethods`, `FilterMethodsByName`)로 대체해 불필요한 중간 배열 할당을 줄였습니다.
- **파괴된 Unity/IL2CPP 인스턴스 가드**: `FocusedTrackViewerPostfix` 진입 시 `Il2CppObjectBase.Pointer == IntPtr.Zero` 및 `UnityEngine.Object == null` 검사를 추가해 파괴된 뷰어 인스턴스 접근을 차단했습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.45] - 2026-12-10

### 성능 및 할당 최적화 (11차 감사 1회차 — `PatchTargetSupport` LINQ 제거)
- **`PatchTargetSupport` LINQ·중간 배열/클로저 제거**: `GetInvocationPatchSpecs`, `GetAllMethods`, `ResolveTargetMethodInType`, `PrepareTargets` 및 모호성 경고 포맷팅에서 `.Where().ToArray()`, `.Select()`, `.ToArray()`를 직접 루프·사전 크기 예약 리스트·`StringBuilder`로 대체해 부팅 시 패치 타깃 해석 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.44] - 2026-12-10

### 성능 및 할당 최적화 (10차 감사 3회차 — 타입 후보 이름 추출 LINQ 제거)
- **`PatchTargetSupport.ResolveGameTypeByShortName` LINQ 제거**: `matches.Select(...).ToList()` 대신 사전 크기 예약 `List<string>` 직접 채우기로 대체해 짧은 이름 타입 해석 시 불필요한 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.43] - 2026-12-10

### 성능 및 할당 최적화 (10차 감사 2회차 — 패치 후보 필터링 LINQ 제거)
- **`PatchResolutionLogic` LINQ·클로저 제거**: `arityMatches`, `declaredMatches`, `typedMatches` 필터링의 `.Where(...).ToList()`를 직접 `for` 루프와 사전 크기 예약 `List`로 대체해 부팅 시 패치 타깃 해석 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.42] - 2026-12-10

### 성능 및 할당 최적화 (10차 감사 1회차 — 자켓 후보 탐색 0-allocation)
- **`CustomAlbum.FindJacket` LINQ 제거**: `.Where(...).ToList()` 2회 중간 리스트 할당을 단일 `for` 루프와 포인터/카운터 기반으로 바꿔 앨범 스캔 시 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.41] - 2026-12-10

### 성능 및 할당 최적화 (9차 감사 3회차 — 앨범 파일 탐색 LINQ 제거)
- **`CustomAlbum` 파일 탐색 LINQ·중간 리스트 제거**: `ResolveBmsPaths`와 `ResolveInfoPath`에서 `.Where(...).ToList()` 중간 리스트 생성을 단일 `for` 루프와 카운터 기반으로 바꿔 앨범 스캔 시 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.40] - 2026-12-10

### 성능 및 할당 최적화 (9차 감사 2회차 — Health·BMS 주입 LINQ 정렬 제거)
- **`HookHealth.LogReport` LINQ 제거**: `Entries.OrderBy(...)` 대신 `List<KeyValuePair<string, Entry>>` + `Sort`로 요약 보고 생성 시 할당을 줄였습니다.
- **`HookNoteProbes.BmsInject` LINQ 제거**: `skippedChannels.OrderBy(...)` 대신 `List<int>.Sort()`를 사용해 곡 시작 BMS 주입 완료 로그의 불필요한 할당을 제거했습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.39] - 2026-12-10

### 성능 및 할당 최적화 (9차 감사 1회차 — 자켓 FullRect·폴더 제자리 정렬)
- **자켓 스프라이트 `FullRect` 전환 (`CustomJacketSupport`)**: `Sprite.Create`에 `SpriteMeshType.FullRect`를 지정해 큰 자켓 이미지마다 `Tight` 알파 윤곽 메시를 생성하던 메인 스레드 부하를 제거했습니다.
- **앨범 폴더 정렬 LINQ 제거 (`CustomAlbumRegistry.Scan`)**: `directories.OrderBy(...)` 대신 `Array.Sort(directories, StringComparer.OrdinalIgnoreCase)` 제자리 정렬을 사용해 스캔 시 불필요한 할당을 줄였습니다.
- 검증: Release 빌드·단위 테스트 268건 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.38] - 2026-12-09

### 수정 및 개선 (8차 감사 10회차 — 재생 불가 음원 시작 시 경고·문서 정리)

- **앨범 스캔 시 재생 불가 음원 경고**: v1.2.32는 Ogg Opus·FLAC 음원을 곡을 고르거나 플레이할 때 `[CustomBgm]` 오류로만 알렸다. 이제 게임 시작 때 앨범을 읽으면서 음원·프리뷰 파일 머리 512바이트를 판별해(`AudioFormatLogic`) 재생할 수 없으면 `[Album]` 경고에 변환 방법과 함께 남긴다. 음원과 프리뷰가 같은 파일이면 한 번만 읽고 경고한다. 읽기 실패는 무시한다(실제 로드 때 다시 판단).
- 문서: README 주요 기능에 음원 형식 판별과 `커스텀 곡 주입` Health 항목을, `GUIDE_CUSTOM_ALBUM.md`에 시작 시 경고를 적었다.
- 검증: 단위 테스트 1건 추가(Opus 음원 경고 1회, Vorbis는 경고 없음). 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.37] - 2026-12-09

### 수정 및 개선 (8차 감사 9회차 — 설정 숫자 값 관대한 파싱)

- **전각 숫자 허용**: `config.txt`의 정수·실수 값은 ASCII만 읽어서, 한글 IME로 입력한 전각 숫자(`３２`, `０．６`)는 "숫자로 읽지 못해 기본값" 경고와 함께 기본값으로 떨어졌다. 이제 NFKC 정규화(`CustomConfig.NormalizeNumberText`)로 ASCII 숫자·기호로 바꾼 뒤 읽는다.
- **쉼표 소수점 허용**: 소수점 대신 쉼표를 쓰는 표기(`0,6`)를 점이 없고 쉼표가 하나일 때만 소수로 읽고(`TryParseLenientFloat`), 바꿨다는 경고를 남긴다. `1,000.5`나 `1,2,3`처럼 모호한 값은 예전처럼 거부하고 기본값을 쓴다.
- 감사 결과(변경 없음): `NoteSpeedChaos` 범위 보정(하한·상한·뒤집힘 교환)과 `ClampFloatSetting`은 문제를 찾지 못했다.
- 문서: `GUIDE_CUSTOM_ALBUM.md`의 config.txt 설명에 숫자 입력 규칙을 적었다.
- 검증: 단위 테스트 12건 추가(관대한 실수 파싱 6건, 거부 5건, 파일 로드 1건). 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.36] - 2026-12-09

### 수정 및 개선 (8차 감사 8회차 — 문서·버전 일관성 테스트)

- **저장소 일관성 테스트 추가(`RepositoryConsistencyTests`)**:
  - AGENTS.md §1의 Steam App ID·Build ID가 `GameVersionLogic.SteamAppId`/`PinnedSteamBuildId`와 같은지 확인한다. 문서는 "고정 빌드를 바꾸면 상수와 문서를 함께 갱신할 것"이라고만 적어 두었는데, 한쪽만 고치면 런타임 `[Health]`가 엉뚱한 빌드와 비교하게 된다.
  - CHANGELOG의 `## [x.y.z]` 버전 제목이 중복 없이 엄격한 내림차순인지, 맨 위 버전이 csproj `<Version>`과 같은지 확인한다(`tools/release.ps1`이 릴리즈 노트를 이 항목에서 뽑는다).
  - 저장소 루트는 테스트 실행 폴더에서 위로 올라가며 AGENTS.md + CHANGELOG.md로 찾으므로 CI에서도 그대로 돈다. 일부러 AGENTS.md의 Build ID를 바꿔 테스트가 실패하는 것을 확인한 뒤 되돌렸다.
- 문서: AGENTS.md §1의 갱신 약속 옆과 `handover/build-and-deploy.md`에 새 테스트를 적었다.
- 검증: 단위 테스트 2건 추가. 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(모드 동작 변경 없음 — 인게임 확인 불필요.)*

## [1.2.35] - 2026-12-09

### 수정 및 개선 (8차 감사 7회차 — 커스텀 곡 주입 상태를 [Health]에 표시)

- **`커스텀 곡 주입` Health 항목 추가**: 곡 선택 화면에서 `TrackSelector.Set` 주입이 끝날 때마다 "곡 목록에 든 앨범 수 / 전체 앨범 수"를 `[Health]` 요약에 남긴다. 업데이트로 복제(생성자·메타데이터)나 `Insert`가 깨지면 곡 목록에 커스텀 곡이 빠지는데, 예전에는 흩어진 `[TrackSelector.Set]` 경고만 있어 `[Health]` 블록만 봐서는 알 수 없었다. 원인(복제 원본 없음 / 복제 실패 / 목록에 못 넣은 개수)도 메모로 붙는다.
- **`HookHealth.ReportCurrent` 추가**: 기존 `Report`는 지연 재시도용으로 적용 수를 `Math.Max`로만 올려, 줄어들 수 있는 "지금 상태" 값에 쓰면 한 번 정상이었다가 나빠져도 정상으로 남는다(Dead End 21과 같은 함정). 마지막 값으로 덮어쓰는 `ReportCurrent`를 만들어 주입 상태에 쓴다.
- **복제 실패 경고 반복 억제**: 같은 앨범의 `트랙 복제 실패` 경고는 곡 선택 화면에 들어올 때마다 다시 찍혔다. 복제는 계속 재시도하되 경고는 앨범마다 한 번만 남긴다(`[Health]`에는 계속 반영).
- 감사 결과(변경 없음): 목록 중복 주입 방지(포인터 집합), 복제본 재사용, 역순 `Insert`, 복제 원본·형식 폴백은 문제를 찾지 못했다.
- 문서: `handover/rationale.md`의 Health 규칙에 `ReportCurrent` 용도와 사용처를 적었다.
- 검증: 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인 — 새 `[Health]` 줄이 실제 로그에 찍히는지도 확인하지 않았다.)*

## [1.2.34] - 2026-12-09

### 수정 및 개선 (8차 감사 6회차 — 난이도 표시 순서 폴백·플레이 화면 키 해석)

- **순서 폴백 자리 계산 수정**: 난이도 선택(`LevelSelector`)과 곡 선택(`FocusedTrackViewer`) 화면은 오브젝트 이름으로 난이도를 못 찾으면 목록 순서(Cosmic/Stellar/Void)로 폴백하는데, 목록의 빈 칸(`null` 항목)은 자리를 세지 않고 건너뛰었다. 빈 칸이 끼면 뒤 항목이 한 칸씩 밀려 다른 난이도 값이 표시될 수 있었다. 이제 빈 칸도 한 자리로 센다(`LevelItem`을 못 찾은 항목은 원래부터 셌음).
- **플레이 화면 난이도 키 해석 통일**: 플레이 화면(`CurrentTrackViewer`)은 `TravelArgs`의 난이도 문자열을 그대로 사전 키로 썼다. 곡 선택·결과 화면과 같은 `LevelKeyResolutionLogic.ResolveLevelKey`를 거쳐 공백을 다듬고 쓸 수 없는 키(숫자형 enum 문자열 등)를 거른다. 로그도 해석된 키로 남긴다.
- 감사 결과(변경 없음): 단일 문자열 세터 해석(`ResolveSingleStringSetterMethod`, 모호할 때 `DeclaredOnly` 재시도)과 `TextProvider` 세터→`Text` 프로퍼티 폴백, 결과 화면 처리는 문제를 찾지 못했다. `EnumerateCollectionItems`가 인덱서 실패 항목을 건너뛰는 동작은 호출처 9곳에 영향이 커서 바꾸지 않았다.
- 문서: `REFERENCE_CUSTOM_TRACK_PIPELINE.md`의 난이도 키 설명에 반영했다.
- 검증: 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. UI 리플렉션 경로라 단위 테스트는 추가하지 못했다. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.33] - 2026-12-09

### 수정 및 개선 (8차 감사 5회차 — BMS 주입 멤버 타입 변경 내성)

- **BeatInfo 정수 멤버의 숫자형 변환**: BMS 주입은 `BeatInfo.BeatSplit`/`BeatIndex`를 이름으로만 찾는데, 빠른 세터(`CompiledMemberHelper.BuildIntSetter`)는 타입이 정확히 `int`일 때만 만들어졌다. 업데이트로 타입이 `short`/`long`/`float` 등으로 바뀌면 빠른 세터가 없고 리플렉션 폴백 `SetValue(int)`도 축소 변환에서 실패해 마디 박자 정보가 빠질 수 있었다. 이제 숫자 기본형이면 `Expression.Convert`로 맞춰 세터를 만들고, 리플렉션 폴백도 `CoerceIntForMember`로 멤버 타입에 맞춰 값을 바꾼다. 정적 필드·정적 setter는 인스턴스 세터 후보에서 뺀다.
- 감사 결과(변경 없음): `CompiledMemberHelper`의 나머지 빌더(생성자·객체/실수 세터·게터·인덱서·Add/Clear·단일 인자 메서드)와 주입 메타데이터 캐시는 문제를 찾지 못했다.
- 문서: `handover/rationale.md`에 숫자형 변환 이유를 적었다.
- 검증: 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. 게임 타입에 묶인 partial 클래스라 단위 테스트는 추가하지 못했다. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.32] - 2026-12-09

### 수정 및 개선 (8차 감사 4회차 — 음원 형식 판별)

- **음원 형식을 내용으로 판별**: 커스텀 BGM·프리뷰를 새로 디코딩할 때 파일 머리 512바이트를 읽어 실제 형식을 판별한다(`AudioFormatLogic.Sniff`: Ogg Vorbis/Opus, MP3(ID3·프레임 동기), WAV, AIFF, FLAC). 예전에는 확장자만 보고 `AudioType`을 골랐다.
  - **Ogg Opus·FLAC**: Unity가 재생하지 못하는 형식이라 디코딩을 시도하지 않고 `[CustomBgm] 재생할 수 없는 음원 형식입니다` 오류와 `ffmpeg` 변환 명령을 남긴 뒤 원본 로더로 위임한다(공식 음원이 대신 나옴, 대기 콜백이 `null` 클립을 받지 않음). 유튜브 추출 `.ogg`가 Opus인 경우가 흔해 "로드 실패" 원인을 찾기 어려웠다.
  - **확장자와 내용이 다른 파일**(`.ogg`라고 이름 붙인 MP3 등): 경고 후 실제 형식으로 읽는다. 판별할 수 없거나 머리를 읽지 못하면 예전처럼 확장자로 진행한다. 캐시 적중 경로는 파일을 읽지 않는다.
- **BGM 실패 로그에 파일 경로 추가**: `커스텀 BGM 로드에 실패했습니다`·`로드된 클립이 null입니다` 오류에 파일 경로와 `audioType`을 넣어 앨범이 많을 때 어느 파일인지 알 수 있게 했다.
- 감사 결과(변경 없음): `CustomJacketSupport`(LRU 캐시·실패 캐시·일시적 I/O 오류 제외·콜백 성공 시에만 원본 차단)는 문제를 찾지 못했다.
- 문서: `GUIDE_CUSTOM_ALBUM.md`에 재생 가능한 코덱과 변환 방법을, `handover/build-and-deploy.md`의 BGM 알려진 한계에 새 동작을 적었다.
- 검증: 단위 테스트 12건 추가(`AudioFormatLogicTests`). 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인 — 실제 Opus/Vorbis 파일 판별도 게임 안에서는 확인하지 않았다.)*

## [1.2.31] - 2026-12-09

### 수정 및 개선 (8차 감사 3회차 — 아티스트 표시 언어 키 내성)

- **복제본 아티스트를 모든 언어 키에 적용**: 커스텀 곡 복제본의 `artistInfos`는 원본 Starting Point 사전을 그대로 복사한 뒤 `KR`/`EN`/`JP`/`CN`/`TW` 다섯 키만 커스텀 아티스트로 덮어썼다. 업데이트로 다른 언어 키(새 언어, `en-US` 같은 표기 변경)가 생기면 그 언어에서는 커스텀 곡에 공식 Starting Point 아티스트가 보였다. 이제 복사할 때 원본의 모든 키 값을 커스텀 아티스트로 바꾸고 다섯 기본 키도 계속 채운다(`CreateClonedArtistInfosDictionary`).
- 감사 결과(변경 없음): `TrackSelectorCollectionSupport`(포인터 등록표·`Insert` 캐시·`CastToType` 전략 캐시), `HookNoteProbes.Collection`(컬렉션 접근자 캐시·열거 예외 격리), `GetTrackMetaDataObject` 폴백 스캔은 문제를 찾지 못했다. `CastToType`은 `TryCast`가 null이면 `(IntPtr)` 생성자로 강제 래핑하지 않는데, 호환되지 않는 객체를 감싸는 타입 혼동을 막는 의도된 동작이다.
- 문서: `TRACK_METADATA_REFERENCE.md`의 `artistInfos` 복제 설명을 갱신했다.
- 검증: 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. IL2CPP 사전을 다루는 코드라 단위 테스트는 추가하지 못했다. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.30] - 2026-12-09

### 수정 및 개선 (8차 감사 2회차 — 트랙 복제 생성자 선택 내성)

- **복제 생성자 선택 엄격화**: 커스텀 곡 복제본을 만드는 `INNER_TrackData(metaData)` 생성자를 "메타데이터를 받을 수 있는 첫 생성자"로 고르던 것을 `PatchResolutionLogic.PickSingleArgumentConstructor`로 바꿨다. 매개변수 타입이 정확히 같은 생성자를 먼저 쓰고, 없으면 받을 수 있는 것 중 가장 구체적인 하나를 쓰며, 그런 후보가 여럿이면 모호하므로 고르지 않는다. 업데이트로 `Il2CppSystem.Object`처럼 넓은 타입을 받는 생성자가 앞에 생겨도 엉뚱한 생성자를 부르지 않는다. `TrackSelectorCloningSupport.cs`에서 쓰지 않게 된 `System.Linq`도 뺐다.
- 감사 결과(변경 없음): `CloneTrackData`의 메타데이터 독립 연결 검증, `CopyFieldsAndProperties`의 멤버 캐시·Il2Cpp 내부 멤버 제외는 문제를 찾지 못했다.
- 문서: `handover/rationale.md`의 Starting Point 클론 주입 절에 생성자 선택 규칙을 적었다.
- 검증: 단위 테스트 2건 추가(정확 일치·가장 구체적 후보 / 모호함·유일한 넓은 후보). 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.29] - 2026-12-09

### 수정 및 개선 (8차 감사 1회차 — 난이도 키 해석 업데이트 내성)

- **Unity 복제 접미사가 붙은 오브젝트 이름 인식**: 난이도 선택·곡 선택 화면의 난이도 키는 `LevelItem`/`LevelUnit` 오브젝트 이름(`Cosmic`/`Stellar`/`Void`)으로 찾는데, 업데이트로 프리팹을 런타임 생성하면 Unity가 `Cosmic(Clone)`, 에디터 복제본은 `Cosmic (1)`이 된다. 그러면 이름 매칭이 빠지고 목록 순서 폴백에 기대어, 순서가 바뀌면 다른 난이도 값을 표시할 수 있었다. `LevelKeyResolutionLogic.NormalizeUnityObjectName`이 두 접미사를 벗긴 뒤 매칭한다.
- 감사 결과(변경 없음): `AssetCacheEvictionLogic`, `BmsInjectionMath`, `CloneSourceSelection`, `CustomTrackInjectionLogic`은 문제를 찾지 못했다.
- 문서: `REFERENCE_CUSTOM_TRACK_PIPELINE.md`에 접미사 정규화를 반영했다.
- 검증: 단위 테스트 11건 추가(정규화 10건, 순서 폴백보다 이름 우선 1건). 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.28] - 2026-12-07

### 수정 및 개선 (7차 감사 10회차 — 도구·CI·문서)

- **텍스트 위생 검사 추가**: `scripts/check_text_hygiene.py`가 git이 추적하는 소스·문서(`.cs`·`.md`·`.ps1`·`.py`·`.yml`·`.csproj` 등)가 UTF-8인지, 탭·CR·LF 외의 C0 제어 문자/DEL이 없는지 검사하고 `파일:줄:열`로 위치를 알려 준다. v1.2.26에서 고친 BEL(0x07) 삽입 사고의 재발 방지용이며, 이번 작업 중에도 같은 실수를 한 번 더 즉시 잡아냈다.
- **CI·릴리즈 연동**: GitHub Actions `Tests` 워크플로에 위생 검사 단계를 넣고 Python 문법 검사 대상에 새 스크립트를 추가했다. `tools/release.ps1`도 bodycheck 다음에 같은 검사를 돌린다(Python이 없으면 경고 후 CI에 맡김). 릴리즈 노트의 검증 줄에 통과 여부가 표시된다.
- 감사 결과(변경 없음): `build.bat`(인수 처리·GAME_PATH 끝 슬래시 정리·MSBuild 폴백), `tools/release.ps1`의 버전 일치·git 상태·태그 중복 확인, 워크플로의 버전 동기화 단계는 문제를 찾지 못했다.
- 문서: `handover/dead-ends.md`에 Dead End 24(heredoc 역슬래시 축약으로 제어 문자 삽입)를 추가하고, `handover/build-and-deploy.md`·`README.md`·`AGENTS.md`에 새 검사를 반영했다.
- 검증: 빌드·단위 테스트·bodycheck·텍스트 위생 검사 통과, 일부러 BEL을 넣은 임시 파일을 검사기가 잡는 것을 확인했다. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.27] - 2026-12-07

### 수정 및 개선 (7차 감사 9회차 — 게임 버전 확인·판정/해금 열거형 내성)

- **Steam `StateFlags` 파싱 범위 확대**: `GameVersionLogic.IsUpdatePending`이 `StateFlags`를 `int`로 읽어, Steam의 uint32 값 중 최상위 비트가 선 값(> 2147483647)은 파싱에 실패하고 업데이트 대기 경고가 조용히 빠졌다. `long`으로 읽도록 고치고 마스크 비트 설명 주석을 실제 마스크와 맞췄다.
- **판정/해금 열거형 타입 동일성 검증**: `JudgeAllPerfectPatch`·`TrackUnlockAllPatch`가 `ResolveGameType`으로 찾은 `EJudgements`/`ELockType`의 값만 검증하던 것을, 먼저 컴파일 시 인터롭 타입과 같은 타입인지 확인하도록 했다. 짧은 이름 폴백으로 다른 열거형이 잡히면 핸들러의 `ref EJudgements`/`ref ELockType`과 어긋나므로, Harmony 패치 예외를 기다리지 않고 올 퍼펙트 전체 / LockType 패치 2개를 건너뛰며 한 번 경고한다.
- 감사 결과(변경 없음): `NoteMotionPatches`(호출 깊이·Finalizer 복구), `NoteMotionSupport`(프레임 캐시·주기적 정리), `SaveGuardLogic`, `TrackRecordSaveGuardPatch`, `HookHealth`(지문·ACF 확인 격리)는 문제를 찾지 못했다.
- 문서: `REFERENCE_ALL_PERFECT.md`, `REFERENCE_CUSTOM_TRACK_PIPELINE.md`, `handover/rationale.md`, `handover/build-and-deploy.md`에 위 동작을 반영했다.
- 검증: 단위 테스트에 int 범위 밖 `StateFlags` 2건을 추가했다. 빌드·단위 테스트·bodycheck 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.26] - 2026-12-07
### 수정 및 개선 (7차 감사 8회차 — BMS 홀드 폴백 병목)
- **병목 해소 `HookNoteProbes.BmsInject.TryParseLinkedStateCached`**: NoteProperty 홀드 상태(`None/StartPoint/EndPoint`) 폴백 경로가 노트마다 `Enum.Parse`를 부르고, 해석에 실패하면 노트 수천 개만큼 예외를 던졌다(곡 로딩 지연). 이제 (enum 타입, 상태)별 결과를 1회만 계산해 캐시하고 실패는 1회만 경고한다.
- **문서:** v1.2.25에서 추가한 Dead End 23 본문에 섞여 들어간 제어 문자(경로 `\a`가 BEL로 저장됨)를 바로잡았다.
- **감사 결과(변경 없음):** `TrackSelectorHookSupport`(1회 순회 수집·복제 재사용·역순 삽입), `FocusedTrackViewerProbe`(토큰 중복 가드·어셈블리 수 재스캔 생략), `LevelSelectorDisplaySupport`(화면별 난이도 덮어쓰기·1회 로그) 재검토 — 결함 없음.
- **검증:** 단위 테스트 226건, Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.25] - 2026-12-07
### 수정 및 개선 (7차 감사 7회차 — BGM 경로 URI 버그)
- **버그 수정 `CustomBgmSupport` / `FileStampPathLogic.ToFileUri`**: UnityWebRequest용 URI를 `new Uri(path).AbsoluteUri`로 만들던 탓에 폴더·파일 이름의 `%41` 같은 조각이 풀려(.NET 8 실측: `a%41b` → `aAb`) 없는 파일을 열고 BGM/프리뷰 로드가 실패하던 문제를 고쳤다. 이제 세그먼트마다 `Uri.EscapeDataString`으로 URI를 직접 만든다(드라이브·UNC 호스트 유지, 한글·공백은 기존과 같은 UTF-8 퍼센트 인코딩).
- **감사 결과(변경 없음):** `CustomJacketSupport`(크기 상한·실패 캐시·LRU 고정 목록), `FileStampSupport`(스로틀 캐시), `AssetCacheEvictionLogic`, BGM 콜백 대기열·프리로드 큐 재검토 — 결함 없음.
- **문서:** `docs/handover/dead-ends.md`에 Dead End 23(파일 URI 생성)을 추가했다.
- **검증:** 단위 테스트 226건(신규 6건), Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.24] - 2026-12-07
### 수정 및 개선 (7차 감사 6회차 — BMS 주입 진단)
- **`HookNoteProbes.BmsInject`**: BeatInfo/Note 생성·위치 기록·`notes.Add` 실패로 빠진 노트를 조용히 건너뛰던 것을 `notesFailed`로 세어 완료 로그에 넣고 경고한다. 예전 완료 로그만으로는 일부 노트가 빠진 차트인지 알 수 없었다.
- **`HookNoteProbes.BmsInject`**: 기존 `Layer.Areas`를 비운 뒤 일부 Area 추가가 실패하면(되돌릴 수 없어 뒤 마디 싱크가 밀림) `areasCreated/전체`를 경고로 남긴다.
- **`HookNoteProbes.BmsInject`**: Layer에서 레인 UID를 4개 미만으로 찾으면 일부 채널 노트가 빠진다는 경고를 1회 남긴다.
- **감사 결과(변경 없음):** `HookNoteProbes`(패턴 포인터 중복 가드·템플릿 탐색), `BmsInject` 메타 캐시(Area/BeatInfo/Note/NoteProperty) 재검토 — 결함 없음.
- **문서:** `docs/REFERENCE_BMS_CONVERSION.md`, `docs/handover/build-and-deploy.md` 트러블슈팅 맵에 새 진단 로그를 추가했다.
- **검증:** 단위 테스트 220건, Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.23] - 2026-12-07
### 수정 및 개선 (7차 감사 5회차 — 리플렉션 세터 안전성·해석 비용)
- **`ReflectionSupport.ResolveMemberSetter`**: 쓰기 가능한 프로퍼티/필드·`set_*`를 못 찾았을 때의 마지막 메서드 폴백을 `Set`으로 시작하는 1인자 메서드로 한정했다. 예전엔 이름에 후보를 "포함"하는 아무 1인자 메서드나 골라, 게임 업데이트로 멤버가 사라지면 `notes`→`RemoveNotes(x)`, `owner`→`AddOwner(x)` 같은 부작용 메서드를 세터 대신 호출할 수 있었다. 폴백이 쓰이면 `[HookPatch][resolve]` 경고를 1회 남긴다.
- **`ReflectionSupport.FindSetterInMembers`**: 멤버 이름 정규화(밑줄 제거·소문자)를 "후보 수 × 멤버 수"번에서 멤버당 1회로 줄였다(BMS 주입 첫 해석 시 할당 감소).
- **감사 결과(변경 없음):** `HookInvocationSupport`(HookSite 디스패치·Dual-Wrapper 강/약참조), `ReflectionSupport.Instantiation`, `HookRuntimeSupport.LogOnce` 재검토 — 결함 없음.
- **문서:** `docs/handover/rationale.md` 이름 기반 세터 절 갱신.
- **검증:** 단위 테스트 220건, Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.22] - 2026-12-07
### 수정 및 개선 (7차 감사 4회차 — 패치 대상 해석 업데이트 내성)
- **`PatchTargetSupport.ResolveGameTypeByShortName` / `PatchResolutionLogic.PickByNamespaceAffinity`**: FullName이 바뀌고 짧은 이름 후보가 여럿이면 무조건 포기하던 것을, 원래 이름과 네임스페이스 꼬리(`Il2Cpp` 접두사 무시)가 가장 많이 겹치는 후보가 **유일**할 때 채택하도록 했다. 인터롭 재생성으로 `Il2CppStargazer.Play.X` → `Stargazer.Play.X`가 되면서 다른 네임스페이스에 같은 이름 타입이 생겨도 훅이 끊기지 않는다(동점·무관이면 기존처럼 걸지 않음).
- **`PatchResolutionLogic.IsCompilerGeneratedClosureType`**: 상태 머신 표식 `d__` 뒤에 숫자를 요구해(`_Load_d__5`), `Hold__Info` 같은 일반 중첩 타입이 람다 탐색 범위에 섞이지 않게 했다.
- **감사 결과(변경 없음):** `PatchTargetSupport` 메서드 해석 3+1단계·중복 등록 가드, `InvocationPatches` 재검토 — 결함 없음.
- **문서:** `docs/handover/rationale.md` 타입 해석 절 갱신.
- **검증:** 단위 테스트 220건(신규 4건), Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.21] - 2026-12-07
### 수정 및 개선 (7차 감사 3회차 — 앨범 폴더 인식 내성)
- **`CustomAlbum`**: 음원 이름 후보(`music`/`bgm`…)가 없을 때 이름순 첫 `.ogg`/`.mp3`를 곡 음원으로 고르던 것을 **가장 큰 파일**로 바꿨다. 키음을 `.ogg`로 넣는 BMS 패키지에서 짧은 키음(`a_kick.ogg` 등)이 곡 음원으로 잡히던 문제를 막고, 후보가 여럿이면 경고한다.
- **`CustomAlbum`**: 난이도별 BMS 파일명에 `song cosmic.bms` / `song (cosmic).bms` / `song [cosmic].bms` 형식도 인정한다(기존 `cosmic.bms`, `*_cosmic.bms`, `*-cosmic.bms` 유지).
- **`CustomTrackInfo`**: info.txt 값의 감싼 따옴표(`"…"`, `'…'`, `“…”`)를 config.txt와 같은 규칙(`CustomConfig.StripSurroundingQuotes`)으로 벗긴다.
- **감사 결과(변경 없음):** `CustomAlbumRegistry`(폴더별 예외 격리·캐시), `ModEntry`(단계별 `RunStep` 격리) 재검토 — 결함 없음.
- **문서:** `docs/GUIDE_CUSTOM_ALBUM.md`의 차트·음원 인식 규칙을 갱신했다.
- **검증:** 단위 테스트 216건(신규 5건), Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.20] - 2026-12-07
### 수정 및 개선 (7차 감사 2회차 — config.txt 해석 내성)
- **`CustomConfig`**: 같은 키가 여러 번 적힌 경우 마지막 값이 조용히 이겨 "위쪽 값을 고쳐도 설정이 안 먹는" 상황이 생기던 문제에 경고를 추가했다(어느 값이 쓰이는지 로그로 표시).
- **`CustomConfig`**: 값이 빈 줄(`autoplay =`)이 경고 없이 기본값으로 돌던 것을 경고로 알린다(기존처럼 파일 끝에 중복 추가하지는 않음).
- **`CustomConfig`**: `"true"` / `'1.5'` / `“on”` 처럼 따옴표로 감싼 값을 받아들이도록 `StripSurroundingQuotes`를 추가했다(짝이 맞는 따옴표만 제거).
- **감사 결과(변경 없음):** `SafeTextReader`의 BOM·레거시 인코딩 판별·스트림 경계 처리 재검토 — 결함 없음.
- **문서:** `docs/GUIDE_CUSTOM_ALBUM.md` 설정 파일 절에 따옴표·중복 키·빈 값 규칙을 추가했다.
- **검증:** 단위 테스트 211건(신규 6건), Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.19] - 2026-12-07
### 수정 및 개선 (7차 감사 1회차 — BMS 파서 진단 강화)
- **`BmsChart`**: 사운드 ID 폭(2/3자리)의 배수가 아닌 마디 데이터 줄을 조용히 버리던 동작에 개수 경고를 추가했다. 확장(3자리) 차트에 2자리 줄이 섞이면 해당 줄의 노트가 통째로 사라지는데, 이제 로그로 원인을 바로 알 수 있다.
- **`BmsChart`**: 마디 중간(박자 위치 > 0)의 단일 BPM 변경이 경고 없이 마디 시작부터 적용되던 근사를 경고로 알린다(다중 변속 경고와 같은 1회 경고).
- **`BmsChart`**: 흐름 제어 감지를 `#RANDOM`/`#IF`/`#ELSE`/`#ENDIF`에서 `#SETRANDOM`/`#ENDRANDOM`/`#ELSEIF`/`#SWITCH`/`#SETSWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW`까지 넓혀, 분기가 병합되는 차트를 빠짐없이 경고한다.
- **문서:** `docs/REFERENCE_BMS_CONVERSION.md`에 새 경고를 반영했다.
- **검증:** 단위 테스트 205건(신규 6건), Release 빌드, `tools/bodycheck`(게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.18] - 2026-12-05
### 수정 및 개선 (6차 전수 감사 — 런타임 안정성·병목 해소·업데이트 내성·문서화)
- **버그 수정 (NoteMotion · BMS 파서 · 지문 복구 · HookHealth · BGM):**
  - **`NoteMotionLogic` / `NoteMotionSupport`**: 노트 프루닝을 벽시계 `Time.frameCount` 대신 노트가 실제로 갱신된 **활성 프레임 틱(`_noteMotionActiveTick`)** + `RectTransform != null` 검사로 전환해, 장시간 일시정지 후 복귀 프레임에서 살아 있는 노트가 대량 삭제되어 영구 드리프트·순간이동하던 문제를 해결했다.
  - **`NoteMotionPatches` / `PatchTargetSupport`**: `PrepareTargets`에 `targetFilter` 인자를 도입해 잘못된 시그니처(비-`float`) 메서드를 등록·집계 전에 걸러 내도록 수정하고, 사후 `RemoveAt` + `HookHealth.Report` 재호출로 인한 거짓 정상 보고 및 `ResolvedTargetLogicalNames` 잔류를 제거했다.
  - **`BmsChart`**: `#BPMMAX`/`#BPMMIN`/`#BPMINFO` 확장 지시어를 무시해 3글자 BPM ID 오탐으로 확장 차트의 2자리 채널 `08` 폭 판정이 깨지던 문제를 수정하고, `#WAV` 홀드 쌍과 `#LNOBJ` 동시 선언 시 직전이 `HoldStart`인 정상 `HoldEnd`가 `Normal`로 파괴되던 문제를 막았다.
  - **`GameVersionLogic`**: `ShouldWriteFingerprint`가 손상된 v2 지문(`v2|ga=none|...`, `v2|ga=|...`, 공백)을 `global-metadata.dat` 미발견 시에도 즉시 재기록하도록 수정해 매 실행 `FirstRun`이 반복되는 현상을 방지했다.
  - **`CustomBgmSupport`**: `LoadCustomAudioClipCoroutine`에서 `DownloadHandlerAudioClip.GetContent(www)` 예외도 격리·실패 캐시(`CustomBgmFailedCache`)에 기록해 에러로 인한 상태 불일치를 막았다.
- **병목 해소 & 업데이트 내성 강화:**
  - **`CompiledMemberHelper` / `LevelSelectorDisplaySupport` / `ReflectionSupport.Instantiation`**: `LevelUnit.Set`·`LevelItem.FetchLevelText`·`TextProvider.DoTextSetter`·단일 인자 콜백(`TryInvokeSingleArgCallback`)에 `Expression` 컴파일 델리게이트를 적용하고 공유 `LevelDisplayArgBuffer`를 제거했다. `ResolvePropertySafe`는 공용 `ResolveWritableProperty`로 통합했고, 결과 화면 `HandleResultPlayInfoLevelDisplay`에도 `UnwrapAliveIl2Cpp`를 적용했다.
  - **`FileStampSupport` / `CustomJacketSupport`**: `GetLastWriteTimeUtcFresh(path, out long fileLength)` 단일 `FileInfo` 조회로 자켓 로드 시 중복 stat·중복 `ToServePath`를 제거하고, `cached.Texture != null` 검사를 추가했다.
  - **`HookNoteProbes.BmsInject` / `FocusedTrackViewerProbe` / `ReflectionSupport` / `TrackSelectorReflectionSupport` / `TrackUnlockAllPatch`**:
    - `BeatInfo`/`Note`/`NoteProperty` 메타 탐색을 `ResolveWritableProperty`/`ResolveFieldWithHierarchy`로 예외 격리하고, 노트가 있는 차트에서 `notesCreated == 0`이면 원본 차트를 보존하도록 보강했다.
    - `FocusedTrackViewerProbe`에 `(Module, MetadataToken)` 기반 `FocusedTokenAllowsSameFrameSkip` 폴백과 `_focusedViewerLastScanAssemblyCount` 씬 재스캔 생략을 추가했다.
    - `ReflectionSupport.FindSetterInMembers`가 후보 목록 순서를 보장하도록 개선했고, `TrackMetaFallbackCache`에서 컴파일러 백킹·원시/열거형/문자열 오탐을 차단했으며, 미사용 `TrySetArtistInfos`·`artistInfosAlreadyPopulated`를 제거했다. `TrackUnlockAllPatch`는 `ELockType.NONE` 검증 실패 사유를 `HookHealth`에 명시한다.
- **도구·스크립트·CI 및 문서 정합성:**
  - `tools/release.ps1`: `CHANGELOG.md` 누락 시 `-Publish`를 중단 목록에 포함해 경고와 동작을 일치시켰다. `scripts/disasm.ps1`/`dump_il2cpp.ps1`/`slice.ps1`의 도달 불가 중복 체크를 제거했다.
  - CI(`.github/workflows/test.yml`) 버전 동기화·Linux 경로 테스트(`FileStampPathLogic`)·`__pycache__` 정리(857f243) 및 미사용 코드 제거(0d0d825)를 반영했다.
  - `AGENTS.md`, `docs/GUIDE_CUSTOM_ALBUM.md`, `docs/REFERENCE_*.md`, `docs/CAST_AND_WRAPPER_CODE_REFERENCE.md`, `docs/handover/*.md`를 최신 코드 기준으로 현행화하고 Dead Ends 21~22번을 추가했다.
- **검증:** `py_compile`, 단위 테스트 199건(신규 7건 포함), Release 빌드(경고 0·오류 0), `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과. *(인게임 실기 플레이 검증은 미확인.)*

## [1.2.17] - 2026-12-02
### 수정 및 개선 (툴링 · 빌드 스크립트 · CI · 문서 감사 — 5차)
- **릴리즈 스크립트 (`tools/release.ps1`):**
  - 오프라인 dry-run 내성: `Invoke-GitQuery`로 `rev-parse`/`ls-remote` 실패 시 종료 중단 방지, `fetch` 실패 시 `ls-remote` 생략, `origin/main` 부재 가드.
  - 태그 롤백 시 기존 로컬 태그(`$localTag`) 삭제 방지 보호 및 `-GamePath` 후행 슬래시/따옴표 정리.
  - dry-run 중 `CHANGELOG.md` 누락 시 출력 문구 보완, `AGENTS.md`에서 MelonLoader/Unity 버전 파싱(폴백 유지), `bodycheck --self-test` 단계 추가, `notes-$tag.md` 끝 개행 보장.
- **빌드·분석 스크립트 및 CI:**
  - `build.bat`: `-` 또는 `/`로 시작하는 플래그를 첫 인수로 넘겨도 `CONFIG=Debug` 유지, `shift` 루프로 5개 이상 추가 인수 전달 지원, `GAME_PATH` 후행 슬래시 정리, VS 2019 경로(`Program Files (x86)`) 탐색 보완.
  - `tools/bodycheck/Program.cs`: 중복 위치 인수 거부, `RefPack` net 폴더 해석을 `Split('.')` 기반으로 개선해 2자리 메이저 버전(.NET 10+) 대응, 주석 경로(`docs/handover/dead-ends.md`) 최신화.
  - `scripts/strip_bodies.py`: 여러 줄 `;` 선언 누락 수정, `scrub` 내 verbatim 문자열(`@"..."`)·`/* ... */` 블록 주석 지원, 튜플 프로퍼티가 메서드로 오분류되던 버그 수정, 헤더 전용 파일 중복 출력 방지.
  - `scripts/decompile.ps1`, `dump_il2cpp.ps1`, `disasm.ps1`, `slice.ps1`: PS 5.1 stderr 안전 실행 래퍼 적용, `Directory.Build.props`에 `<EnableDefaultItems>false</EnableDefaultItems>` 명시, `global-metadata.dat` `*_Data` 폴백 및 `python` 실행 파일 검사 추가.
  - `.github/workflows/test.yml`: `workflow_dispatch` 트리거, `strip_bodies.py` 구문 검사(`py_compile`), csproj·`AssemblyInfo.cs`·`CHANGELOG.md` 버전 동기화 검증 추가.
- **문서 정합성 (인게임 실기 미확인 항목 구분):**
  - `AGENTS.md` 및 `docs/` 전반의 후킹 표(Save Guard·Note Motion 추가, UnlockAll 수동 패치/`UnlockAll=false`·자켓 `.png/.jpg/.jpeg`·`SteamStateFlagUpdatePendingMask` 명시), 빌드 안내, `dead-ends.md` 참조 경로를 최신 코드 기준으로 정비.
  - *(주의: 1차~5차 감사 변경분의 인게임 실기 스모크 테스트는 아직 수행하지 않았으며, 로컬 Release 빌드·단위 테스트·`bodycheck`·`py_compile`·`GoldbergApplier` 빌드 기준으로 검증됨.)*

## [1.2.16] - 2026-12-02
4차(v1.2.16) 전수 감사: BMS 주입·IL2CPP 컬렉션 열거·TrackSelector 복제 병목 대폭 개선 및 Dual-Wrapper/레이어 클리어/난이도 UI 정확성 보강입니다.

- **BMS 주입·컬렉션 열거 고속화 및 안전성 (`HookNoteProbes` / `Collection` / `BmsInject`)**:
  - **`HookNoteProbes.Collection`**: `CollectionAccessor`에 Expression 컴파일 델리게이트(`FastCount`, `FastGetItem`, `FastAdd`, `FastClear`)를 추가해 IL2CPP `List<T>` 열거·추가 시 매 원소 `int` 박싱 및 `MethodInfo.Invoke`를 제거했고, `get_Item(int)`에 `AmbiguousMatchException` 폴백 및 `TryGetCollectionCount` `ICollection`/`FastCount` 고속 경로를 추가했다.
  - **`HookNoteProbes` / `HookNoteProbes.BmsInject`**: 템플릿 레이어 *이전* 레이어의 `Areas`가 `extraLayerAreas`에서 누락되던 문제를 수정하고, `TryClearCollection` 전에 `Areas.Add` 파라미터 호환성을 검증하도록 해 0노트 손실 사고를 막았다. `AreaInjectorMetadata`에도 `AreaBPM`/`length`/`TargetLayer`/`notes` 컴파일 게터·세터를 추가했으며, `#WAV` 분류 로그는 기본 1줄 요약(상세는 `RuntimeProbeLogging`)으로 정리하고 `ApplyNotePropertyLinkedState` 폴백의 `expressionHolder` 누락을 보완했다. 순수 계산은 `BmsInjectionMath`로 분리해 단위 테스트를 추가했다.
- **이중래퍼·TrackSelector·UI 표시 정확성 (`HookInvocationSupport` / `TrackSelector*` / `FocusedTrackViewerProbe` / `LevelSelectorDisplaySupport`)**:
  - **`HookInvocationSupport`**: 재사용된 `INNER_PatternLoader`에서 기존 래퍼를 재연결할 때 `_activePatternLoaderWrapper` 강참조를 다시 연결해 비동기 로드 중 GC 위험을 막았고, `ReportBmsInjectPathHealth`가 실제 해석된 `Load` 메서드의 `DeclaringType`을 우선 사용하도록 보강했다.
  - **`TrackSelector*`**: `CastToConcreteTrackData`를 `CastToType`으로 위임해 체크 없는 포인터 래핑을 없애고, `CloneTrackData`~`DetachArtistInfosDictionary` 경로에서 `artistInfos` 2중 복제를 1회로 통합했으며, `HandleTrackSelectorSetTracks`가 1회 순회로 복제본 포인터와 원본 후보를 동시에 수집하도록 개선했다.
  - **`FocusedTrackViewerProbe` / `LevelSelectorDisplaySupport` / `LevelKeyResolutionLogic`**: `(Module, MetadataToken)` 중복 가드 및 `FocusedMethodAllowsSameFrameSkip` 매핑으로 `SetTrack`/`Refresh` 대체 이름 메서드에서도 동일 프레임 UI 갱신이 누락되지 않게 했다. 3개 화면의 난이도 키 해석을 순수 로직 `LevelKeyResolutionLogic`으로 통일하고, `ResolvePropertySafe` 상속 탐색 및 씬 복귀 시 디바운스 리셋(`ResetFocusedViewerDebounce`)을 추가했다.
- **문서·단위 테스트**:
  - `BmsInjectionMathTests`, `LevelKeyResolutionLogicTests` 신규 추가 및 `CAST_AND_WRAPPER_CODE_REFERENCE.md`, `REFERENCE_CUSTOM_TRACK_PIPELINE.md`, `rationale.md` 현행화.
  - Release 빌드, 단위 테스트, `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과 (인게임 실기 플레이 검증은 미확인).

## [1.2.15] - 2026-12-02
3차(v1.2.15) 전수 감사: IL2CPP·리플렉션·패치 해석·SaveGuard/AllPerfect/UnlockAll/NoteMotion 업데이트 내성 전면 강화 및 단위 테스트 확충입니다.

- **리플렉션·패치 해석 업데이트 내성 강화 (`PatchResolutionLogic` / `ReflectionSupport` / `PatchTargetSupport`)**:
  - **`PatchResolutionLogic`**: `SafeGetConstructors`를 추가하고, `ScoreSignature`에서 기대 타입명 개수가 파라미터 수를 초과할 때 `-1` 반환하도록 수정했으며, `PickBestBySignature`에 선언 타입 우선순위(`declaringType`)를 부여했다. `ResolveLambdaMethod`는 2단계 중첩 클로저 및 `d__` 상태 머신 람다까지 탐색한다.
  - **`ReflectionSupport`**: `CollectTypeMatches`에서 Il2CppInterop이 노출하는 `_foo`/`m_foo` + `Foo` 쌍을 `NormalizeMemberStem`으로 접어 비접두 `Foo`를 우선 선택하도록 수정해 거짓 모호성 실패를 없앴다.
  - **`ReflectionSupport.Instantiation` / `PatchTargetSupport`**: `ScriptableObject.CreateInstance` 캐시 팩토리에서 이미 해석된 `Il2CppSystem.Type`을 캡처해 반복 조회를 없애고, `GetGameTypeIndex` 인덱스 생성을 `TypeLookupLock` 밖에서 수행한 뒤 원자적으로 교체하도록 개선했다.
- **패치 안전성·세션 보호·중복 스캔 제거 (`NoteMotionPatches` / `JudgeAllPerfectPatch` / `TrackUnlockAllPatch` / `TrackRecordSaveGuardPatch` / `SaveGuardLogic`)**:
  - **`NoteMotionPatches`**: `Prepare()`에서 파라미터 0이 `Single(float)`인지 검증해 개수 일치 폴백으로 인한 `PatchAll` 중단을 원천 차단했다.
  - **`JudgeAllPerfectPatch` / `TrackUnlockAllPatch`**: 런타임 `EJudgements.BLUE` / `ELockType.NONE` 열거형 상수 값 검증으로 열거형 순서 변경 시 오작동을 방지하고, `_lastScanAssemblyCount`로 어셈블리 수가 변하지 않은 씬 전환에서 반복 리플렉션 스캔을 생략하도록 했다. `TrackUnlockAllPatch.PatchMethod`는 `ResolveUnlockMethodCandidate`를 통해 선언 타입·첫 파라미터 타입(`IUnlockItem`)을 우선 검증하고 모호한 오버로드는 임의 후킹하지 않는다.
  - **`SaveGuardLogic` / `TrackRecordSaveGuardPatch` / `ModEntry`**: `ShouldPreservePlaySession`이 중간 `Loading`/`Transition` 씬에서도 세션을 유지하도록 보강하고, `ShouldClearLevelSelectorAlbum`으로 `ModeSelect`/`EnterTravel` 복귀 시에도 선택 앨범 캐시를 비운다. `TrackRecordSaveGuardPatch`는 `Pointer == IntPtr.Zero`인 죽은 IL2CPP 래퍼를 `null`로 처리하고 `catch` 폴백을 `SaveGuardLogic.Evaluate`로 통합했다.
- **검증**: Release 빌드, 단위 테스트(신규 리플렉션·해금·SaveGuard 테스트 포함), `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과 (인게임 실기 플레이 검증은 미확인).

## [1.2.14] - 2026-12-02
2차(v1.2.14) 전수 감사: `LogOnce` 상한 폭주 방지, 자켓/BGM 네이티브 메모리 누수 및 RAM 2배 점유 해소, 프리로드 동시성 스로틀링, `FileStamp` 단일 stat·경로 정규화 개선, `NoteMotion` 일시정지 복귀 영구 드리프트 수정 및 순수 로직 단위 테스트 추가입니다.

- **로그·서빙 캐시·메모리 누수 해소 (`HookRuntimeSupport` / `CustomJacketSupport` / `CustomBgmSupport`)**:
  - **`LogOnce` 상한 폭주 버그 수정**: `LoggedOnceCache`가 `MaxLoggedOnceEntries(4096)`에 도달한 뒤 미등록 키에 대해 매번 `true`를 반환해 매 프레임 로그 폭주가 일어날 수 있던 문제를 1회 경고 후 `false` 반환으로 수정했다.
  - **`CustomJacketSupport`**: `JacketCacheEntry`에 `Texture2D`를 함께 저장하고 `Sprite` 파괴 여부와 무관하게 독립 해제하도록 수정했으며, `ImageConversion.LoadImage(..., markNonReadable: true)`로 CPU 사본 RAM 점유를 절반으로 줄였다. 파일 미존재 시 `RecentServedJacketPaths`도 함께 정리하고 `AssetCacheEvictionLogic`을 통해 `RecentServedJacketKeepCount`가 `JacketCacheMaxEntries`를 초과해 방출을 막지 않도록 보정했다.
  - **`CustomBgmSupport`**: `EvictBgmCacheEntry`의 `Destroy`/`Dispose`를 예외 격리하고 `LoadCustomAudioClipCoroutine`에 `cachedClip` 추적을 추가해 도중 예외 시 미캐시 `AudioClip` 네이티브 누수를 막았다. 일시적 `IOException`/`UnauthorizedAccessException`은 영구 실패 캐시에서 제외하고, `_lastServedBgmPath`/`_lastServedPreviewPath`는 실제 캐시 적중·로드 시작 이후에만 기록하며, `StartCustomBgmPreload`를 최대 2개 동시 디코드 코루틴 큐(`PreloadBgmQueueCoroutine`)로 제한해 기동 병목을 완화했다.
- **노트 연출 일시정지 드리프트 수정 & 스탬프 최적화 (`NoteMotionSupport` / `FileStampSupport`)**:
  - **`NoteMotionLogic` / `NoteMotionSupport`**: `NoteMotionState.TransformPtr` 추적으로 일시정지/`>5`프레임 공백 뒤 복귀 시에도 살아 있는 동일 노트의 `BasePosition`을 정확히 복원해 가로 오프셋 영구 드리프트를 방지하고 위상/배율을 유지하도록 수정했다. 또한 0속도·극미세 시간차(`<1ms`)·장시간 공백(`>0.25s`)·비정상 스파이크 속도 가드를 추가했다.
  - **`FileStampPathLogic` / `FileStampSupport`**: `GetLastWriteTimeUtcFresh`를 단일 `FileInfo` 조회로 통합하고, `NeedsFullPathNormalization`으로 파일명 내부 `..`(예: `song...ogg`)의 불필요한 `GetFullPath` 폴백을 막으면서 중복 `\\`·도트 세그먼트를 정확히 정규화했다.
- **문서·단위 테스트**:
  - `AssetCacheEvictionLogicTests`, `FileStampPathLogicTests`, `NoteMotionLogicTests` 신규 추가 및 `docs/handover/rationale.md`, `docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md` 현행화.
  - Release 빌드, 단위 테스트, `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과 (인게임 실기 플레이 검증은 미확인).

## [1.2.13] - 2026-12-02
1차(v1.2.13) 전수 감사: `BmsChart` 파서 정확성·지시어 방어, `SafeTextReader` 스트리밍/UTF-32 안정성, `GameVersionLogic`/`HookHealth` 지문·Steam 빌드·핵심 기능 감지 강화, `CustomConfig`/`CustomAlbum`/`CustomTrackInfo` 다국어·설정 경계 보강입니다.

- **BMS 파서 무결성·지시어 방어 (`BmsChart`)**:
  - `#WAVVOL`/`#WAVPAN` 등 비-파일 지시어 및 파일명 없는 `#WAV` 줄이 3자리 확장 모드로 오판되는 문제를 차단하고, `#BPM<id>` ID 검증으로 `#BPMMAX` 등이 채널 `08` 폭 판정을 깨뜨리지 않도록 수정했다.
  - 다중 `#LNOBJ` 선언 지원, `ApplyLnObjConversion`의 동률 박자 결정적 정렬(분수 교차곱 + 원본 인덱스) 및 고아 `#WAV HoldEnd` 정규화를 추가했다.
  - LN 채널(`51~59`/`61~69`) 정렬을 정확한 `long` 분수 교차곱으로 바꾸고 홀수 말단 노트를 일반 노트로 정리하며 경고하도록 수정했다.
  - `#RANDOM`/`#IF` 흐름 제어 감지 경고 추가, 미매핑 채널(`17`/`27`/`57`/`67`) 제외, `TryGetOrParse`의 `(LastWriteUtc, FileLength)` 캐시 및 실패 시 stale 캐시 무효화/중복 `stat` 제거, `ToFraction` `int` 오버플로 가드를 적용했다.
- **인코딩·스트리밍 안정성 (`SafeTextReader`)**:
  - UTF-32 BE BOM(`00 00 FE FF`) 지원 추가, `DetectStreamEncoding`에서 tail 트림 후 `validateLen <= firstNonAscii` 시 거짓 UTF-8 판정 방지, `DetectFileEncoding` 단일 `FileStream` 개방 전환.
  - `EnumerateLines`에서 `MaxTextFileBytes`·인코딩 판별을 우회하던 `File.ReadLines` 폴백을 제거하고 `TryReadNextLine`으로 중도 I/O 예외를 격리했다.
- **버전 감지 & 훅 헬스 강화 (`GameVersionLogic` / `HookHealth` / `InvocationPatches`)**:
  - 손상된 `v2|ga=none|...` 지문을 `FirstRun`으로 복구하고, `ShouldWriteFingerprint` 추출로 `GameAssembly.dll` 변경 + `global-metadata.dat` 미발견 시 경고가 매 실행 무한 반복되던 문제를 수정했다.
  - `SteamStateFlagUpdatePendingMask`에 `UpdateRunning(256)`·`Downloading(1048576)`·`Staging(2097152)`·`Committing(4194304)` 비트를 추가하고 `TryReadAcfValue`에 줄 시작 앵커 및 정규식 타임아웃을 적용했다.
  - `CheckSteamBuild`의 `SteamBuildState.Unknown` 경고 추가 및 `CriticalFeatures`에 `HookHealth.InvocationPrefixFeature`(`"공용 훅(Prefix)"`)를 등록했다.
- **설정·앨범·메타데이터 보강 (`CustomConfig` / `CustomAlbum` / `CustomAlbumRegistry` / `CustomTrackInfo`)**:
  - `CustomConfig`: UTF-32 LE/BE 개행 검사 및 이어쓰기 인코딩 지원, 전각 구분자(`：` / `＝`)·인라인 `#` 주석 제거, `AttachLogger` null 가드, `NoteSway`/`NoteSpeedChaos` 상한 클램프 및 음수 경고, 최초 생성 시 불필요한 디스크 재파싱 생략.
  - `CustomAlbum` / `CustomAlbumRegistry` / `CustomTrackInfo`: 폴더 경로 말단 구분자 정규화, 동일 난이도 중복 `.bms` 경고, 미존재/스캔 오류 시 영구 빈 캐시 방지 + `InvalidateCache()` 추가, 한국어(`코스믹`/`스텔라`/`보이드`)·번체(`恆星`/`虛空`) 난이도 키 추가.
- **검증**: Release 빌드, 단위 테스트(신규 테스트 포함), `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과 (인게임 실기 플레이 검증은 미확인).

## [1.2.12] - 2026-12-01
v1.2.11 이후 3차 전수 감사: 사운드/자켓/파일스탬프/노트 연출/난이도 UI 런타임 안정성 및 캐시 최적화, 빌드·릴리즈·리버스 엔지니어링 스크립트·CI 하드닝, 사용자 문서 정합성 완성입니다.

- **런타임 서빙·노트 연출·UI 표시 안정성 및 성능 개선**:
  - **`CustomBgmSupport`**: `LoadCustomAudioClipCoroutine`에서 `Uri`/요청 준비를 `try/finally` 내부로 옮겨 초기 실패 시에도 `CustomBgmLoadsInProgress`와 대기 콜백을 정리하도록 수정하고, `www`/`downloadHandler` 정리를 콜백 통지보다 앞서 수행하게 순서를 바로잡았다. 또한 최근 서빙 경로(`_lastServedBgmPath`/`_lastServedPreviewPath`)와 `LevelSelectorAlbum` 음원을 LRU 방출 보호 대상에 포함했고, `StartCustomBgmPreload`는 실제 시작/준비된 경우에만 카운트를 올리며, `CustomBgmLoaderPatch.Prefix`의 프리뷰 판별 캐시(`BgmTargetIsPreviewCache`) 및 `LoggedMissingBgmKeys` 튜플 집합으로 핫패스 락과 문자열 할당을 제거했다.
  - **`CustomJacketSupport`**: 최근 서빙한 12개 자켓(`RecentServedJacketPaths`)을 LRU 방출에서 보호하고, 32MB 상한(`MaxJacketFileBytes`)·누락 파일 재검증·`Texture2D(..., mipChain: false)` 비밉맵 할당·일시적 `IOException`/`UnauthorizedAccessException` 실패 캐시 영구 고착 방지를 적용했으며, `LoggedServedJacketPaths` 키를 정규화된 `fullPath`로 통일했다.
  - **`FileStampSupport`**: `File.Exists` 기반 존재 캐시로 디렉터리 오탐을 막고, `GetLastWriteTimeUtcFresh`/`ToServePath` 예외 격리 및 `..`/혼합 구분자 정규화, `StampRecheckTicks` 정적 캐시·역전 시각 방어·`MaxStampCacheEntries(1024)` 상한을 추가했다.
  - **`NoteMotionSupport` / `NoteMotionPatches` / `ResetPlaySessionState`**: `ApplyNoteMotion`의 `RectTransform` null 검사를 Unity `== null`로 통일하고, 저속 노이즈(`|vx|+|vy| < 1`)의 레인 속도 덮어쓰기를 막았다. `NoteMotionPatches`에 `[ThreadStatic]` 재진입 깊이 가드(`_noteMotionCallDepth`) + `Finalizer`를 추가하고, `ResetPlaySessionState()`에서 `ResetNoteMotionState()`를 호출해 플레이 종료 시 `RectTransform` 참조가 남지 않게 했다.
  - **`LevelSelectorDisplaySupport` / `FocusedTrackViewerProbe`**: `IsKnownLevelKey` 분리로 부분 난이도 앨범의 잘못된 순서 폴백 덮어쓰기를 방지하고, `HandleResultPlayInfoLevelDisplay`의 `playTrack` 존재 시 `CurrentPlayAlbum` 오폴백을 막았으며, `ApplyCustomLevelDisplayToFocusedViewer`에 보조 콜백(`FetchJacketImage`/`LoadPreviewBGM`) 전용 동일 프레임 디바운스·`HandleLevelSelectorRefresh` 재진입 가드·`ConcurrentDictionary` 세터 캐시·`AmbiguousMatchException` 방어·정적 후보 배열 추출을 적용했다.
- **빌드·도구·스크립트·CI 하드닝**:
  - `STARGAZER custom chart.csproj`(`CopiedFiles` 있을 때만 `[Deploy]` 출력), `STARGAZER custom chart.Tests.csproj`(`<LangVersion>latest</LangVersion>`), `build.bat`(강제 `taskkill` 제거·추가 인자 전달·미설정 `GamePath` 전달 방지), `tools/bodycheck/Program.cs`(CLI 플래그 검증·상대 경로 세그먼트 기반 `obj`/`bin` 필터), `tools/release.ps1`(오프라인 dry-run 시 `git fetch` 경고 폴백), `.github/workflows/test.yml`(`permissions`/`concurrency`)를 개선했다.
  - `scripts/decompile.ps1`, `dump_il2cpp.ps1`, `disasm.ps1`, `slice.ps1`, `strip_bodies.py`에 `$ErrorActionPreference = 'Stop'`, `$LASTEXITCODE`/경로 검증, `IL2CPP_DUMPER`/`REA_TOOLS_DIR` 환경 변수 폴백, `decompiled/Directory.Build.props` 자동 생성을 추가했다.
- **문서 정합성 완료**:
  - `docs/GUIDE_CUSTOM_ALBUM.md`, `README.md`, `docs/handover/build-and-deploy.md`를 현행화했다.

## [1.2.11] - 2026-12-01
v1.2.10 이후 2차 전수 감사: IL2CPP/리플렉션 업데이트 내성 전면 강화, 이중래퍼 메모리 누수 해소, BMS 주입 Expression 컴파일 고속화 및 Retry/멀티레이어 안전성 보강, `SafeTextReader` 대용량 LOH 할당 제거, 레퍼런스 문서 6종 현행화입니다.

- **업데이트 내성 전면 강화 (패치·리플렉션·IL2CPP)**:
  - **`PatchTargetSupport` / `PatchResolutionLogic`**: `(Module, MetadataToken)` 정규화 키로 상속 메서드의 `ReflectedType` 차이로 인한 이중 패치·디스패치 누락을 방지하고, `GetAllMethods`에서 `IsAbstract`/`IsGenericMethod`/`IsGenericMethodDefinition`을 제외했으며, `IsConcreteIl2CppClass`에 제네릭·포인터 가드 및 예외 격리를 추가했다. `NonGameAssemblyPrefixes`에 서드파티 IL2CPP 어셈블리(`Il2CppUnity`, `Il2CppTMPro` 등)를 추가했다. 또한 `ResolveNestedType` 예외 격리, `ResolveMethodByShortSignature`의 기본 이름 우선순위 보장, `ScoreSignature` ByRef 언래핑, C# 로컬 함수(`g__`) 매칭을 구현했다.
  - **`ReflectionSupport` / `ReflectionSupport.Instantiation`**: IL2CPP `ScriptableObject.CreateInstance(Il2CppSystem.Type)` 시그니처 + `Il2CppType.From` 연동으로 데드코드 버그를 수정했다. `MemberAccessor`가 프로퍼티와 `get_` 게터를 중복 저장해 실패 시 2중 호출하던 문제와 `new` 섀도잉 `AmbiguousMatchException` 영구 `Empty` 캐싱을 수정했다. `CollectTypeMatches`는 프로퍼티 유일 후보 우선 및 멤버별 예외 격리를 적용했고, `ResolveMemberSetter`는 배열 할당 제거·백킹 멤버 제외·`TargetInvocationException.InnerException` 언래핑(`FormatExceptionMessage`)을 적용했다.
  - **`TrackSelectorCollectionSupport` / `TrackSelectorCloningSupport`**: `CastToType`에서 `TryCast<T>()`가 존재하지만 `null`을 반환한 경우 `IntPtr` 생성자로 타입 혼동 래핑을 하지 않고 `null`을 반환하도록 수정했다. `IsIl2CppInternalMember`에 `Il2CppObjectBase`/`Il2CppSystem.Object` 선언 타입 제외 및 `WasCollected`를 추가하고, `CopyFieldsAndProperties` 타입 호환 검증과 `CloneMetaData` `null` 반환 통일을 적용했다.
  - **`JudgeAllPerfectPatch` / `TrackUnlockAllPatch` / `FocusedTrackViewerProbe` / `SaveGuard`**: `JudgeAllPerfectPatch`의 `ResolveInnerResultType` 예외 격리, `TickEventData.Pointer != IntPtr.Zero` 검사, `CurrentPlayAlbum != null` 연동 일관성(`ShouldApplyAllPerfect`)을 추가했다. `TrackUnlockAllPatch`는 `AccessTools.PropertyGetter` 인자 0개 검사·`SafeGetMethods`·`!IsAbstract`·중복 경고 억제(`_warned`)를 적용했다. `FocusedTrackViewerProbe`는 `Static` 제외·상속 메서드 허용·주 이름 우선 매칭으로 개선했다. `SaveGuardLogic.ShouldPreservePlaySession`에서 `Playlist`/`Replay`/`Display`/`HowToPlay` 비플레이 씬 오탐을 제외하고, `TrackRecordSaveGuardPatch`가 로컬 캡처된 `IsCustomChartPlayActive`로 안전하게 방어 차단하도록 했다.
- **메모리 누수 해소 및 병목 해결**:
  - **`HookInvocationSupport` / `HookRuntimeSupport`**: `OwnPatternLoaderWrappers`를 `WeakReference<object>` + 현재 플레이 전용 강참조(`_activePatternLoaderWrapper`)로 전환해 최대 64판 분량의 `StargazerPlayer`/Play 씬 그래프 누수를 해소했다. `HookSites`를 `ConcurrentDictionary`로 바꿔 핫패스 락을 제거하고, `TryWrapPatternLoaderOnCompleted`의 `Action<Pattern>` IL2CPP `TryCast`·타입 검증을 보강했다. `LoggedOnceCache`에 안전 상한(4096)을 추가했다.
  - **`HookNoteProbes` / `HookNoteProbes.BmsInject`**: `LastProbedPatternPtr`을 `TryInjectBmsChart` 성공 후에만 기록하고, Retry 시 0번 마디 비-4/4 변조를 막기 위해 마디 길이를 표준 4/4(`4/1`) 기준으로 독립 생성하며, 보조 레이어의 `Areas`도 비우도록 수정했다. `BeatInfoInjectorMetadata`·`NotePropertyInjectorMetadata` 쓰기 가능성/홀드 속성 폴백을 고치고, `CompiledMemberHelper`(`System.Linq.Expressions.Expression`)로 `Area`/`BeatInfo`/`Note`/`NoteProperty` 생성·설정을 델리게이트 컴파일해 BMS 주입 병목을 대폭 개선했다. `EnumerateCollectionItems`의 `IEnumerator` `Dispose()` 보장 및 빈 `IEnumerable` 폴백 버그도 수정했다.
  - **`SafeTextReader`**: `DetectLegacyEncoding`에서 불필요한 3중 전체 문자열 할당을 제거하고 `TryDecodeStrict` 4바이트 경계 조기 `break` 버그·`ScoreCp949` UHC 범위·UTF-32 LE BOM 판별·`okCount == 0` 휴리스틱 폴백·`FileStream` 직접 길이 검사(`ReadAllLines`/`EnumerateLines`)를 적용했다.
- **레퍼런스 문서 현행화 & 검증**:
  - `docs/REFERENCE_BMS_CONVERSION.md`, `REFERENCE_CUSTOM_TRACK_PIPELINE.md`, `REFERENCE_ALL_PERFECT.md`, `REFERENCE_DECOMPILED.md`, `TRACK_METADATA_REFERENCE.md`, `CAST_AND_WRAPPER_CODE_REFERENCE.md`를 현행 코드와 일치시켰다.
  - Release 빌드, 단위 테스트(신규 `PatchResolutionLogicTests`·`SaveGuardLogicTests`·`SafeTextReaderTests` 6건 포함), `tools/bodycheck`(자체 검사·게임 인터롭 포함) 검증 완료.

## [1.2.10] - 2026-12-01
v1.2.9 이후 1차 전수 감사: BMS·설정·앨범·트랙정보 데이터 무결성 보강, TrackSelector 원본 오염 차단 및 부분 주입 누락 수정, 초기화 단계 예외 격리, 핵심 문서 정합성 복구입니다.

- **치명적/높음 버그 수정**:
  - **공식 `"Starting Point"` `artistInfos` 원본 오염 폴백 제거 (`TrackSelectorReflectionSupport`)**: `TrySetArtistInfosDictionary` 실패 시 `existingDict`에 `set_Item`을 인플레이스로 호출해 원본 작곡가를 덮어쓰던 폴백을 제거하고, 타입 기반 `Dictionary<String,String>` 폴백 탐색을 캐시 및 유일성 검사로 제한했다.
  - **정렬/필터 목록에서 커스텀 곡 부분 누락 수정 (`TrackSelectorHookSupport`)**: 첫 항목만 보고 조기 반환하던 `IsCustomChartTrack(firstItem)` 단축 검사를 제거하고 전체 목록 스캔(`FindAlbumsMissingFromList`)과 `2048` 폴백 상한을 적용했으며, 성공 로그가 실제 `Insert` 성공 곡만 출력하도록 고쳤다.
  - **`BmsChart` 파서 무결성·오버플로·채널 필터링**: `#BPM`/`#BPM<id>`/채널 `02`에 `double.IsFinite` 검사를 추가하고, `ToFraction`의 초소형(`0.001`)·거대 비율 오근사 및 `int` 캐스트 오버플로를 방어했다. `#WAVCMD` 접두가 3자리 확장 모드로 오판되던 문제를 차단하고, BGA(`04`/`06`/`07`)·비가시(`31..49`) 등 비플레이 채널이 꼬리 빈 마디를 만들거나 0노트 차트로 덮어쓰지 않도록 필터링했다. 또한 확장(3자리) 차트의 2자리 채널 `08` 폭 판정, LN 채널 결정적 정렬(`Order`), `#LNOBJ` 교차곱 분수 정렬, 사운드 ID 인턴 풀, `TryGetOrParse` 경로 예외 격리를 적용했다.
  - **대용량 `config.txt` 변조 차단 및 설정 안정성 (`CustomConfig`)**: 16MB 초과 `config.txt`에 대한 `EndsWithNewLine`의 `File.ReadAllText` 전체 읽기·강제 append를 차단하고 `FileStream` 끝 바이트만 검사하도록 바꿨다. 음수 캐시 상한(`BgmCacheMaxEntries`/`JacketCacheMaxEntries`)은 `0`(무제한) 대신 경고를 남기고 기본값으로 복원하며, 빈 값 키 중복 append 방지 및 `PendingLogsLock` 밖 콜백 호출·`ResolveBaseDirectory` volatile 보호를 추가했다.
- **엔트리포인트·헬스·앨범·트랙정보 개선**:
  - **`ModEntry` 단계별 예외 격리**: `OnEarlyInitializeMelon`에서 `SafeTextReader.EnsureInitialized()`를 먼저 호출하고, `OnInitializeMelon`·`ApplyDeferredPatches`의 각 단계를 `RunStep`으로 개별 격리해 앞 단계 예외가 `TrackUnlockAllPatch`나 `SaveGuard` `[Health][CRITICAL]` 요약을 막지 않도록 했다.
  - **`HookHealth` & `GameVersionLogic`**: `_dirty` 플래그로 미변경 시 씬 전환마다 불필요한 요약 정렬·할당을 건너뛰고, `global-metadata.dat` 일시 미발견 시 기존 지문을 `meta=none`으로 덮어쓰지 않도록 보호했으며, `appmanifest` 읽기에 `FileShare.ReadWrite`를 적용하고 경고의 체크리스트 경로(`docs/handover/build-and-deploy.md`)를 정정했다. 손상된 `v2|` 지문(`ga=` 누락)을 `FirstRun`으로 복구하고 `IsUpdatePending`의 빈 `buildId` 오탐을 막았다.
  - **`CustomAlbum` / `CustomTrackInfo`**: `preview.ogg`가 `MusicPath`로 오인식되는 문제를 수정하고, 한국어 자켓 `.jpg`/`.jpeg` 후보 추가, 난이도 BMS 단독 + 16MB 초과 중복 경고 제거, 결정적 난이도 폴백(`stellar` → `cosmic` → `void`), 전각 구분자(`：`/`＝`) 및 16MB 초과 `null` 반환, `IReadOnlyDictionary` 노출을 적용했다.
- **문서 정합성 복구 & 잔여물 청소**:
  - `AGENTS.md`(DLL 파일명 `STARGAZER custom chart.dll`, `TrackSelector.Set` Postfix/구현 파일, `scripts/decompile.ps1` 설명, 섹션 번호·중복 구분선 정리), `docs/handover/build-and-deploy.md`(깨진 `CHANGELOG.md` 링크), `docs/handover/rationale.md`(결과 씬 현행화), `docs/README.md`(`docs/handover/` 인덱스 추가)를 정정했다.
  - 로컬 잔여 슬라이스(`slices/JudgementExtension.*`) 및 오래된 `dist/` 산출물(`v1.1.0`~`v1.2.7`)을 정리했다.

## [1.2.9] - 2026-11-30
v1.2.8 이후 전수 감사·결과 씬 세션 보존 버그 수정·IL2CPP 캐스트/사전 복제 격리·다국어 인코딩 판별 강화·업데이트 내성 보강입니다.

- **치명적 버그 수정 (결과 씬 세션 상태 보존 & SaveGuard/결과 난이도 복원)**:
  - `ModEntry.OnSceneWasLoaded`가 `Play` 외의 모든 씬(결과 화면 `ResultClear`·`ResultFail` 포함)에서 `ResetPlaySessionState()`를 호출해, 결과 씬에서 `TrackRecordSaveGuardPatch`의 4개 방어 가드와 `HandleResultPlayInfoLevelDisplay`가 무력화되던 문제를 수정했다. 이제 `SaveGuardLogic.ShouldPreservePlaySession`으로 `Play`·`Result` 씬에서 세션 상태를 유지한다.
- **높음 버그 수정 (IL2CPP 메타데이터/BGM/노트/자켓 안전성)**:
  - **독립 `artistInfos` 사전 생성**: `INNER_TrackMetaData` 복제 및 다국어 작곡가 적용(`TrackSelectorCloningSupport`·`TrackSelectorReflectionSupport`) 시 얕은 복사된 `"Starting Point"` 원본 `artistInfos` 사전을 제자리에서 변조하지 않고 새 `Il2CppSystem.Collections.Generic.Dictionary<string, string>`을 생성·할당한다.
  - **BGM `DownloadHandler` IL2CPP 캐스트 및 캐시 수명 보완 (`CustomBgmSupport`)**: `www.downloadHandler as DownloadHandlerAudioClip`이 IL2CPP 래퍼에서 항상 `null`이 되던 문제를 `TryCast<DownloadHandlerAudioClip>()`(null 가드·미캐시 시 `www.downloadHandler?.Dispose()` 포함)로 교체하고, Unity `clip != null` 검사, 활성 곡(`CurrentPlayAlbum?.MusicPath`/`PreviewPath`) LRU 방출 보호, `StartCustomBgmPreload`의 `BgmCacheMaxEntries` 상한 적용을 추가했다.
  - **노트 연출 복원 가드 (`NoteMotionSupport`)**: `RestoreNoteBasePosition` Prefix에서 Unity `transform != null` 확인과 `frame - state.LastFrame <= 5` 검사를 추가해 파괴된 `RectTransform` 접근 및 재사용 포인터 오복원을 방지했다.
  - **자켓 리소스 예외 정리 (`CustomJacketSupport`)**: `Sprite.Create` 이후 예외 시 생성된 `Texture2D`/`Sprite`를 `catch`에서 해제하고, 현재 선택·플레이 중인 앨범 자켓을 LRU 방출에서 보호한다.
- **BMS 파싱 및 다국어/설정 안정성**:
  - **`BmsChart`**: `#LNOBJ` 변환을 정규화 레인이 아닌 원본 채널(`OriginalChannel`) 기준으로 묶어 7K/2P 채널 충돌을 방지하고, `#LNOBJ` 뒤 공백 검증을 추가했다. 마디 내 BPM 변경은 파일 줄 순서가 아니라 박자 슬롯 순으로 정렬하며, 확장(3자리) 차트의 채널 `08`(`#BPM001`)을 지원하고, 마지막 노트 마디 뒤 고아 `02`/`03`/`08` 줄이 빈 마디를 부풀리지 않도록 수정했다.
  - **`SafeTextReader`**: `CodePagesEncodingProvider.Instance` 기반 CP949(949)·Shift-JIS(932)·GB18030 엄격 디코딩 및 스크립트/바이트 휴리스틱 판별을 추가하고, 앞 8KB가 순수 ASCII여도 뒤에 비-ASCII 바이트가 있는 파일에서 거짓 UTF-8로 확정하지 않도록 개선했다.
  - **`CustomConfig` / `HookHealth`**: `CustomConfig._current` 초기화를 락(`CurrentLock`)으로 보호하고, `AppendMissingEntries`가 기존 파일 인코딩(UTF-16 LE/BE 등)을 보존해 줄바꿈 확인 및 추가 기록을 수행한다. `HookHealth._lastSummary` 읽기/쓰기를 `lock (Gate)` 안으로 이동했다.
- **업데이트 내성 & 정리**:
  - `PatchResolutionLogic.DescribeMethod`에 `SafeGetParameters`를 적용하고, `SafeGetProperties`·`SafeGetFields`·`SafeGetMethods`·`SafeGetIndexParameters` 헬퍼로 `ReflectionSupport`·`TrackSelector*`·`HookInvocationSupport`·`HookNoteProbes.BmsInject`의 리플렉션 탐색을 예외 격리했다.
  - 미사용 `CustomAlbumRegistry.Invalidate()`와 `tools/bodycheck`의 도달 불가 `CS0103` 분기를 제거하고, `.gitignore`(`.agents/`, `.claude/`) 및 `scripts/*.ps1`의 `$env:GAME_PATH` 지원을 정리했다.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 104건(신규 결과 씬 세션 보존, `#LNOBJ` 원본 채널 분리·지시어 공백, 박자 순 정렬 BPM·확장 `08`·꼬리 빈 마디 방지, CP949/Shift-JIS·8KB 이후 비-ASCII 스트리밍, UTF-16 LE 설정 추가 보존 테스트 추가) 전원 통과, `tools/bodycheck`(자체 검사·게임 인터롭 포함) 통과.
- **알려진 한계**: 커스텀 곡 실제 인게임 플레이(결과 씬 SaveGuard 방어 가드·난이도 표시, BGM/자켓 서빙, 노트 연출)는 실기 미확인.

## [1.2.8] - 2026-11-29
v1.2.7 이후 전수 감사·BMS 롱노트 페어링 정확성 수정·진정한 스트리밍 리더·커서 핫패스 할당 제거·업데이트 내성 강화입니다.

- **버그 수정 (BMS 롱노트 페어링 & `#LNOBJ` 보호)**:
  - **LNTYPE 1 채널(51~59, 61~69) 페어링 정확성 수정**: 기존에는 파일 줄 순서대로 정규화된 4레인 채널(`effectiveChannel`)을 키로 토글해, 마디가 비순차 기록되거나 같은 레인으로 매핑되는 확장 LN 채널(예: 51·58 → 11)이 겹치면 시작/끝 짝이 꼬일 수 있었다. 이제 원본 LN 채널별로 모아 마디·박자 오름차순 정렬 후 독립적으로 `HoldStart`/`HoldEnd`를 교대 부여한다.
  - **`#LNOBJ` 고아/연속 마커 방어**: `#LNOBJ`가 연속 등장하거나 직전 노트가 이미 `HoldStart`/`HoldEnd`일 때, 더 앞선 일반 노트를 `HoldStart`로 승격해 기존 롱노트를 감싸며 망가뜨리던 문제를 막았다(바로 직전 노트가 `Normal`일 때만 승격).
  - **BMS 차트 캐시 상한 및 무효화 연동**: `BmsChart.TryGetOrParse` 캐시에 LRU 상한(64개)과 `ClearCache()` API를 추가하고, `CustomAlbumRegistry.Invalidate()` 호출 시 BMS 캐시도 함께 초기화하도록 연동했다.
- **병목·메모리 개선**:
  - **`SafeTextReader.EnumerateLines` 진정한 스트리밍 전환**: 기존에는 지연 열거 시에도 `File.ReadAllBytes`로 파일 전체를 메모리에 올려 디코딩했다. 이제 `FileStream` 앞부분 최대 8KB 프리뷰(UTF-8 멀티바이트 경계 보정 포함)로 BOM·인코딩을 판별한 뒤 `StreamReader`로 한 줄씩 스트리밍해, 대용량 BMS 메타데이터 헤더 조회 시 파일 전체 I/O 및 문자열 할당을 제거했다.
  - **커서 이동 핫패스 문자열 할당 제거 & 콜백 실패 폴백**: `CustomJacketLoaderPatch`·`CustomBgmLoaderPatch` 캐시 히트 경로의 `LogOnce($"...")` 보간 문자열 키 할당을 전용 `HashSet`으로 교체하고, `TryInvokeSingleArgCallback` 실패 시 원본 로더를 차단하지 않고 되돌리도록 안전성을 보강했다.
  - **DualWrapper 공식 곡 조기 탈출**: 2차 `onCompleted` 래퍼 람다 안에서도 `IsCustomChartPlayActive`를 먼저 확인해 로더 재사용 시 공식 곡의 불필요한 호출을 줄였다.
- **업데이트 내성 강화 (리플렉션 `GetParameters()` 예외 격리 확장)**:
  - 공용 `PatchResolutionLogic.SafeGetParameters` / `SafeGetParameterCount`를 도입해 `TrackUnlockAllPatch`, `ReflectionSupport`, `TrackSelectorCollectionSupport`, `TrackSelectorCloningSupport`, `HookNoteProbes.Collection`, `HookNoteProbes.BmsInject` 전역에서 깨진 인터롭 메서드/생성자의 `GetParameters()` 예외를 격리했다.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 88건(신규 비순차·충돌 LN 채널 페어링, `#LNOBJ` 고아 방어, BMS 캐시 초기화, `SafeTextReader` GB18030 스트리밍·8KB UTF-8 멀티바이트 경계 테스트 5건 추가) 전원 통과, `tools/bodycheck`(게임 인터롭 포함) 통과.
- **알려진 한계**: 커스텀 곡 실제 인게임 플레이(BMS 주입·SaveGuard·마디별 BPM 변경) 및 곡 선택 화면 서빙 경로는 실기 미확인.

## [1.2.7] - 2026-11-27
v1.2.6 이후 BMS 채널 호환성 확장 및 앨범 캐시 핫리로드 API 추가입니다.

- **BMS 7키·9키·2P 및 스크래치 레인 채널 호환성 확장**:
  - 기존 4키 중심 채널 외에 1P 7키/9키 확장 건반(채널 `14`, `15`, `18`, `19`) 및 2P 전 채널(`21~29`), 2P 롱노트 채널(`61~69`)을 정규 게임 4레인 순환 규칙(`16` 위, `12` 오른쪽, `13` 아래, `11` 왼쪽)으로 자동 정규화하는 `NormalizeToCoreChannel`을 구현했다.
  - 다양한 BMS 키 배치(7Key, 14Key 더블 등)로 작성된 커스텀 차트도 누락되거나 건너뛰지 않고 4방향 트랙에 알맞게 연출/주입된다.
- **앨범 레지스트리 핫리로드 (`CustomAlbumRegistry.Invalidate`) 및 동시성 락**:
  - `CustomAlbumRegistry`에 `ScanLock` 동시성 락을 추가하여 다중 스레드/코루틴 환경에서 앨범 스캔 중복 진입을 방지했다.
  - 외부 또는 인게임 이벤트에서 `hwa` 폴더 변경 사항을 즉시 반영할 수 있도록 `Invalidate()` 캐시 무효화 API를 제공한다.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 83건(신규 7키/2P/LN 채널 정규화 테스트 1건 추가) 전원 통과, `tools/bodycheck`(게임 인터롭 제외 본체 net6 검사) 통과.
- **알려진 한계**: 7키/2P 채널 차트의 4방향 트랙 인게임 배치는 곡에 따라 패턴 밀도가 높아질 수 있음(실기 플레이 확인 권장).


## [1.2.6] - 2026-11-27
v1.2.5 이후 표준 BMS 규격(롱노트 및 마디별 BPM 변경) 확장 및 파이프라인 연동입니다.

- **표준 BMS 롱노트 규격 지원 (`#LNOBJ` 및 채널 `51~59`)**:
  - 기존 #WAV 파일명 키워드(`hold 시작`, `hold 끝` 등) 기반 판정에 더해, BMS 표준 롱노트 종료 오브젝트 선언인 `#LNOBJ <id>` 파싱을 구현했다. 지정된 사운드 ID 노트를 `HoldEnd`로 변환하고 동일 채널의 직전 선행 일반 노트를 `HoldStart`로 자동 승격한다.
  - 표준 롱노트 채널인 채널 `51~59`(`LNTYPE 1`)를 지원한다. 채널 번호를 1P 일반 채널 `11~19`로 자동 매핑하고 첫 등장 노트를 `HoldStart`, 다음 노트를 `HoldEnd`로 교대 처리하여 BMS 표준 차트의 롱노트가 게임 엔진 판정에 완벽히 반영되도록 했다.
- **마디별 BPM 변경 지원 (채널 `03`, 채널 `08`, `#BPM<id>`)**:
  - 채널 `03`(16진수 정수 BPM) 및 채널 `08`(`#BPM<id>` 인덱스 정의 참조)을 파싱하여 마디별 BPM 변경 맵을 구축하고, 타임라인 생성 시 `BmsMeasure.Bpm`에 순차 누적 적용했다.
  - `HookNoteProbes.BmsInject`에서 마디 영역(`Area`) 생성 시 곡 시작 고정 BPM(`chart.Bpm`) 대신 각 마디별 고유 BPM(`measure.Bpm`)을 `Area.AreaBPM` 필드에 주입하도록 연동하여, 변속이 포함된 커스텀 채보의 박자와 스크롤 속도가 정확히 동기화된다.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 82건(신규 `#LNOBJ` 변환, 채널 `51~59` 롱노트 페어링, 채널 `03`/`08` 마디별 BPM 변경 검증 3건 추가) 전원 통과, `tools/bodycheck`(게임 인터롭 제외 본체 net6 검사) 통과.
- **알려진 한계**: 마디 내 다중 변속 발생 시 마디 대표값(마지막 BPM)으로 근사 적용(경고 기록), 마디별 BPM 변경 인게임 실기 플레이는 실기 미확인.


## [1.2.5] - 2026-11-26
v1.2.4 이후 전수 감사·자켓 LRU 캐시 관리·지연 스트리밍 최적화·업데이트 내성 강화입니다.

- **자켓 메모리 누수 방지 (LRU 캐시 관리 & 설정 추가)**: BGM 캐시(`BgmCacheMaxEntries`)와 마찬가지로 자켓 스프라이트/텍스처에도 LRU 캐시 관리(`JacketCacheMaxEntries`, 기본값 32)를 도입했다. 커스텀 곡이 수십~수백 개일 때 곡 선택 화면을 탐색해도 사용하지 않는 자켓 Texture2D/Sprite가 메모리에 무한 누적되지 않고 가장 오래 접근되지 않은 자켓부터 안전하게 파괴·해제된다.
- **BMS 헤더 및 설정 파싱 병목/할당 제거 (SafeTextReader 지연 스트리밍)**: `SafeTextReader.EnumerateLines`를 추가해, 메타데이터 조회 시 대용량 BMS 전체를 `string[]`으로 일괄 쪼개던 수천~수만 개의 문자열 할당을 제거했다. `BmsChart.ReadHeaderMetadata`는 `#TITLE`/`#ARTIST` 탐색 또는 마디 데이터(`#mmmcc:`) 진입 시 즉시 탈출하도록 최적화되어 수십 개 앨범 초기 스캔 시의 CPU/메모리 부하를 대폭 줄였다.
- **업데이트 내성 강화 (결과 화면 난이도 표시)**: `HandleResultPlayInfoLevelDisplay`에서 게임 업데이트로 `ITravelResultData`의 `PlayData` 또는 `PlayTrack` 구조가 변경·래핑되어도, 플레이 진입 시 저장된 `CurrentPlayAlbum`과 `CustomChartPlayLevelKey`로 방어적 폴백하여 결과 씬의 커스텀 난이도 배지가 누락되지 않도록 내성을 강화했다.
- **포맷 및 다국어 지원 확장**:
  - `CustomAlbum`: 자켓 후보에 `illust.png`/`illust.jpg`/`illustration.png`/`일러스트.png` 추가, 음원 후보에 한국어/중국어(`음원`, `음악`, `音乐`) 및 프리뷰 후보(`미리듣기`, `프리뷰`, `试听`) 추가.
  - `BmsChart`: 일본어 BMS 롱노트 키워드(`開始`, `終了`) 인식 추가.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 79건(신규 지연 스트리밍, 자켓 캐시 설정, 확장 후보, 헤더 조기 탈출 등 5건 추가) 전원 통과, `tools/bodycheck`(게임 인터롭 제외 본체 net6 검사) 통과.
- **알려진 한계**: 커스텀 곡 실제 플레이(BMS 주입·SaveGuard·래퍼 재사용)와 곡 선택 화면 서빙 경로는 실기 미확인.

## [1.2.4] - 2026-11-26
v1.2.3 이후 2차 전수 감사입니다.

- **BMS 주입 래퍼 겹침 수정**: 커스텀 곡을 플레이할 때마다 패턴 로더 콜백(`onCompleted`)을 감싸는 2차 경로 래퍼가, 게임이 로더를 재사용하면 지난번 래퍼 위에 한 겹씩 쌓일 수 있었다(중복 주입은 막혔지만 호출 깊이와 로그가 플레이마다 늘어남). 우리가 만든 래퍼는 다시 감싸지 않는다.
- **업데이트 내성 (기동 점검 추가)**: `[Health]`에 `BMS 채보 주입 경로` 항목을 추가했다. 게임 업데이트로 채보 주입의 1차(람다 훅)·2차(onCompleted 래퍼) 경로가 끊겼는지 커스텀 곡을 플레이하지 않고도 기동 로그에서 바로 보인다.
- **병목**: 곡 선택 커서 이동·난이도 화면 리프레시마다 만들던 로그 키 문자열과 리플렉션 후보 이름 배열 할당을 없앴다.
- **문서**: `AGENTS.md`에 위 설계 의도와 실기 스모크 테스트 함정(`Latest.log`가 덮어써져 지난 실행 로그를 읽는 문제) 추가.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 74건 통과, `tools/bodycheck`(게임 인터롭 포함) 통과, 실기 기동 `[Health]` 전 기능 정상(신규 `BMS 채보 주입 경로 2/2` 포함), 모드 오류 0건.
- **알려진 한계**: 커스텀 곡 실제 플레이(BMS 주입·SaveGuard·래퍼 재사용)와 곡 선택 화면 서빙 경로는 실기 미확인.

## [1.2.3] - 2026-11-25
v1.2.2 이후 전수 감사·무한 로딩 위험 수정·서빙 경로 병목 개선입니다.

- **버그 수정 (BGM 무한 대기 위험)**: 커스텀 음원 서빙 훅이 콜백을 대기열에 먼저 걸고 로드를 시작했는데, 파일이 막 지워졌거나 같은 파일로 이미 디코딩에 실패한 상태면(존재 확인은 최대 2초 묵은 값) 로드가 시작되지 않아 콜백이 영원히 불리지 않을 수 있었다(게임이 음원을 기다리며 멈춤). 이제 로드가 실제로 시작/진행 중일 때만 콜백을 걸고, 캐시가 준비됐으면 바로 서빙, 아니면 원본 음원으로 되돌린다. 디코딩 코루틴 시작이 예외로 실패해도 "진행 중" 표시가 남지 않게 했다.
- **병목**: 곡 선택 커서 이동마다 자켓·BGM·프리뷰 서빙 훅이 하던 `Path.GetFullPath`를 없앴다. 앨범을 읽을 때 경로를 한 번 절대 경로로 정규화해 두고 그대로 캐시 키로 쓴다.
- **문서**: `AGENTS.md`에 BGM 대기 콜백 설계 의도와 Dead End 20(비동기 대기열에 콜백 선등록) 추가.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 74건(경로 정규화 테스트 추가) 통과, `tools/bodycheck`(게임 인터롭 포함) 통과, 실기 기동 `[Health]` 전 기능 정상(공용 훅 6/6·2/2, SaveGuard 1/1, FocusedTrackViewer 4/4, 올 퍼펙트 4/4, 전곡 해금 7/7, BGM 2/2, 자켓 1/1), 모드 오류 0건.
- **알려진 한계**: 곡 선택 화면 서빙 경로와 커스텀 곡 실제 플레이(BMS 주입·SaveGuard 차단 로그)는 실기 미확인(기동 `[Health]`만 확인).

## [1.2.2] - 2026-11-24
v1.2.1 이후 전수 감사·기록 보호 보강·업데이트 내성·병목 개선입니다.

- **기록 보호 버그 수정 (SaveGuard)**: 공식 곡에도 `AllPerfect`를 켠 상태(`AllPerfect=true`, `AllPerfectCustomOnly=false`)에서 결과 객체(`result`)나 `PlayTrack` 추출이 실패하거나 `SaveGuard` 판정 중 예외가 나면 저장이 통과되던 구멍을 막았다(`BlockOfficialAllPerfect`로 fail-closed, `autoplay=true`와 동일 기준).
- **업데이트 내성 강화**:
  - `TrackSelectorCloningSupport`: v1.2.0에서 추가한 메타데이터 형식 폴백이 발동해 `INNER_TrackMetaData` 이름이 바뀐 빌드에서도 `CopyFieldsAndProperties`가 실제 `metaType` 멤버를 정확히 제외하도록 수정(독립 복제된 메타데이터가 원본으로 덮어씌워지는 회귀 방지).
  - `TrackSelectorReflectionSupport.TrySetArtistInfos`: 다국어 작곡가 사전(`artistInfos`) 조회에 `Dictionary<String,String>` 타입 폴백 추가.
  - `PatchTargetSupport.ResolveTargetMethodInType`: 3단계 개수 일치 폴백에서 깨진 인터롭 메서드의 `GetParameters()` 예외를 격리(`SafeGetParameterCount`).
- **병목·할당 개선**:
  - `BmsChart.TryParse`: 데이터 줄의 마디/채널 번호 중복 파싱을 1회 스캔으로 통합하고, 마디 길이 분수(`ToFraction`)를 줄마다가 아닌 마디당 1회만 계산.
  - `CustomBgmSupport`: 곡 선택 커서 이동 경로(`CustomBgmLoaderPatch.Prefix`)에서 호출당 최대 4회 반복되던 `Path.GetFullPath`를 1회로 통합.
  - `LevelSelectorDisplaySupport`: 곡 선택·난이도 UI 세터 호출마다 할당되던 `new object[] { value }`를 재사용 버퍼(`LevelDisplayArgBuffer`)로 제거.
- **문서 정합성**: `docs/GUIDE_CUSTOM_ALBUM.md`에 남아 있던 모순 문구("아래 표에 없는 키는 읽지 않습니다(경고도 없음)")를 v1.2.1 오타 경고 동작에 맞게 수정, `AGENTS.md`·`docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md` 동기화.
- **검증**: Release 빌드(경고 0·오류 0), 단위 테스트 73건(SaveGuard 공식 AllPerfect 추출 실패 회귀 검증 추가) 통과, `tools/bodycheck`(게임 인터롭 포함·자체 검사) 통과, 실기 기동 `[Health]` 전 기능 정상(공용 훅 6/6·2/2, SaveGuard 1/1, FocusedTrackViewer 4/4, 올 퍼펙트 4/4, 전곡 해금 7/7, BGM 2/2, 자켓 1/1).
- **알려진 한계**: 커스텀 곡 실제 플레이(BMS 주입·SaveGuard 차단 로그)와 노트 연출 프레임 캐시는 실기 미확인.

## [1.2.1] - 2026-11-24
v1.2.0 이후 수정·개선입니다.

- **설정 로그가 사라지던 버그 수정**: `config.txt`는 모드 초기화보다 먼저(Harmony 패치 준비 단계에서) 읽히는데, 그때는 로거가 연결되기 전이라 `[Config]` 로그와 **값 해석 경고가 한 줄도 남지 않았다**(예: `autoplay = 켬`처럼 못 읽는 값을 써도 조용히 기본값으로 동작). 이제 로거 연결 전 메시지를 모아 두었다가 내보내고, 로거·게임 폴더 경로를 `OnEarlyInitializeMelon`에서 먼저 연결한다.
- **설정 오타 감지 (신규)**: `config.txt`에 모르는 키가 있으면 가까운 키를 제안하는 경고를 남긴다(예: `'AllPerfet' … 'AllPerfect' 의 오타인지 확인하세요`). 예전엔 오타 줄이 무시되고 기본값 줄이 따로 추가돼, 켰다고 생각한 기능이 꺼진 채로 돌았다. 예전 버전이 만들던 `EnableNoiseSuppression`은 "더 이상 쓰지 않는 설정" 안내만 한다.
- **병목**: 곡 선택 커서를 움직일 때마다 자켓·BGM·프리뷰 서빙 훅이 하던 파일 수정 시각 조회(`File.GetLastWriteTimeUtc`/`Exists`)를 경로별 2초에 1번으로 줄였다(파일을 고치면 최대 2초 늦게 반영, 디코딩 시작·이미지 읽기 때는 항상 새로 조회).
- **알려진 한계**: 곡 선택 화면 서빙 경로 변경과 커스텀 곡 실제 플레이는 실기 미확인(기동 `[Health]`만 확인).

## 2026-11-24 (2차 감사: 설정 로그 유실 수정 · 설정 오타 감지 · 서빙 경로 파일 조회 스로틀, v1.2.1)
- `CustomConfig`: `LogInfo`/`LogWarning`을 대입 가능한 델리게이트 필드에서 메서드로 바꾸고, 로거가 붙기 전 메시지는 최대 256개까지 모았다가 `AttachLogger`가 내보낸다. `ResolveBaseDirectory` 기본값도 `BaseDirectory`가 비면 `Environment.CurrentDirectory`로 폴백(로거 연결 전 로드 대비).
- `ModEntry.OnEarlyInitializeMelon`(신규): PatchAll 전에 로거·게임 폴더 경로 연결. 실측: 수정 전 로그엔 `[Config]` 0줄, 수정 후 `[Config] autoplay=… / NoteSway=… / NoteSpeedChaos=…` 출력 및 사용자 파일의 `EnableNoiseSuppression` 감지 확인.
- `CustomConfig.FindUnknownKeys`(신규, xUnit): 밑줄·공백·하이픈 제거 소문자 이름의 레벤슈타인 거리 2 이하 키 제안. `RetiredKeys`는 오타로 보지 않음.
- `FileStampSupport`(신규): `GetLastWriteTimeUtcThrottled`(2초 캐시)/`GetLastWriteTimeUtcFresh`(즉시 조회 + 캐시 갱신)/`FileExistsThrottled`. `CustomBgmSupport`의 캐시 적중·실패 캐시·누락 판정과 `CustomJacketSupport`의 캐시 확인에 적용. 디코딩 시작(`StartCustomAudioClipLoad`)과 이미지 읽기 직전에는 Fresh로 조회해, 낡은 값 때문에 방금 만든 캐시 항목을 버리는 일이 없게 했다.
- 테스트: `CustomConfigTests` 2건 추가(총 73건). Release 빌드 경고·오류 0, bodycheck 통과, 기동 `[Health]` 전 기능 정상.

## [1.2.0] - 2026-11-23
v1.0.0 이후 첫 공개 릴리즈입니다(v1.1.0은 릴리즈로 게시하지 않았고, 그 변경분도 모두 포함). 세부 내용은 CHANGELOG.md의 2026-11-23 날짜 항목들을 보세요.

- **기록 보호 (신규)**: `autoplay=true`일 때 **공식 곡** 자동 연주 결과가 기록에 저장되던 경로를 막았다. 오토플레이는 곡 구분 없이 켜지는데 결과 데이터(`ITravelResultData`)에는 오토플레이 여부가 없어 게임이 스스로 거르는지 알 수 없었다. 결과·트랙 추출에 실패하거나 판정 중 예외가 나도 autoplay면 막는다.
- **기록 보호 (v1.1.0분)**: 트래블 모드 재진입 때 커스텀 곡 복제본을 새로 만들지 않고 재사용해, 이전 복제본을 들고 있던 결과 데이터가 공식 Starting Point로 취급되던 경로와 정렬된 목록의 중복 삽입을 막았다.
- **업데이트 내성**: 복제할 트랙/메타데이터 형식(`INNER_TrackData`/`INNER_TrackMetaData`)을 이름으로 못 찾으면 복제 원본 객체의 실제 형식(IL2CPP 구체 클래스일 때만)으로 대체하고 `[HookPatch][resolve]` 경고를 남긴다. Steam 업데이트 대기 판정 정밀화(`TargetBuildID=0` 거짓 경고 제거, `StateFlags` 확인), `artistInfos` 갱신 실패 경고.
- **병목·로그**: 노트 연출 `Time.*`를 프레임당 1회 캐시, 캐시한 `RectTransform` 확인을 관리 비교로, BMS 주입 후보 캐시 키 1회 생성, 곡 선택 커서 이동 경로의 BGM/난이도 경고를 원인별 1회로.
- **도구**: `tools/release.ps1`(릴리즈 — 노트 본문이 아래 날짜 작업 기록까지 섞이던 추출 범위 수정), `tools/bodycheck`(게임 DLL 없이 본체 net6 컴파일 검사, CI).
- **알려진 한계**: 커스텀 곡 실제 플레이(BMS 주입·SaveGuard 차단 로그)와 노트 연출 프레임 캐시는 실기 미확인. 곡 중 BPM 변경·STOP, 표준 롱노트(`#LNOBJ`/`#LNTYPE`)는 미지원.

## 2026-11-23 (5차: release.ps1 네이티브 stderr 오판 수정)
- `tools/release.ps1` `Invoke-Native`: Windows PowerShell 5.1에서 `$ErrorActionPreference='Stop'`이면 `git push`의 정상 진행 출력(stderr "To https://…")이 예외로 던져져, v1.2.0 태그 푸시가 실제로는 성공했는데 실패로 보고되고 로컬 태그가 지워졌다(릴리즈는 수동 `gh release create`로 마무리). 호출 동안 `Continue`로 두고 성공 여부는 종료 코드로만 판단.

## 2026-11-23 (4차: 전체 감사 · 오토플레이 기록 보호 · 복제 형식 폴백, v1.2.0)
- `SaveGuardLogic`: `autoPlayEnabled` 인자와 `BlockOfficialAutoPlay` 판정 추가. 공식 곡 AllPerfect 차단 다음 순서이며, 결과 없음/트랙 추출 실패(커스텀 플레이 아님)에서도 autoplay면 차단. `TrackRecordSaveGuardPatch`는 1회 로그, 판정 예외 시에도 autoplay면 차단.
- `TrackSelectorHookSupport`: `INNER_TrackData`/`INNER_TrackMetaData` 이름 해석 실패 시 복제 원본 객체 형식 폴백(`IsConcreteIl2CppClass`로 인터페이스·추상 래퍼 제외, `[HookPatch][resolve]` 1회 경고).
- 테스트: `SaveGuardLogicTests`에 autoplay 케이스 추가(총 71건 통과). Release 빌드·bodycheck(인터롭 포함) 통과.
- 실기: 게임 기동 `[Health]` 전 기능 정상(공용 훅 6/6·2/2, SaveGuard 1/1, FocusedTrackViewer 4/4, 올 퍼펙트 4/4, 전곡 해금 7/7, BGM 2/2, 자켓 1/1), `Steam BuildID 21205351 — 고정 빌드와 일치`, 모드 오류 0건. 새 폴백 경로는 정상 빌드에선 실행되지 않으며 이름을 일부러 틀린 빌드로는 확인하지 않았다(Dead End 16 — 다음 업데이트 대응 때 확인).
- `tools/release.ps1`: CHANGELOG 버전 항목 본문을 다음 `## ` 제목에서 끊도록(예전엔 `## [`까지 읽어 날짜 작업 기록이 릴리즈 노트에 섞임).
- 문서: `AGENTS.md` 기록 보호 판정 표·범위, `docs/GUIDE_CUSTOM_ALBUM.md`/`REFERENCE_CUSTOM_TRACK_PIPELINE.md`의 autoplay 설명, csproj·MelonInfo·release.ps1 버전 1.2.0.

## [1.1.0] - 2026-11-23 (미게시 — 1.2.0에 포함)
v1.0.0 이후 변경 모음입니다. 세부 내용은 아래 2026-11-23 항목들을 보세요.

- **기록 보호 강화**: 트래블 모드를 나갔다 다시 들어와도 커스텀 곡 복제본을 새로 만들지 않고 재사용한다. 예전엔 재진입 때마다 복제본을 새로 만들어, 이전 복제본을 들고 있던 결과 데이터가 공식 Starting Point로 취급돼 기록이 섞일 수 있었다. 정렬된 목록에서 커스텀 곡이 중복으로 들어가던 경로도 막았다.
- **업데이트 감지 정밀화**: Steam 업데이트 대기 판정이 `TargetBuildID=0`을 "대기 없음"으로 보고(거짓 경고 제거) `StateFlags`의 업데이트 필요 비트도 본다.
- **로그 폭주 억제**: 커스텀 음원을 못 쓰는 곡(파일 없음/디코딩 실패)에서 곡 선택 커서를 움직일 때마다 찍히던 `[CustomBgm]` 경고를 원인별 1회로 줄였다. 난이도 표시 세터 실패 경고도 타입별 1회.
- **병목**: 노트 연출(흔들림·속도 카오스)을 켰을 때 매 프레임·매 노트마다 하던 Unity `== null`(IL2CPP 호출) 캐시 확인을 관리 비교로 바꿨다. BMS 주입의 후보 캐시 키 생성도 목록당 1회로.
- **빌드·배포 도구**:
  - `tools/bodycheck`(신규): 게임 DLL 없이 모드 본체를 net6.0으로 컴파일해 .NET 7+ API(Dead End 17)·모드 내부 오타를 잡는다. GitHub Actions에서 단위 테스트 뒤에 실행(자체 검사 포함).
  - `tools/release.ps1`(신규): 버전 3곳 일치 확인 → Release 빌드(배포 복사 생략) → 단위 테스트 → 본체 검사(게임 인터롭 포함) → `dist/STARGAZER-custom-chart-v<버전>.zip` → `-Publish` 시 태그·GitHub 릴리즈.
  - csproj `<Version>`(릴리즈 기준), `-p:SkipDeploy=true`(Mods 폴더 복사 생략) 추가.
- **병목 (3차)**: 노트 연출이 노트마다 읽던 `Time.frameCount`/`Time.time`(IL2CPP 호출)을 프레임당 1회(`OnUpdate`)로 줄였다.
- **업데이트 내성 (3차)**: 다국어 작곡가 표시(`artistInfos`)를 갱신하지 못하면 빈 `catch`로 조용히 넘어가던 것을 원인별 1회 경고로 남긴다.
- **알려진 한계**: 커스텀 곡 실제 플레이(BMS 주입·SaveGuard 차단 로그)는 이번 변경분에서도 실기 미확인. 곡 중 BPM 변경·STOP, 표준 롱노트(`#LNOBJ`/`#LNTYPE`)는 미지원.

## 2026-11-23 (3차: 노트 연출 프레임 값 캐시 · artistInfos 실패 경고)
- `NoteMotionSupport`: `Time.frameCount`/`Time.time`을 `ModEntry.OnUpdate`에서 프레임당 1회 캐시(`CacheNoteMotionFrame`). 노트마다 Prefix·Postfix에서 두 번씩 하던 IL2CPP 호출 제거. 연출이 꺼져 있으면 `OnUpdate`는 즉시 반환. 실기 미확인(클라우드엔 게임 DLL이 없어 본체 빌드 불가, CI의 bodycheck로 net6 컴파일만 확인).
- `TrySetArtistInfos`: `artistInfos`/`set_Item`을 못 찾거나 예외가 나면 `[TrackSelector.Set]` 경고를 원인별 1회(예전엔 빈 `catch`).

## 2026-11-23 (2차: 릴리즈 도구 · 본체 컴파일 검사 · 로그/핫패스 정리)
- `tools/bodycheck`, `tools/release.ps1`, csproj `<Version>`/`SkipDeploy` 추가, CI에 본체 검사 단계.
- `CustomBgmLoaderPatch`: 커스텀 음원을 못 쓸 때의 경고를 앨범·역할(본 음원/프리뷰)·원인(경로 없음/파일 없음/이전 디코딩 실패)별 1회로.
- `NoteMotionSupport`: 캐시한 `RectTransform` 확인을 `is null`로(매 프레임·매 노트 `op_Equality` 제거). 새 노트에서 처음 얻을 때만 Unity 비교로 파괴 객체를 거르고 null로 정규화.

## 2026-11-23 (복제본 재사용으로 기록 보호 강화 · Steam 업데이트 대기 감지 정밀화 · 전체 감사)
- **버그 가능성 제거 (기록 보호)**:
  - `TrackSelector.Set`이 트래블 모드 재진입마다 새 목록으로 불릴 때 등록표를 비우고 재복제하던 동작을 없앴다. 앨범마다 복제본을 1회만 만들어 `InjectedCloneByAlbum`으로 재사용하고, 목록에 이미 든 복제본(정렬된 목록 중간 포함)은 다시 넣지 않는다(`CustomTrackInjectionLogic`, 신규 순수 로직). 이전 복제본이 식별을 잃어 결과 저장 시 공식 Starting Point로 판정될 수 있던 경로와 중복 삽입 경로를 막는다.
  - 복제 원본 후보에서 이미 주입한 복제본(같은 TrackID)을 제외, 포인터 등록에 실패한 복제본은 목록에 넣지 않음.
- **업데이트 내성**:
  - `GameVersionLogic.IsUpdatePending`(신규): `TargetBuildID`가 `0`/빈 값이면 "대기 없음"으로 보고(거짓 경고 방지), ACF `StateFlags`의 UpdateRequired(2) 비트도 대기로 감지. `HookHealth.CheckSteamBuild`가 사용.
- **병목·로그**:
  - `TrySetValueByNameCandidates`: 후보가 여럿일 때 호출마다 만들던 `string.Join` 캐시 키를 `ConditionalWeakTable`로 목록 인스턴스당 1회로(BMS 주입 노트 루프의 NoteProperty 폴백 경로 등).
  - 트랙 메타데이터 덮어쓰기 후보 배열 정적화.
  - 난이도 표시 세터 실패 경고(곡 선택 커서 이동마다 호출)를 타입별 1회로 억제.
- **정리**: 미사용 `IsStartingPointTrack` 제거(TrackID 읽기는 `GetTrackIdText`만 유지), 관련 주석 갱신.
- **테스트**: `CustomTrackInjectionLogicTests` 4건, `IsUpdatePending` 8케이스 추가(총 70건 통과).
- **실기 검증**: Release 빌드(경고 0, 오류 0) → 게임 기동 `[Health]` 전 기능 정상(공용 훅 6/6·2/2, SaveGuard 1/1, FocusedTrackViewer 4/4, 올 퍼펙트 4/4, 전곡 해금 7/7, BGM 2/2, 자켓 1/1), 업데이트 대기 거짓 경고 없음. **곡 선택 화면 진입 처음 실측**: 첫 진입 `[TrackSelector.Set] … 적용=3/3 (재사용 0) 현재 트랙 수: 90`(복제 원본 정확 일치 — 접두 폴백 경고 없음), 모드 선택으로 나갔다 재진입 시 `적용=3/3 (재사용 3) 현재 트랙 수: 90`(중복 없음), 재사용 복제본에 커스텀 자켓 서빙(`[CustomJacket] Serving …`). 모드 경고/오류 0건. **커스텀 곡 실제 플레이(BMS 주입·SaveGuard 차단 로그)는 이번에도 미확인**.
- **문서**: `AGENTS.md`에 복제본 재사용 Rationale, Dead End 18, 람다 해석의 다른 소유 폴백(`anyOwner`) 실제 동작, BGM 첫 로드 실패 한계, Steam 대기 판정 갱신. `docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md` 동기화.

## 2026-11-22 (복제 원본 선택 정확화 · BMS 헤더 메타데이터 폴백 · 텍스트 파일 상한 · 주입 시간 측정)
- **버그 가능성 제거**:
  - `CloneSourceSelection`(신규, 순수 로직): 복제 원본 선택 시 ID 정확 일치(`startingpoint`)를 우선하고 접두 일치는 폴백으로만 쓴다. "Starting Point (yomoha Jazz Arrange)"가 목록에서 원곡보다 앞에 와도 원곡이 복제된다. 정확 일치가 없어 폴백하면 `[TrackSelector.Set]` 경고를 1회 남긴다.
- **기능 개선**:
  - `BmsChart.ReadHeaderMetadata` + `CustomAlbum`: `info.txt`가 없거나 제목/아티스트가 비어 있으면 BMS 헤더의 `#TITLE` / `#ARTIST`를 필드별로 폴백한다(우선순위 info.txt → BMS 헤더 → 폴더 이름/기본값). `#SUBTITLE` 등 접두 변형은 무시한다.
- **병목·안전**:
  - `SafeTextReader.MaxTextFileBytes`(16MB): 상한을 넘는 `.txt`/`.bms`는 읽지 않는다(엉뚱한 대용량 파일을 통째로 올려 시작이 느려지는 것 방지). `CustomAlbum`은 `[Album]` 경고로 알린다.
  - `[BmsInject] 완료` 로그에 `elapsed=Nms` 추가: 노트 수천 개를 리플렉션으로 만드는 구간의 시간을 바로 볼 수 있다.
  - `TrackSelectorCloningSupport`: 앨범마다 반복되던 복제 성공 로그 3종을 `LogOnce`로 줄여 앨범이 많을 때 로그 폭주를 막는다(실패 경고는 그대로).
- **테스트**: `CloneSourceSelectionTests` 5건, `BmsHeaderAndLimitsTests` 9건 추가(총 58건 통과).
- **실기 검증**: Release 빌드(경고 0, 오류 0) 후 게임 기동 → `[Health]` 전 기능 정상(공용 훅 6/6·2/2, SaveGuard 1/1, FocusedTrackViewer 4/4, 올 퍼펙트 4/4, 전곡 해금 7/7, BGM 2/2, 자켓 1/1), `[HookPatch][resolve]`·`[table]`·`[CRITICAL]` 0건. **곡 선택 화면 진입(`TrackSelector.Set` 복제 원본 선택)과 커스텀 곡 플레이(`elapsed=` 로그, 헤더 폴백)는 이번에도 미확인** — 다음 실기 때 확인할 것.
- **미적용(의도적)**: 일반적인 대체 이름(`Bind`/`Setup`/`Initialize`)에 타입 힌트를 강제하는 일은 인게임 검증 없이 훅을 깨뜨릴 위험이 커서 보류(해석 시 `[HookPatch][resolve]` 경고로 드러남). `#LNOBJ`/`#LNTYPE` 표준 롱노트와 공식 곡 자동 연주 저장 여부는 실기 확인이 필요해 보류.

## 2026-11-20 (2차: [Health][CRITICAL] 누락 버그 수정 · 게임 루트 경로 통일 · SaveGuard 예외 방어 · 빈 BMS 처리)
- **버그 수정 & 안전성 강화**:
  - `HookHealth.LogSummary`: 수집만 되고 출력이 빠져 있던 `criticalProblems`를 `[Health][CRITICAL]` `MelonLogger.Error`로 실제 출력하도록 수정.
  - `CustomConfig` / `CustomAlbumRegistry` / `ModEntry`: MelonLoader 0.7(net6)에서 빈 문자열인 `AppDomain.CurrentDomain.BaseDirectory` 대신 `HookHealth.ResolveGameDirectory()`를 공유하도록 통일(`hwa/`, `savecustomkey/config.txt`, `.game-fingerprint` 모두 절대 게임 루트 기준).
  - `TrackRecordSaveGuardPatch`: `Prefix` 예외 발생 시 커스텀 곡 플레이 중(`IsCustomChartPlayActive && CurrentPlayAlbum is not null`)이면 fail-open(`true`) 대신 fail-closed(`false`)로 공식 Starting Point 기록 보호.
  - `BmsChart`: 노트가 없는 빈/헤더 전용 `.bms`가 빈 0번 마디 1개를 만들어 0노트 차트를 주입하던 엣지 케이스 수정(`Measures` 비움) 및 박자 분수 계산 시 `long` 중간 연산으로 오버플로 방지.
- **테스트 보강**:
  - `BmsChartTests`: 빈/헤더 전용 BMS 회귀 테스트 1건 추가(총 44건 통과).

## 2026-11-20 (기록 보호 내성 강화 · 타입 개명 폴백 · 결과 화면 범위 감사)
- **기록 보호(SaveGuard) 강화**:
  - `SaveGuardLogic`: `BlockDefensiveTrackMismatch` 추가 — `PlayTrack`은 추출됐지만 포인터 매핑으로 커스텀 트랙이 식별되지 않는데 `PlayerBase.Play` 시점엔 커스텀 플레이였다면 저장을 차단(업데이트로 결과 트랙이 복사·래핑돼 포인터가 달라지는 경우 공식 Starting Point 기록 오염 방지). 이전엔 이 경우 저장을 허용했다.
  - `TrackRecordSaveGuardPatch`: `.WithTypeScanFallback()` 적용 — 저장 모듈 클래스 이름이 통째로 바뀌어도 게임 전체에서 `SaveTrackRecord(ITravelResultData)`(대체 이름 포함) 구체 메서드가 유일하면 연결.
- **업데이트 내성 (해석 4단계)**:
  - `PatchSpec.WithTypeScanFallback()` / `PatchTargetSupport.ResolveTargetMethodByTypeScan`: 옵트인 타입 개명 폴백. 파라미터 타입명 정확 일치 + 유일성 조건, 모호하면 후보 목록과 함께 경고만 남기고 걸지 않음.
  - `PatchTargetSupport.IsConcreteIl2CppClass`: Il2CppInterop이 IL2CPP 인터페이스를 일반 클래스로 생성하는 문제를 `Il2CppClassPointerStore<T>.NativeClassPtr` + `il2cpp_class_is_interface/_is_abstract`로 판정.
  - `GetGameTypeIndex`로 짧은 이름 색인 재구축 로직을 공용화.
- **실기 검증**: 대상 타입명을 일부러 틀린 임시 빌드에서 폴백이 `ITrackRecordModule`(인터페이스 클래스)을 거르고 `INNER_TrackRecordModule.SaveTrackRecord`에 유일 연결됨을 확인 → 원복 빌드에서 `[Health]` 전 기능 정상, 대체 해석 경고 없음.
- **테스트**: `FindUniqueMethodAcrossTypes` 3건, 트랙 불일치 차단 1건 추가(총 43건 통과).
- **문서**: `AGENTS.md`에 해석 4단계, 트랙 불일치 차단, SaveGuard 범위 밖(볼트 보상·통계·도전과제) 정리, Dead End 15(IL2CPP 인터페이스 판정)·16(폴백은 실기 변조 빌드로 검증) 추가. `docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md`의 "확인 필요" 항목을 덤프 대조 결과로 갱신.

## 2026-11-19 (3차: 올 퍼펙트 회귀 복구 · 게임 버전 감지 정밀화 · 핵심 기능 에스컬레이션)
- **버그 수정 (실기 검증으로 발견)**:
  - `JudgeAllPerfectPatch`: 2차 리팩터에서 `JudgementExtension.FromTimeDiffernce`/`TryJudgeHead` 탐색을 `BindingFlags.Static` 전용으로 좁혀, 실제로는 **인스턴스 메서드**인 두 훅이 조용히 빠져 있었음(`[Health] 올 퍼펙트 판정: 일부 (2/4)`). `JudgementExtensionMethodFlags`(`Instance | Static`)로 복구 → 4/4 확인.
  - `HookHealth`: MelonLoader 0.7.3(net6)에서 `AppDomain.BaseDirectory`가 빈 문자열이라 메타데이터·ACF 경로 해석이 예외로 실패하던 문제를 `ResolveGameDirectory`(`MelonEnvironment.GameRootDirectory` 우선)로 수정.
- **업데이트 내성 강화**:
  - `GameVersionLogic`(신규, 순수 로직): 지문 v2(`GameAssembly.dll` + `global-metadata.dat`), v1/`meta=none` 하위 호환 비교, ACF 키 파싱, 고정 빌드(`21205351`) 판정, 자동 업데이트 차단 여부 판정.
  - `HookHealth.CheckSteamBuild`: Steam `buildid`가 고정 빌드와 다르거나 `TargetBuildID` 업데이트 대기 중이거나 `AutoUpdateBehavior≠1`(읽기 전용 아님)이면 경고. 바뀐 바이너리 파일 이름도 함께 표시.
  - `HookHealth.CriticalFeatures`: 기록 보호(SaveGuard)가 실패/일부이거나 시작 완료 후에도 보고되지 않으면(PatchAll 중단 의심) `[Health][CRITICAL]` Error로 별도 경고.
  - `ValidateInvocationHookTable` + `PatchResolutionLogic.FindDispatchTableMismatches`: `InvocationPatchSpecs` ↔ `HookKind` 매핑 ↔ Prefix/Postfix 단계 ↔ 포커스 로그 목록의 어긋남을 시작 시 `[HookPatch][table]` Error로 드러냄.
- **테스트**: `GameVersionLogicTests` 8건, 디스패처 표 검사 2건, 인스턴스 판정 메서드 해석 회귀 테스트 1건 추가(총 39건 통과).
- **문서**: `AGENTS.md`에 ACF 실측(`AutoUpdateBehavior=0`, 읽기 전용 아님 — 고정 미적용), MelonLoader `v0.7.3` 실측, Dead End 13/14, 실기 스모크 테스트 절차, 트러블슈팅 맵 추가. `README.md`·`docs/GUIDE_CUSTOM_ALBUM.md`·`docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md`·`docs/REFERENCE_ALL_PERFECT.md` 동기화.

## 2026-11-19 (2차: 수정 기록·업데이트 내성 감사, 리팩토링 및 인수인계 강화)
- **업데이트 내성 감사 & 버그 예방**:
  - `TrackSelectorCloningSupport.GetCopyMemberSet`: `skipMetaDataMembers` 판정에 이름(`metadata`)뿐 아니라 `INNER_TrackMetaData` 타입 일치도 포함해, `_metaData` 이름이 변경돼도 복제 시 새 메타데이터가 원본으로 덮어씌워지는 회귀를 방지.
  - `CustomJacketSupport`: `CustomJacketFailedCache`(파일 수정 시각 기준)를 추가해 손상된 자켓 이미지로 인한 반복 디스크 읽기·텍스처 할당·경고 스팸을 차단(파일 교체 시 자동 재시도).
  - `HookInvocationSupport.TryEnablePlayerBaseAutoPlay`: `AutoPlay`/`autoPlay` 대체 멤버명 추가 및 미발견 시 `LogOnce` 경고 출력.
  - `TrackUnlockAllPatch`: `UnlockAll=false`일 때 1회 로그(`_disabledLogged`)를 남겨 `JudgeAllPerfectPatch`·`NoteMotionPatches`와 동작 일관화.
- **리팩토링 & 테스트 보강**:
  - `HookNoteProbes.BmsInject`: `GetOrBuildNoteMeta`/`GetOrBuildNotePropertyMeta`의 중복 유일 쓰기 멤버 탐색을 `TryFindUniqueWritableMember` 헬퍼로 통합, `ResolveLaneUidsInOrder`에 `id`/`Id` 폴백 이름 추가.
  - `PatchResolutionLogicTests`: 모호한 외부 람다(`null` 반환 → Dual-Wrapper 위임) 및 `PickBestBySignature`/`ScoreSignature` 정확·부분 일치 테스트 2건 추가(총 28건 통과).
- **인수인계 문서 강화**:
  - `AGENTS.md`: `InjectedCustomTrackAlbums` 시그니처 최신화 및 "빠른 트러블슈팅 인수인계 맵(증상 → 로그 태그 → 파일)" 추가.
  - `docs/TRACK_METADATA_REFERENCE.md`, `docs/CAST_AND_WRAPPER_CODE_REFERENCE.md`: `TrackRef` 튜플 타입 및 `ReflectionSupport.Instantiation.cs` 분할 위치 반영.

## 2026-11-19 (업데이트 내성 격리 · 위치 기반 바인딩 · 문서 정합성 강화)
- **업데이트 내성 & 패치 격리 강화**:
  - `JudgeAllPerfectPatch`: `Initialize()`의 대상 타입 해석을 컴파일 타임 `typeof`에서 `ResolveGameType`으로 전환하고 4개 패치를 개별 `try/catch`로 격리. `PatchResolutionLogic.ResolveNestedType`(유일성 조건) 및 `ResolveMethodByShortSignature`(짧은 타입명·`ref` 여부 검증) 적용. 4개 훅 핸들러를 이름 기반에서 Harmony 위치 기반 바인딩(`__0`, `__2`)으로 전환해 파라미터 이름 변경·메타데이터 스트립 내성 확보.
  - `TrackUnlockAllPatch`: `Initialize()` 대상 타입 및 `ELockType` 해석을 `ResolveGameType`으로 전환하고 7개 패치를 개별 `try/catch`로 격리.
  - `PatchTargetSupport`: 지연 로드 어셈블리가 추가되면 `_shortTypeNameIndex`를 자동 재구축하도록 `_shortTypeNameIndexAssemblyCount` 추적 추가.
  - `HookNoteProbes.BmsInject`: `Note.property` 및 `NoteProperty.linked` 이름 변경 시 타입/`None·StartPoint·EndPoint` enum 일치 유일 멤버 폴백 추가.
  - `FocusedTrackViewerProbe`: 타입 미발견 시에도 `HookHealth.Report(..., 0, 4, "타입 미발견")`을 기록해 `[Health]` 요약 누락 방지.
  - `NoteMotionPatches`: `StargazerNote`/`StargazerLongNote.Behaviour`에 대체 메서드명(`UpdateBehaviour`, `OnBehaviour`) 추가.
- **단위 테스트 보강**:
  - `PatchResolutionLogicTests`: `ResolveNestedType` 유일성/모호성, `ResolveMethodByShortSignature` 대체 이름·`ref` 구분·이름 조각 폴백 테스트 3건 추가(총 26건 통과).
- **문서 정합성 강화**:
  - `docs/README.md`, `docs/REFERENCE_BMS_CONVERSION.md`: `docs/archive/` 이관 후 깨졌던 워크로그 링크 일괄 수정, BMS 채널 02 지원 반영 및 제거된 중복 노트 억제 섹션 정리.
  - `docs/GUIDE_CUSTOM_ALBUM.md`, `docs/REFERENCE_ALL_PERFECT.md`: `AllPerfect` 기본값(`false`), `AllPerfectCustomOnly`, `BgmCacheMaxEntries`, 디버그 로그 키, 난이도별 `.bms`, 핫리로드 및 위치 기반 바인딩 반영.
  - `docs/REFERENCE_CUSTOM_TRACK_PIPELINE.md`, `README.md`, `AGENTS.md`, `BmsChart.cs`: 최신 구현(래퍼 참조 보관, `STARGAZER custom chart.Tests/`, 삭제된 `scripts/build_mod.bat` 제거, BMS 채널 02 주석) 동기화.

## 2026-11-18 (2차: BGM 캐시/메모리 누수 수정 · BMS 02 채널 지원 · 테스트 보강 · 파일 분할)
- **BGM / 자켓 캐시 및 메모리 관리**:
  - `CustomBgmSupport`: 핫리로드·LRU 퇴거 시 `UnityEngine.Object.Destroy(clip)` 및 `DownloadHandlerAudioClip.Dispose()` 즉시 호출.
  - `CustomBgmFailedCache`: 로드 실패 시 수정 시각 기준 실패 캐시를 기록해 커서 이동마다 재시도/에러 로그 반복 방지.
  - `BgmCacheMaxEntries`(기본 `24`, `0` = 무제한): `config.txt`에 LRU 캐시 상한 추가.
  - `LoadCustomAudioClipCoroutine` `finally`에서 미완료 `PendingCustomBgmCallbacks` 정리 보장 및 메인 스레드 전용 주석 명시.
  - `CustomJacketSupport`: 핫리로드 시 이전 `Sprite`/`Texture2D` 파괴.
- **BMS 마디 길이 변경(채널 02) 지원**:
  - `BmsChart`: `#mmm02:<비율>` 파싱(`LengthRatio`) 및 마디 내 노트 박자 비율 스케일링 적용.
  - `HookNoteProbes.BmsInject`: 비-4/4 마디에 대해 `Area.length`(`BeatInfo`) 비율 생성 및 적용.
- **테스트 보강 · 코드/문서 정리**:
  - `PatchResolutionLogic`·`SaveGuardLogic` 순수 로직 분리 및 xUnit 단위 테스트 9건 + BMS 02 채널 테스트 1건 추가(총 23건 통과).
  - `ReflectionSupport.Instantiation.cs` · `HookNoteProbes.BmsInject.Meta.cs` 분할로 대형 파일 정리.
  - `TrackRecordSaveGuardPatch` 공식 AllPerfect 차단 로그 `LogOnce` 적용, `decompiled/Directory.Build.props` 추가.

## 2026-11-18 (감사 개선 · 안전성 강화 · 난이도별 BMS · xUnit 테스트)
- **동작 · 안전**:
  - `AllPerfect` 기본값을 `false`로 변경하고 `AllPerfectCustomOnly`(기본 `true`) 추가. 커스텀 곡 전용이 꺼진 상태(`AllPerfectCustomOnly=false`)로 공식 곡을 플레이할 때는 `TrackRecordSaveGuardPatch`가 공식 기록 저장도 차단하도록 보강.
  - `HookNoteProbes.BmsInject`: 새 `Area` 목록을 임시 리스트에 모두 조립한 뒤 `builtAreas.Count > 0`일 때만 `Areas.Clear()` + 교체를 수행해, 실패 시 원본 차트가 보존되도록 수정.
  - `TrackSelectorCollectionSupport`: `InjectedCustomTrackAlbums`가 `IntPtr`뿐 아니라 관리 래퍼 참조(`TrackRef`)도 함께 보관해 네이티브 객체 수명 보장.
  - `BmsChart`: 사용되지 않던 `enableNoiseSuppression` 죽은 코드 제거(캐시 키 일관성 확보).
  - `ModEntry` / `CustomBgmSupport` / `TrackSelectorHookSupport`: 비-플레이 씬 로드 및 곡 선택 진입 시 `ResetPlaySessionState()`로 `CurrentPlayAlbum` 등 플레이 세션 정적 상태 초기화.
- **기능 개선**:
  - `CustomAlbum`: 난이도별 `.bms` 파일(`cosmic.bms`, `stellar.bms`, `void.bms`, `*_cosmic.bms` 등) 매칭 및 `GetBmsPath(levelKey)` 지원.
  - `BmsChart`: 미지원 채널(02 마디 길이, 03/08 BPM 변경, 09 STOP) 및 공백 없는 `#BPM140` 헤더 감지 시 경고 기록.
  - `CustomAlbum`: 파일 목록 정렬, 다중 `.bms`/`.txt`/이미지 경고, `readme.txt` 및 배경 이미지(`bg.png` 등) 폴백 제외.
  - `CustomBgmSupport` / `CustomJacketSupport`: 프리뷰 전용 음원만 선로딩하고 본 음원은 지연 로딩, 파일 수정 시각(`LastWriteTimeUtc`) 기반 핫리로드 지원.
- **코드 · 빌드 · 테스트 · 문서**:
  - `GameTypeEnumeratorMod` → `StargazerCustomChartMod`, Harmony ID → `com.hwayoungwang.stargazer.customchart`, `AssemblyInfo.cs` 작성자/게임 정보(`Starlike` / `Sixtar Gate STARGAZER`) 정리.
  - `CustomConfig` 기본값 단일화(`Entries` 기준) 및 훅 로그 플래그 4종(`VerboseInvocationLogging` 등)을 `config.txt`로 이동.
  - `ReflectionSupport` / `HookNoteProbes.BmsInject` / `TrackSelectorCloningSupport` 빈 `catch` 블록에 `LogOnce` 경고 추가.
  - `build.bat` 통합(`scripts/build_mod.bat` 제거, `pause` 제거, `dotnet build` 우선), `.csproj` 배포 복사 `ContinueOnError="WarnAndContinue"` 적용.
  - `STARGAZER custom chart.Tests` (xUnit, `net8.0`) 및 `.github/workflows/test.yml` 추가 (13개 단위 테스트 통과).
  - 작업 일지(`TODAY_WORK_*`, `WORKLOG_*`)를 `docs/archive/`로 이동, `AGENTS.md` 이력을 `CHANGELOG.md`로 분리.

## 2026-11-18 (업데이트 내성 전방위 보강 · 문서 동기화 · MSB3270 경고 제거)
- `UpdateCustomChartPlayState`/`LevelSelectorDisplaySupport`/`CloneTrackData` 타입 기반 폴백 통일, `TryGetMemberByType` 컬렉션 원소 폴백 추가, `CustomBgmLoaderPatch` 논리 이름 기반 프리뷰 분기, `FocusedTrackViewerProbe` 역할별 재시도 추적, `TrackUnlockAllPatch` 반환 타입 검증 및 enum getter 폴백.
- `.csproj` `$(GamePath)` 일원화 및 `MSB3270` 경고 제거, `README.md`·`docs/` 5종 문서 최신화.

## 2026-11-16 (HookHealth · 게임 업데이트 감지 · 철자 변형 대응)
- `HookHealth.cs` 추가: `[Health]` 훅 상태 요약 및 `GameAssembly.dll` 지문 비교를 통한 게임 업데이트 감지.

## 2026-11-15 (훅 단계 분리 · 설정 기반 무패치 · 서빙 경로 경량화 · 죽은 코드 정리)
- 공용 디스패처 `Prefix`/`Postfix` 분리(`InvocationPatches.cs`), `AllPerfect=false` 무패치, BGM/자켓 서빙 로그 1회 제한, 16개 미사용 파일 정리.
- 실기 기동 확인: 공용 훅 8개(Prefix 2 + Postfix 6), FocusedTrackViewer 4/4, JudgePatch 4/4, UnlockAll 7/7, 3개 앨범 `TrackSelector.Set` 주입 성공.

## 2026-11-14 (전체 감사 / 성능 / 내성 리팩토링)
- 리플렉션/생성/콜백 캐싱, BMS/앨범 파싱 최적화, 람다 3단계 해석 및 이중래퍼(`onCompleted`) 도입.
