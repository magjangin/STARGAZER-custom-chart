# STARGAZER — 핵심 후킹 타깃 시그니처 & 커스텀 파이프라인

> 상위 허브 문서: [AGENTS.md](../../AGENTS.md)  
> 이 문서는 `AGENTS.md` 분량 경량화를 위해 원문을 손실 없이 분리한 상세 문서입니다.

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
| **올 퍼펙트 판정** | `JudgementExtension.FromTimeDiffernce`<br>`JudgementExtension.TryJudgeHead`<br>`TravelPlayer.INNER_Result.BufferProcess`<br>`JudgementWidget.Watch` | Prefix / Postfix (수동 Patch) | 키 입력 타이밍에 상관없이 BLUESTAR 최고 판정 유도 및 점수/콤보 100% 반영 ([REFERENCE_ALL_PERFECT.md](../REFERENCE_ALL_PERFECT.md)). `AllPerfect=false`면 아예 패치하지 않음 |
| **전곡 해금 (Unlock All)** | `TrackLoader.INNER_TrackData.get_IsUnlocked`<br>`TrackLoader.INNER_TrackData.get_LockType`<br>`TrackLoader.INNER_TrackData.get_UnlockCost`<br>`ITrackData.get_IsUnlocked`<br>`ITrackData.get_LockType`<br>`UserDataLoader.INNER_UnlockDataModule.IsUnlocked`<br>`UserDataLoader.INNER_CurrencyModule.GetVolts` | Prefix (수동 Patch) | 모든 트랙의 `IsUnlocked`를 `true`로, `LockType`을 `NONE`으로 고정하여 VOLT REQUIRED/DLC/어드벤처 잠금 및 자켓 자물쇠 UI를 제거하고 999,999 볼트 지급 (`TrackUnlockAllPatch.cs`). `UnlockAll=false`면 아예 패치하지 않음 |
| **기록 보호 (Save Guard)** | `UserDataLoader+INNER_TrackRecordModule.SaveTrackRecord(ITravelResultData)` | Prefix (`[HarmonyPatch]` + 타입 개명 폴백) | 커스텀 곡 플레이 결과가 공식 Starting Point 또는 타 곡 기록에 저장되지 않도록 차단 (`TrackRecordSaveGuardPatch.cs` + `SaveGuardLogic.cs`) |
| **노트 연출 (Note Motion)** | `StargazerNote.Behaviour(Single)`<br>`StargazerLongNote.Behaviour(Single)` | Prefix / Postfix / Finalizer (`[HarmonyPatch]`) | 활성 프레임 오프셋 기반 커스텀 노트 흔들림·속도 카오스 연출 적용 (`NoteMotionPatches.cs` + `NoteMotionSupport.cs`/`NoteMotionSupport.Helpers.cs` + `NoteMotionLogic.cs`), 비활성 시 미패치 |
