[한국어](CAST_AND_WRAPPER_CODE_REFERENCE.md) · [English](../docs-en/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [日本語](../docs-ja/CAST_AND_WRAPPER_CODE_REFERENCE.md) · [简体中文](../docs-zh-CN/CAST_AND_WRAPPER_CODE_REFERENCE.md)

# Cast and Wrapper Code Reference

이 문서는 저장소 안의 IL2CPP 캐스트 및 래퍼 관련 코드가 어떤 문제를 풀기 위해 존재하는지 설명합니다.

요약하면, 이 프로젝트의 캐스트 코드는 일반적인 C# 업캐스트/다운캐스트만을 의미하지 않습니다. Unity IL2CPP 런타임에서 같은 네이티브 객체를 가리키는 관리 래퍼(managed wrapper)를 다시 만들거나, IL2CPP delegate 래퍼의 `Invoke` 메서드를 리플렉션으로 호출하기 위한 호환 계층입니다.

## 배경

STARGAZER의 게임 타입은 대부분 `Il2Cpp...` 네임스페이스 아래의 런타임 타입입니다. 이런 객체는 C# 코드에서 관리 객체처럼 보이지만, 내부적으로는 IL2CPP 네이티브 객체를 가리키는 핸들(`Pointer`, `m_CachedPtr`, `IntPtr`)을 가지고 있습니다.

그래서 다음과 같은 상황이 자주 발생합니다.

- 런타임에서 받은 객체의 C# 래퍼 타입이 컬렉션이 요구하는 타입과 다릅니다.
- 실제로는 같은 IL2CPP 객체인데, 현재 래퍼에서는 특정 필드나 프로퍼티가 보이지 않습니다.
- 게임 코드가 넘긴 콜백이 일반 `Action<T>`처럼 보이지만, 실제 타입은 IL2CPP delegate 래퍼입니다.
- public API만으로는 트랙 메타데이터나 콜백 시그니처에 안정적으로 접근하기 어렵습니다.

이 때문에 코드에서는 직접 참조 대신 리플렉션, `TryCast<T>`, `IntPtr` 생성자, `Invoke` 메서드 탐색을 조합합니다.

## 주요 파일

| 파일 | 역할 |
| :--- | :--- |
| `src/Hooks/Support/TrackSelector/TrackSelectorReflectionSupport.cs` | IL2CPP 타입 검색, `Pointer` 기반 concrete wrapper 생성, 메타데이터 탐색(`GetTrackMetaDataObject`) |
| `src/Hooks/Support/TrackSelector/TrackSelectorCollectionSupport.cs` | 네이티브 포인터(`IntPtr`) 기반 커스텀 트랙 식별(`InjectedCustomTrackAlbums`), 컬렉션 `Insert` 대상 타입 확인 및 캐스트 처리 |
| `src/Hooks/Support/TrackSelector/TrackSelectorCloningSupport.cs` | 트랙/메타데이터 복제, IL2CPP identity 검증, 래퍼 생성 후 writable 멤버 복사 |
| `src/Hooks/Support/Sound/CustomBgmSupport.cs` | `AudioClip` 포인터 설명, 커스텀 BGM/프리뷰 캐시 서빙 및 콜백 전달 |
| `src/Hooks/Support/Visual/CustomJacketSupport.cs` | 커스텀 자켓 `Sprite` 캐시 서빙 및 콜백 전달 |
| `src/Hooks/Support/Common/HookInvocationSupport.cs` | `INNER_PatternLoader.onCompleted` 이중래퍼(Dual-Wrapper) 설치 및 로더/델리게이트 `Pointer` 비교 |
| `src/Hooks/Support/Common/ReflectionSupport.cs` | 프로퍼티/필드/getter 캐시 조회(`TryGetMemberValue`), 타입 기반 유일 멤버 폴백(`TryGetMemberByType`), 이름 기반 세터(`TrySetValueByNameCandidates`) |
| `src/Hooks/Support/Common/ReflectionSupport.Instantiation.cs` | IL2CPP 래퍼 인스턴스 생성 캐시(`InstantiateIl2CppObject`), 단일 인자 콜백 호출(`TryInvokeSingleArgCallback`) |

## 캐스트 흐름

### `CastToConcreteTrackData`

위치: `TrackSelectorReflectionSupport.cs`

`CastToConcreteTrackData(object track, Type targetType)`는 `CastToType(track, targetType)`에 위임하여 안전하게 concrete wrapper로 변환합니다.

처리 순서:

1. 이미 `targetType`에 할당 가능하면 원본을 그대로 반환합니다.
2. IL2CPP `TryCast<T>()`를 우선 시도하고, `TryCast<T>()` 메서드가 없는 경우에만 네이티브 포인터 기반 `(IntPtr)` 생성자로 폴백합니다.
3. 변환할 수 없거나 예외가 나면 verbose logging이 켜진 경우 경고를 남기고 `null`을 반환합니다.

이 함수는 트랙 목록 덤프, 메타데이터 수정, 트랙 복제 전 concrete type 확보에 사용됩니다.

### `CastToType`

위치: `TrackSelectorCollectionSupport.cs`

`CastToType(object obj, Type targetType)`는 컬렉션에 값을 삽입하기 전에 컬렉션이 요구하는 원소 타입으로 객체를 맞추는 helper입니다.

처리 순서:

1. 이미 `targetType.IsAssignableFrom(obj.GetType())`이면 원본을 그대로 반환합니다.
2. 객체 타입에 generic `TryCast<T>()` 메서드가 있으면 `MakeGenericMethod(targetType)` 후 호출해 그 결과를 바로 반환합니다(`TryCast<T>()`가 `null`을 반환하면 호환 불가 타입이므로 `IntPtr` 생성자로 강제 래핑하지 않음).
3. `TryCast<T>()` 메서드 자체가 없는 경우에만 `Pointer` 또는 `m_CachedPtr`을 읽고, 대상 타입의 `IntPtr` 생성자로 래퍼를 만듭니다.
4. 모든 변환이 실패하면 `null`을 반환하며, 호출부(`TryInsertAtStart`)는 경고 로그를 남기고 원본 객체를 폴백으로 사용합니다.

## 래퍼 생성과 복제

### `CloneTrackData`

위치: `TrackSelectorCloningSupport.cs`

`CloneTrackData`는 기존 트랙을 바탕으로 독립된 메타데이터를 가진 새 트랙 래퍼를 만들기 위한 흐름입니다.

처리 흐름:

1. 원본 트랙을 `CastToConcreteTrackData`로 concrete wrapper에 맞춥니다.
2. `_metaData`, `metaData`, `m_metaData`, `MetaData` 후보에서 원본 메타데이터를 찾습니다.
3. `CloneMetaData`로 메타데이터 객체를 복제하고, 얕은 복사된 `artistInfos` 대신 새 `Il2CppSystem.Collections.Generic.Dictionary<string, string>`을 생성·연결해 원본 `"Starting Point"` 사전이 변조되지 않게 합니다.
4. `CreateTrackDataFromMetaData`로 새 메타데이터를 받는 `INNER_TrackData` 생성자를 호출합니다.
5. 메타데이터 관련 멤버를 제외하고 원본 트랙의 writable 필드/프로퍼티를 새 트랙에 복사합니다.
6. 새 트랙이 원본 메타데이터가 아니라 새 메타데이터를 가리키는지 검증합니다.

### `CloneIl2CppObject`

`CloneIl2CppObject`는 `InstantiateIl2CppObject(type)`로 새 IL2CPP 래퍼 객체를 만들고, `CopyFieldsAndProperties`로 쓰기 가능한 멤버를 복사합니다.

복사에서 제외되는 대표 멤버(`IsIl2CppInternalMember`):

- 기반 선언 타입(`Il2CppObjectBase`, `Il2CppSystem.Object`, `System.Object`) 소속 멤버 전체
- `Pointer`
- `m_CachedPtr`
- `pooledPtr`
- `isWrapped`
- `ObjectClass`
- `WasCollected`

이 값들은 IL2CPP 객체의 내부 identity와 수명 관리에 관여합니다. 원본에서 새 객체로 그대로 복사하면 두 래퍼가 같은 네이티브 객체처럼 보이거나, 잘못된 수명 상태를 갖게 될 수 있습니다.

### `HaveSameIl2CppIdentity`

`HaveSameIl2CppIdentity(left, right)`는 두 객체가 같은 IL2CPP identity인지 확인합니다.

우선 `Pointer` 또는 `m_CachedPtr`을 비교하고, 포인터를 읽을 수 없으면 `ReferenceEquals`로 fallback합니다. 이 비교는 복제 검증에서 중요합니다. 새 메타데이터가 원본과 같은 포인터를 공유하면 독립 복제가 아니기 때문입니다.

## delegate 래퍼와 `Invoke` / 이중래퍼(Dual-Wrapper)

### `TryInvokeSingleArgCallback`

위치: `ReflectionSupport.Instantiation.cs` (호출부: `CustomBgmSupport.cs`, `CustomJacketSupport.cs`)

커스텀 BGM/프리뷰 및 자켓 로더는 게임의 `LoadBGMClip`, `LoadPreviewClip`, `LoadJacketSprite`에 전달된 콜백을 받아 로컬 에셋(`AudioClip` 또는 `Sprite`)을 전달합니다.

콜백 객체가 일반 C# `Action<T>`가 아니라 `Il2CppSystem.Action<T>` 래퍼이므로 다음처럼 처리합니다.

1. 콜백 객체의 런타임 타입에서 public instance `Invoke` 메서드를 찾고, 참조 타입 단일 인자인 경우 `CompiledMemberHelper.BuildSingleObjectArgMethod`로 델리게이트를 컴파일해 `CallbackInvokeCache`에 캐시합니다.
2. 컴파일된 `FastInvoke`가 있으면 배열 할당 없이 바로 호출하고, 없으면 `invoke.Invoke(callback, new[] { arg })`로 폴백합니다.
3. 없거나 실패하면 경고 로그를 남깁니다.

> **주의 (Dead End 7)**: 예전에는 `TrackLoader`의 콜백 타입(`Il2CppSystem.Action<List<ITrackData>>.Invoke`)에 직접 Harmony 패치를 걸었으나, IL2CPP가 참조 타입 제네릭 델리게이트의 네이티브 구현을 공유하기 때문에 게임 전체의 `Action<참조형>` 콜백(오디오/스프라이트 등)에 트램펄린이 붙는 병목과 오발동이 발생했습니다(2026-11-14 제거). **공유 제네릭 델리게이트의 `Invoke`는 절대 Harmony로 패치하지 말고**, 아래처럼 인스턴스 필드의 델리게이트 참조를 교체하거나 리플렉션으로 호출만 해야 합니다.

### `TryWrapPatternLoaderOnCompleted` (이중래퍼 / Dual-Wrapper)

위치: `HookInvocationSupport.cs`

BMS 차트 주입의 1차 경로(컴파일러 생성 람다 `_Load_b__5_0` Postfix)가 게임 업데이트로 깨졌을 때를 대비한 2차 백업 경로입니다.

1. `INNER_PatternLoader.Load` Prefix에서 로더 인스턴스의 `onCompleted`(`Il2CppSystem.Action<Pattern>`, 이름 변경 시 타입 기반 유일 멤버 폴백)를 읽습니다.
2. 관리 람다(`Action<Pattern>`)가 먼저 `ProbeNoteArrayMembers(pattern, "PatternLoader.DualWrapper")`를 실행한 뒤 원래 `origAction.Invoke(pattern)`를 호출하도록 감싸고, 이를 `Il2CppSystem.Action<Pattern>`으로 암시적 변환해 `onCompleted`에 다시 넣습니다.
3. `WrappedPatternLoaders[loaderPtr] = wrapper.Pointer`로 기록해 두어 이미 감싼 로더를 중복 래핑하지 않으며, 우리가 만든 래퍼 포인터는 `OwnPatternLoaderWrappers`(`WeakReference<object>`)에도 보관해 로더 재사용 시에도 재래핑을 막고 현재 플레이 래퍼만 `_activePatternLoaderWrapper`로 강참조해 씬 그래프 누수를 방지합니다(로더 재사용 시 기존 래퍼를 `_activePatternLoaderWrapper`로 재연결). 1차 람다 Postfix와 2차 이중래퍼가 모두 실행될 때는 `Pattern`의 네이티브 포인터(`LastProbedPatternPtr`)로 중복 차트 주입을 차단합니다.

참고로 `CustomBgmSupport.cs`에서 `UnityWebRequest.downloadHandler`를 꺼낼 때도 C# `as DownloadHandlerAudioClip`은 기반 IL2CPP 래퍼에서 항상 `null`이 되므로 `www.downloadHandler?.TryCast<DownloadHandlerAudioClip>()`을 사용합니다.

## 멤버 접근 helper

### `TryGetMemberValue` & `TryGetMemberByType`

위치: `ReflectionSupport.cs`

IL2CPP 래퍼 타입은 프로퍼티, 필드, getter 메서드 노출 방식이 타입마다 다를 수 있습니다. `TryGetMemberValue`는 이 차이를 흡수하기 위해 `MemberAccessorCache`를 통해 다음 순서로 값을 찾습니다.

1. 같은 이름의 readable property
2. 같은 이름의 field
3. `get_{memberName}` 형태의 getter method

게임 업데이트로 멤버 이름이 바뀌는 경우를 대비해 핵심 경로에서는 `TryGetMemberByType(instance, expectedTypeShortName, preferredNames...)`을 사용합니다.

1. `preferredNames` 중 하나라도 타입에 선언돼 있으면 이름 기반 조회 결과만 반환합니다(런타임 값이 `null`이어도 불필요한 타입 스캔을 하지 않음).
2. `preferredNames`가 전부 타입에서 사라졌을 때만 `expectedTypeShortName`(예: `"ITrackData"`, `"TravelArgs"`, `"List<Area>"`)과 일치하는 **유일한** 멤버(컴파일러 생성 `<*>`/`k__BackingField`는 후순위)를 찾아 `TypeFallbackAccessorCache`에 캐시하고 `[HookPatch][resolve]` 경고를 1회 남깁니다.
3. `expectedTypeShortName`이 `"List<T>"` 형태인데 정확히 일치하는 멤버가 없으면, 원소 타입 `T`가 같은 배열/컬렉션(`T[]`, `Il2CppReferenceArray<T>`, `IList<T>` 등) 중 유일 후보로 한 단계 더 폴백합니다.

## 수정 시 주의사항

- `Pointer`, `m_CachedPtr`, `pooledPtr`, `isWrapped`, `ObjectClass`, `WasCollected`는 일반 데이터 필드처럼 복사하지 마세요.
- `IntPtr` 생성자 호출은 네이티브 훅이 아니라 기존 IL2CPP 객체를 가리키는 managed wrapper 재구성입니다.
- `CastToType`은 `TryCast<T>()` 실패나 전체 변환 실패 시 `null`을 반환해 `TryInsertAtStart`가 원인 경고를 남긴 뒤 폴백하도록 동작합니다.
- `TryCast<T>()` 탐색은 메서드 이름과 generic 정의 여부에 의존합니다. 오버로드가 늘어나는 경우 파라미터 수와 generic 조건을 같이 확인해야 합니다.
- delegate 래퍼를 호출할 때는 `Invoke` 시그니처가 바뀔 수 있으므로, 호출 전 인자 개수와 타입을 로그로 확인하는 것이 안전합니다.
- 복제 후에는 `HaveSameIl2CppIdentity`로 원본과 새 객체가 의도대로 분리되었는지 확인하세요.

## 관련 문서

- [NATIVE_HOOKS_CLARIFICATION.md](NATIVE_HOOKS_CLARIFICATION.md) - `Pointer`/`IntPtr` 사용이 네이티브 훅을 의미하지 않는다는 설명
- [TRACK_METADATA_REFERENCE.md](TRACK_METADATA_REFERENCE.md) - 트랙 메타데이터 덤프와 주요 멤버 설명
