# STARGAZER — 시도했다가 실패한 것들 (Dead Ends)

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

---

## 시도했다가 실패한 것들 (Dead Ends / Failed Attempts)

새로운 기능을 추가하거나 리팩토링할 때 아래 방식들을 재시도하여 시간을 낭비하지 마십시오.

1. **`TrackID.StartsWith("startingpoint")` 식별 시도 (실패)**
   - 원인: 공식 `"Starting Point"` 및 `"Starting Point (yomoha Jazz Arrange)"`까지 커스텀으로 판정되어 공식 곡이 망가짐.
   - 규칙: 반드시 `IntPtr` 네이티브 포인터 비교를 통해서만 커스텀 곡을 식별할 것.
2. **`INNER_TrackMetaData.levelString` 메타데이터 값 변조 (실패)**
   - 원인: 2026-08-08 검증 결과, 해당 문자열은 단순 UI 표시용이 아니라 내부 패턴 에셋 로더의 키로 사용됨. 값을 변경하면 인게임 진입 시 무한 로딩 발생.
   - 규칙: 데이터 필드는 건드리지 말고, 화면별 Text 컴포넌트(`LevelItem`, `LevelUnit`, `TextProvider`)의 UI 세터만 Postfix에서 덮어쓸 것.
3. **`LevelSelector.Refresh` 후킹 (실패)**
   - 원인: 프레임 단위 또는 매우 잦은 주기로 호출되며, 패치 시 `LevelSelector::Refresh`에서 초당 수십 회 `NullReferenceException` 폭타 발생.
   - 규칙: 재적용이 필요한 경우 `FetchTrackRecord` 또는 `FetchJacektImage` Postfix를 활용할 것.
4. **`LevelSelector.SetTrack` 후킹 (실패, 2026-11-15 훅·핸들러 제거)**
   - 원인: 시그니처 상 존재하지만 인게임 런타임에서 실제로 트리거되지 않음.
   - 규칙: `FocusedTrackViewer.currentTrack` 상태를 조회하여 현재 선택 트랙 판정을 재사용할 것.
5. **`SelectionItem<T>.selectedValue` 리플렉션 읽기 (실패)**
   - 원인: 제네릭 내부 포인터 정수가 반환되어 enum 파싱 불가능.
   - 규칙: `LevelItem`의 GameObject 이름(`Cosmic`, `Stellar`, `Void`)을 키로 매핑할 것.
6. **람다 퍼지 매칭을 `b__` 또는 `Load` 포함으로 넓히기 (위험, 2026-11-14 제거)**
   - 원인: 이름이 바뀌면 `INNER_PatternLoader.Load(TravelArgs)`(파라미터 1개)까지 후보에 들어오고, 시그니처 불일치 시 "개수만 맞는 첫 후보" 폴백으로 Load가 람다 자리에 이중 후킹될 수 있었음. 같은 이름 `_Load_b__5_0`이 `INNER_TableLoader.__c`에도 실재함.
   - 규칙: 람다 대체 해석은 소유 메서드 이름 + 파라미터 타입명 정확 일치 + 유일성 조건으로만. 모호하면 걸지 말고 2차 경로에 맡길 것.
7. **IL2CPP 제네릭 델리게이트 `Action<T>.Invoke` 패치 (병목, 2026-11-14 제거)**
   - 원인: 참조 타입 인스턴스화의 네이티브 구현이 공유되어, `Action<List<ITrackData>>.Invoke` 하나를 패치하면 게임 전체의 `Action<참조형>` 호출(오디오/스프라이트/패턴 콜백 등)에 Harmony 트램펄린이 붙음. 실제로 LoadPreviewClip 콜백에서 오발동이 관측됐고, 하는 일은 "트랙 N개 로드" 로그 1줄뿐이었음.
   - 규칙: 공유 제네릭 메서드(델리게이트 Invoke, `List<T>` 메서드 등)는 패치하지 말 것. 필요한 값은 그 값을 받는 구체 메서드(예: `TrackSelector.Set`)에서 얻을 것.
8. **IL2CPP 관리 래퍼 객체를 `ReferenceEquals`로 비교 (실패)**
   - 원인: Harmony 인자/델리게이트 인자로 넘어오는 래퍼는 호출마다 새 객체일 수 있어 같은 네이티브 객체여도 참조가 다름 → 1차 훅과 2차 래퍼의 중복 주입 가드가 무력화될 수 있었음.
   - 규칙: 동일성은 항상 `Il2CppObjectBase.Pointer`(`TryGetIl2CppPointer`)로 비교할 것.
9. **타입의 "모든 선언 메서드" 일괄 후킹 (위험)**
   - 원인: `FocusedTrackViewer`처럼 getter/setter만 빼고 전부 걸면, 업데이트로 `Update`/`LateUpdate`가 생기는 순간 매 프레임 리플렉션 열거가 돈다.
   - 규칙: 필요한 메서드 이름을 화이트리스트로 명시할 것.
10. **로그 전용 고빈도 훅 (병목)**
    - `SoundPlayer.PlaySFX`(4개 오버로드, 노트 타격음마다 호출)·`TrackSelectLogic.*`·`TrackSelector.OpenStandby/ChangeTrackCursor`는 핸들러 없이 로그만 남기던 훅이라 제거함. Il2Cpp Harmony 훅은 아무것도 안 해도 호출당 트램펄린 + `object[]` 박싱 비용이 있음.
11. **공용 훅에 Prefix+Postfix 동시 부착 (낭비, 2026-11-15 제거)**
    - 원인: 한쪽 핸들러만 있는 대상에도 빈 반대쪽이 붙어 호출마다 디스패치·박싱이 2회 돌았음.
    - 규칙: 새 공용 훅은 `InvocationPatchSpecs`에 `.InPhase(HookPhase.Prefix|Postfix)`로 필요한 쪽만 등록하고, 해당 `HookKind` 분기를 `HookPrefix` 또는 `HookPostfix` 한쪽에만 둘 것.

12. **`TargetMethods()`가 빈 목록 반환 (치명적)**
    - 원인: Harmony가 어트리뷰트에서 대상을 찾다 "Undefined target method"로 던져 PatchAll이 중단, 이후 훅 전부 미적용.
    - 규칙: 항상 `Prepare()`에서 `PrepareTargets`로 해석하고 못 찾으면 `false`.
13. **`AccessTools.Method` → `BindingFlags.Static` 전용 탐색으로 교체 (회귀, 2026-11-19 복구)**
    - 원인: `AccessTools.Method`는 정적/인스턴스를 가리지 않는데, 위치 바인딩 리팩터에서 `ResolveMethodByShortSignature(..., Static)`로 바꾸며 인스턴스 메서드인 `JudgementExtension.FromTimeDiffernce`/`TryJudgeHead`가 조용히 빠짐(`[Health] 올 퍼펙트 판정: 일부 (2/4)`). 단위 테스트는 가짜 타입만 봐서 못 잡았고 실기 로그로 발견.
    - 규칙: 리플렉션 탐색을 바꿀 때는 `il2cpp_dump/dump.cs`에서 대상의 static 여부를 확인하고, 모르면 `Instance | Static`을 함께 넘길 것. 리팩터 후엔 반드시 게임을 한 번 띄워 `[Health]` 요약이 전부 `정상`인지 볼 것.
14. **`AppDomain.CurrentDomain.BaseDirectory`로 게임 폴더 계산 (MelonLoader 0.7에서 빈 문자열)**
    - 원인: 빈 문자열이라 `Path.Combine("", …)`은 작업 디렉터리 기준 상대 경로로 우연히 동작하지만 `Directory.GetParent`/`GetDirectories("")`는 `ArgumentException`.
    - 규칙: `HookHealth.ResolveGameDirectory` 순서(`MelonEnvironment.GameRootDirectory` 우선)를 쓸 것. (`CustomAlbumRegistry.RootPath`는 `HookHealth.ResolveGameDirectory()`를 직접 호출하고, `CustomConfig.ResolveBaseDirectory`는 테스트 공유 때문에 `ModEntry.OnEarlyInitializeMelon`/`OnInitializeMelon`에서 `HookHealth.ResolveGameDirectory`로 연결하며 연결 전에는 `BaseDirectory` → `Environment.CurrentDirectory` 폴백을 쓴다.)
15. **IL2CPP 인터페이스를 `Type.IsInterface`/.NET 인터페이스 구현 목록으로 찾기 (불가)**
    - 원인: Il2CppInterop은 IL2CPP 인터페이스(`ITrackRecordModule` 등)를 `Il2CppObjectBase` 파생 **일반 클래스**로 만들고, 구현 클래스도 그걸 .NET 인터페이스로 구현하지 않는다. `GetInterfaces()`/`IsAssignableFrom`/`GetInterfaceMap`으로는 구현체를 찾을 수 없고, 반대로 인터페이스 클래스의 메서드가 일반 메서드처럼 보여 시그니처 탐색 후보에 섞인다.
    - 규칙: 인터페이스/추상 여부는 네이티브 클래스 플래그(`Il2CppClassPointerStore<T>.NativeClassPtr` + `IL2CPP.il2cpp_class_is_interface/_is_abstract`, `PatchTargetSupport.IsConcreteIl2CppClass`)로 판정할 것. "인터페이스의 모든 구현체를 건다"는 설계가 필요하면 `il2cpp_class_get_interfaces`를 써야 하며 아직 구현하지 않았다.
16. **폴백 경로를 단위 테스트만으로 검증 (부족)**
    - 원인: 폴백(대체 이름·타입 개명·멤버 타입 폴백)은 정상 빌드에선 한 번도 실행되지 않아, Il2CppInterop 특유의 표현(위 15번, Dead End 13의 static/instance) 때문에 실기에서만 깨지는 경우를 놓친다.
    - 규칙: 새 폴백을 넣으면 **대상 이름을 일부러 틀린 임시 빌드**로 게임을 한 번 띄워 `[HookPatch][resolve]`가 기대한 대상에 붙는지 보고, 정상 이름으로 되돌려 다시 빌드·스모크할 것(원복 시 PowerShell `Set-Content`가 붙인 UTF-8 BOM도 제거).

17. **모드 본체(`net6.0`)에서 .NET 7+ API 사용 (빌드 오류, 2026-11-22)**
    - 원인: 모드는 `net6.0`이라 `Stopwatch.GetElapsedTime` 등 .NET 7 이후 API가 없다(`CS0117`). 단위 테스트(`net8.0`)는 통과해도 모드 본체 빌드에서만 깨지는 경우가 있다.
    - 규칙: 시간 측정은 `Stopwatch.GetTimestamp()` 차이 × `1000.0 / Stopwatch.Frequency`로 계산하고, 순수 로직을 테스트와 공유하는 파일(`BmsChart`/`CustomAlbum` 등)에도 .NET 7+ 전용 API를 넣지 말 것. 변경 후엔 테스트와 **모드 본체 빌드를 둘 다** 돌릴 것.


18. **`TrackSelector.Set`마다 등록표를 비우고 재복제 (위험, 2026-11-23 제거)**
    - 원인: Set은 트래블 모드 재진입마다 새 목록으로 불린다. 매번 `InjectedCustomTrackAlbums.Clear()` 후 새로 복제하면 이전 복제본이 식별을 잃어, 그걸 들고 있는 화면/결과 데이터가 공식 Starting Point로 취급된다(기록 보호 우회 가능). 정렬된 목록처럼 복제본이 첫 항목이 아니면 "첫 항목 검사"도 빗나가 중복 삽입됐다.
    - 규칙: 복제본은 앨범마다 1회 생성·영구 재사용(`InjectedCloneByAlbum`). 등록표는 비우지 않는다(래퍼를 보관하므로 주소 재사용 위험 없음). 목록에 이미 있는 복제본은 포인터 집합으로 걸러 다시 넣지 않는다.

19. **모드 초기화(`OnInitializeMelon`)에서 설정 로거 연결 (로그 유실, 2026-11-24 수정)**
    - 원인: MelonLoader는 `[HarmonyPatch]` 클래스의 `Prepare`를 `OnInitializeMelon`보다 먼저 부르고, `NoteMotionPatches.Prepare` 등이 `CustomConfig`를 처음 읽는다. 그때 로거가 빈 람다라 `[Config]` 로그와 값 해석 경고가 전부 버려졌다(실측: 로그에 `[Config]` 0줄).
    - 규칙: 정적 설정·로거 연결은 `OnEarlyInitializeMelon`에서 하고, 그보다 먼저 쓰일 수 있는 로그는 `CustomConfig`처럼 모아 두었다 내보낼 것. 새 `[HarmonyPatch]`의 `Prepare`에서 읽는 정적 상태는 이 순서를 전제로 할 것.

20. **비동기 로드 대기열에 콜백을 먼저 걸고 로드 시작 (무한 대기, 2026-11-25 수정)**
    - 원인: 원본 로더를 `return false`로 건너뛴 뒤 콜백을 대기열에만 두면, 로드가 실제로 시작되지 않은 경우(파일 삭제·실패 캐시·코루틴 시작 예외) 그 콜백을 부를 주체가 없다. 스로틀된 파일 존재 확인은 몇 초 묵은 값이라 이 어긋남이 실제로 생긴다.
    - 규칙: "로드 시작/진행 중"이 확인된 뒤에만 콜백을 걸고, 아니면 원본 로더로 되돌릴 것(`CustomAudioLoadState`). 원본을 건너뛰는 Prefix는 콜백이 반드시 불리는 경로가 있는지부터 확인할 것.
21. **`PrepareTargets` 호출 후 사후 필터링 + `HookHealth.Report` 재호출 (거짓 정상 보고, 2026-12-05 수정)**
    - 원인: `HookHealth.Report`는 지연 재시도를 위해 `Math.Max(entry.Applied, applied)`로 감소하지 않도록 설계돼 있다. `PrepareTargets`가 필터링 전 개수로 먼저 `Report(2/2)`를 찍고 `RegisterResolvedTarget`에 등록한 뒤 호출부가 `RemoveAt`하고 다시 `Report(1/2)`를 부르면, `[Health]`에는 `정상 (2/2)`로 남고 제외된 메서드는 `ResolvedTargetLogicalNames`에도 계속 남는다.
    - 규칙: 대상 메서드 필터는 반드시 `PrepareTargets(..., targetFilter)`에 넘겨 등록·집계 전에 걸러 낼 것.
22. **`NoteMotion` 상태 프루닝을 벽시계 `Time.frameCount`로 노트 루프 중간에 실행 (일시정지 복귀 드리프트, 2026-12-05 수정)**
    - 원인: 일시정지 중에는 노트 `Behaviour`가 돌지 않아 `state.LastFrame`이 멈춰 있는 동안 `Time.frameCount`만 계속 증가한다. 2초 이상 일시정지 후 복귀한 프레임에서 첫 번째 노트가 `PruneNoteMotionStates`를 밟으면, 아직 `ApplyNoteMotion`을 타지 않은 나머지 살아 있는 노트 전부가 `frame - LastFrame > 120`으로 삭제돼 새 노트로 취급되고, 가로 흔들림 오프셋이 영구 드리프트로 굳을 수 있었다.
    - 규칙: 노트 상태 만료는 벽시계 프레임이 아니라 노트 갱신이 실제로 일어난 **활성 프레임 틱(`_noteMotionActiveTick`)**과 `RectTransform != null`로 판정할 것(`NoteMotionLogic.ShouldPruneState`).
23. **`new Uri(path).AbsoluteUri`로 UnityWebRequest용 file URI 만들기 (`%XX`가 든 경로 오독, 2026-12-07 수정)**
    - 원인: .NET은 암시적 파일 경로 안의 `%41` 같은 조각을 이스케이프로 보고 풀어 버린다(.NET 8 실측: `H:\hwa\a%41b\c.ogg` → `file:///H:/hwa/aAb/c.ogg`). 폴더·파일 이름에 `%`가 들어간 앨범은 없는 파일을 열어 BGM 로드가 실패했다.
    - 규칙: file URI는 `FileStampPathLogic.ToFileUri`처럼 세그먼트마다 `Uri.EscapeDataString`으로 직접 만들 것(드라이브 `C:`·UNC 호스트는 그대로).
24. **에이전트 셸(Bash) heredoc 안의 Python으로 역슬래시가 든 문서·코드 치환 (보이지 않는 제어 문자 삽입, 2026-12-07 수정)**
    - 원인: 도구 경유 셸이 heredoc 본문의 `\\`를 `\` 하나로 줄여, Python 문자열 `"\a"`가 BEL(0x07)로 해석돼 문서에 들어갔다(v1.2.26에서 수정, v1.2.28 작업 중에도 한 번 더 재발해 새 검사가 즉시 잡음). C# 문자 리터럴 `'\\'`가 `'\'`로 깨지는 일도 있었다.
    - 규칙: 역슬래시가 들어간 치환은 파일 편집 도구로 하거나 Python에서 `chr(92)`로 만들 것. 커밋 전 `python scripts/check_text_hygiene.py`(CI·`release.ps1`도 실행)로 확인할 것.
25. **에이전트 파일 편집 도구에 `\uXXXX` 이스케이프를 그대로 적기 (리터럴 문자로 바뀜, 2026-12-17 풀코스 1회차)**
    - 원인: 편집 도구가 새 문자열의 `\uFEFF`·`\uFF10` 같은 이스케이프를 실제 문자로 풀어 저장했다. Python 스크립트에는 눈에 안 보이는 BOM 리터럴이, C# 테스트에는 전각 숫자 리터럴이 들어갔다(새 위생 검사가 BOM을 즉시 잡음).
    - 규칙: 보이지 않거나 헷갈리는 문자는 코드에서 `chr(0xFEFF)`/`'\uFEFF'`처럼 만들되, 이스케이프를 넣는 편집은 Python에서 `chr(92) + 'uFEFF'`로 쓰고 `grep`으로 이스케이프가 남았는지 확인할 것.
26. **Windows PowerShell 5.1 스크립트에서 `git … 2>$null`로 네이티브 명령 오류 무시하기 (`$ErrorActionPreference='Stop'`이면 종료 오류, 2026-12-17 풀코스 4회차)**
    - 원인: PS 5.1은 리디렉션된 네이티브 stderr를 오류 레코드로 바꾸므로 `Stop`이면 `2>$null`로 버려도 첫 줄에서 던진다(실측: `git fetch nosuchremote 2>$null` → `fatal: 'nosuchremote' does not appear to be a git repository` 예외). `tools/release.ps1` 기본 실행의 "오프라인이면 경고 후 dry-run 계속" 분기가 실제로는 스크립트를 멈췄다. PowerShell 7과 동작이 달라 7에서만 시험하면 놓친다.
    - 규칙: 실패를 허용할 네이티브 호출은 `Invoke-GitQuery`처럼 그 호출 동안만 `$ErrorActionPreference='Continue'`로 두고 `$LASTEXITCODE`로 판정할 것(성공 여부가 필요하면 `Invoke-Native`). 새 스크립트는 `powershell.exe`(5.1)로도 돌려 볼 것.
27. **Expression Tree에서 값 타입(`struct BeatInfo`) 세터에 `Expression.Convert(inst, declaringType)` 사용 (치명적 회귀, `v1.2.11`~`v1.5.1` 전 커스텀 곡 붕괴, 2026-12-20 수정)**
    - 원인: `BeatInfo`는 `struct`(`BeatSplit`, `BeatIndex`)다. `CompiledMemberHelper.BuildIntSetter`(커밋 `a4fb3ef`)가 `object`로 박싱된 `BeatInfo`를 `Expression.Convert`로 언박싱한 임시 복사본의 필드를 대입하고 버려, 모든 `Area.length`와 `Note.beatInfo`가 `0/0`으로 남고 전체 노트가 `t=0`에 뭉쳐 한꺼번에 쏟아졌다. 단위 테스트는 `BeatInfo`를 안 써서 못 잡았고 실기 플레이(`유령열차`)에서 발견됐다.
    - 규칙: `CompiledMemberHelper.BuildIntSetter`/`BuildObjectSetter`/`BuildDoubleSetter`는 반드시 `DeclaringType is { IsValueType: false }` 가드를 두어, 값 타입은 `FieldInfo.SetValue`/`PropertyInfo.SetValue` 폴백으로 boxed 원본을 제자리에서 수정할 것.
28. **커스텀 BGA 일시정지를 `Time.timeScale <= 0.0001f`로만 감지 (실패, `v1.6.1` 수정)**
   - 원인: STARGAZER의 일시정지 메뉴(`PausePopup`)는 `Time.timeScale`을 `0`으로 내리지 않고 `StargazerPlayer.INNER_TravelPlayHandler.IsPaused` 및 BGM `AudioSource.Pause()`로 멈춘다. 기존 `CustomBgaSupport.UpdateCustomBga()`는 `Time.timeScale`만 확인해 일시정지 메뉴를 열어도 BGA(`VideoPlayer`)가 계속 재생됐고, 드리프트 보정도 `musicSource.isPlaying` 조건에 막혀 정지하지 못했다.
   - 규칙: BGA 일시정지 판정은 `Time.timeScale <= 0.0001f`, `AudioListener.pause`, 재생 중인 BGM `AudioSource`의 일시정지 상태(`!isPlaying && 0.01s < time < clipLength - 0.15s`)를 함께 확인하고, 재개 시 `videoPlayer.time = activeMusicSource.time`으로 싱크를 맞춘 뒤 `Play()`할 것.
29. **결과 화면 진입 시 커스텀 BGA 선(先) 정리 누락 (`SEHException`, `v1.6.2` 수정)**
   - 원인: 플레이 종료 후 결과 화면(`PlayInfoViewer.ShowPlayInfo`)으로 넘어가는 순간에도 `_customBgaActive = true`가 남아 있어, `UpdateCustomBga()`가 파괴 중인 `VideoPlayer`/`AudioSource`에 접근하며 `SEHException`이 발생했다(2026-12-21 `Latest.log` 실측).
   - 규칙: 씬 전환 대기 중 파괴를 밟지 않도록 `HookKind.PlayInfoViewerShowPlayInfo`에서 먼저 `CleanupCustomBga()`를 호출해 BGA 리소스를 명시적으로 해제할 것.
30. **`MelonLoader 0.7.3` `SM_Component.ProcessCoroutineQueue()` 순회 중 중첩 `MelonCoroutines.Start` 호출 (치명적, `v1.6.2` 수정)**
   - 원인: `OnInitializeMelon`에서 등록한 `PreloadBgmQueueCoroutine`이 `SM_Component.Awake()`의 큐 순회 첫 프레임에 곧바로 `StartCustomAudioClipLoad` → `MelonCoroutines.Start(LoadCustomAudioClipCoroutine(...))`를 호출해 `InvalidOperationException: Collection was modified`가 발생했다. 그 결과 BGM/자켓 프리로드 큐가 둘 다 기동 직후 중단되어 곡 목록 커서 이동 시 389ms급 `music.ogg`·PNG 지연 디코딩 프레임 드랍이 그대로 남았다(2026-12-21 `Latest.log` 실측).
   - 규칙: 기동 중 등록하는 코루틴 안에서 자식 코루틴을 `MelonCoroutines.Start`로 띄울 때는 반드시 첫 줄에 `yield return null;`을 두어 `ProcessCoroutineQueue()` 순회가 끝난 다음 프레임부터 시작할 것.
---
