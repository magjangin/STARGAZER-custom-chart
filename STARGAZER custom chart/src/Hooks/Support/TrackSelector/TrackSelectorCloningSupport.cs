using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;

namespace STARGAZER_custom_chart
{
    public sealed partial class StargazerCustomChartMod
    {
        private static object? CloneTrackData(object sourceTrack, Type trackType, Type metaType, string? artistOverride = null)
        {
            try
            {
                object? aliveSource = UnwrapAliveIl2Cpp(sourceTrack);
                if (aliveSource is null)
                {
                    return null;
                }
                sourceTrack = aliveSource;
                object? concreteSourceTrack = CastToConcreteTrackData(sourceTrack, trackType);
                if (concreteSourceTrack is not null)
                {
                    sourceTrack = concreteSourceTrack;
                }

                object? sourceMeta = GetTrackMetaDataObject(sourceTrack);

                if (sourceMeta is null)
                {
                    MelonLogger.Warning("[TrackSelector.Set] CloneTrackData: source metaData를 찾지 못했습니다.");
                    return null;
                }

                object? newMeta = CloneMetaData(sourceMeta, metaType, artistOverride);
                if (newMeta is null)
                {
                    MelonLogger.Warning("[TrackSelector.Set] CloneTrackData: metaData 복제에 실패했습니다.");
                    return null;
                }

                object? newTrack = CreateTrackDataFromMetaData(trackType, metaType, newMeta);
                if (newTrack is null)
                {
                    return null;
                }

                CopyFieldsAndProperties(sourceTrack, newTrack, skipMetaDataMembers: true, metaType: metaType);

                object? assignedMeta = UnwrapAliveIl2Cpp(GetTrackMetaDataObject(newTrack));
                if (assignedMeta is null
                    || HaveSameIl2CppIdentity(assignedMeta, sourceMeta)
                    || !HaveSameIl2CppIdentity(assignedMeta, newMeta))
                {
                    MelonLogger.Warning("[TrackSelector.Set] CloneTrackData: 생성자의 metaData 독립 연결 검증에 실패했습니다.");
                    return null;
                }

                // 앨범마다 반복되는 성공 로그라 첫 1회만 남긴다(앨범이 많을 때 로그 폭주 방지). 실패는 항상 경고로 남는다.
                if (LogOnce("CloneTrackData.linked"))
                {
                    MelonLogger.Msg("[TrackSelector.Set] CloneTrackData: INNER_TrackData(metaData) 생성자로 독립 metaData 연결 완료 (이후 앨범은 로그 생략).");
                }
                return newTrack;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[TrackSelector.Set] CloneTrackData 실패: {FormatExceptionMessage(ex)}");
                return null;
            }
        }

        private sealed class CopyMemberSet
        {
            public CopyMemberSet(FieldInfo[] allFields, FieldInfo[] nonMetaFields, PropertyInfo[] allProps, PropertyInfo[] nonMetaProps)
            {
                AllFields = allFields;
                NonMetaFields = nonMetaFields;
                AllProps = allProps;
                NonMetaProps = nonMetaProps;
            }

            public FieldInfo[] AllFields { get; }
            public FieldInfo[] NonMetaFields { get; }
            public PropertyInfo[] AllProps { get; }
            public PropertyInfo[] NonMetaProps { get; }
        }

        private static readonly string[] MetaMemberNameCandidates = { "metadata" };

        private static readonly ConcurrentDictionary<(Type TrackType, Type MetaType), ConstructorInfo?> TrackMetaCtorCache =
            new ConcurrentDictionary<(Type, Type), ConstructorInfo?>();

        private static readonly ConcurrentDictionary<(Type TrackType, Type? MetaType), CopyMemberSet> CopyMemberCache =
            new ConcurrentDictionary<(Type, Type?), CopyMemberSet>();

        private static object? CreateTrackDataFromMetaData(Type trackType, Type metaType, object newMeta)
        {
            // 정확한 타입 일치 → 가장 구체적인 대입 가능 타입 순(PickSingleArgumentConstructor 주석 참고).
            ConstructorInfo? constructor = TrackMetaCtorCache.GetOrAdd((trackType, metaType), key =>
                PatchResolutionLogic.PickSingleArgumentConstructor(
                    PatchResolutionLogic.SafeGetConstructors(key.TrackType, InstanceMemberFlags),
                    key.MetaType));
            if (constructor is null)
            {
                MelonLogger.Warning($"[TrackSelector.Set] INNER_TrackData(metaData) 생성자를 찾지 못했습니다: {trackType.FullName}");
                return null;
            }

            try
            {
                object track = constructor.Invoke(new[] { newMeta });
                if (LogOnce("CloneTrackData.created"))
                {
                    MelonLogger.Msg("[TrackSelector.Set] INNER_TrackData(metaData) 생성자로 트랙 생성 완료 (이후 앨범은 로그 생략).");
                }
                return track;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[TrackSelector.Set] INNER_TrackData(metaData) 생성 실패: {FormatExceptionMessage(ex)}");
                return null;
            }
        }

        private static bool HaveSameIl2CppIdentity(object left, object right)
        {
            IntPtr leftPtr = TryGetIl2CppPointer(left);
            IntPtr rightPtr = TryGetIl2CppPointer(right);
            if (leftPtr != IntPtr.Zero && rightPtr != IntPtr.Zero)
            {
                return leftPtr == rightPtr;
            }

            return ReferenceEquals(left, right);
        }

        private static object? CloneMetaData(object sourceMeta, Type metaType, string? artistOverride = null)
        {
            object? newMeta = CloneIl2CppObject(sourceMeta, metaType);
            if (newMeta is null)
            {
                return null;
            }

            // CopyFieldsAndProperties는 artistInfos 딕셔너리 참조를 얕은 복사한다.
            // 복제본마다 새 IL2CPP Dictionary를 만들어 붙여서 Starting Point 원본 사전을 덮어쓰지 않게 한다.
            DetachArtistInfosDictionary(sourceMeta, newMeta, artistOverride);
            return newMeta;
        }

        // 새 IL2CPP 래퍼 인스턴스를 만들고(InstantiateIl2CppObject) writable 필드/프로퍼티를
        // 복사하는 방식의 수동 복제. 강타입 생성자/복사 생성자를 쓸 수 없어서(어셈블리 미참조)
        // 리플렉션으로 대신하는 것뿐, 진짜 딥카피가 아니라 "새 래퍼 + 값 복사"임에 유의.
        private static object? CloneIl2CppObject(object source, Type type)
        {
            try
            {
                object? newObj = InstantiateIl2CppObject(type);
                if (newObj is null)
                {
                    MelonLogger.Warning($"[TrackSelector.Set] CloneIl2CppObject: wrapper 생성자 호출 실패: {type.FullName}");
                    return null;
                }

                CopyFieldsAndProperties(source, newObj);
                if (LogOnce($"CloneIl2CppObject.{type.FullName}"))
                {
                    MelonLogger.Msg($"[TrackSelector.Set] CloneIl2CppObject: wrapper 생성자와 writable 멤버 복사로 복제 완료: {type.FullName} (이후 같은 타입은 로그 생략)");
                }
                return newObj;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[TrackSelector.Set] CloneIl2CppObject 실패: {FormatExceptionMessage(ex)}");
                return null;
            }
        }

        private static bool IsIl2CppInternalMember(MemberInfo member)
        {
            Type? decl = member.DeclaringType;
            if (decl == typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)
                || decl == typeof(Il2CppSystem.Object)
                || decl == typeof(object))
            {
                return true;
            }

            string name = member.Name;
            return string.Equals(name, "Pointer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "m_CachedPtr", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "pooledPtr", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "isWrapped", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "ObjectClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "WasCollected", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTrackMetaDataMember(string memberName, Type memberType, Type? metaType)
        {
            return NameMatchesAny(memberName, MetaMemberNameCandidates)
                || (metaType is not null && memberType == metaType)
                || MatchesShortTypeName(memberType, "INNER_TrackMetaData", matchGenericArgs: false);
        }

        private static CopyMemberSet GetCopyMemberSet(Type type, Type? metaType)
        {
            return CopyMemberCache.GetOrAdd((type, metaType), key =>
            {
                Type t = key.TrackType;
                Type? mt = key.MetaType;
                var allFields = new List<FieldInfo>();
                var nonMetaFields = new List<FieldInfo>();
                foreach (FieldInfo field in PatchResolutionLogic.SafeGetFields(t, InstanceMemberFlags))
                {
                    if (field.IsInitOnly || field.IsLiteral || IsIl2CppInternalMember(field))
                    {
                        continue;
                    }

                    allFields.Add(field);
                    if (!IsTrackMetaDataMember(field.Name, field.FieldType, mt))
                    {
                        nonMetaFields.Add(field);
                    }
                }

                var allProps = new List<PropertyInfo>();
                var nonMetaProps = new List<PropertyInfo>();
                foreach (PropertyInfo prop in PatchResolutionLogic.SafeGetProperties(t, InstanceMemberFlags))
                {
                    if (!prop.CanRead || !prop.CanWrite || PatchResolutionLogic.SafeGetIndexParameters(prop) is not { Length: 0 } || IsIl2CppInternalMember(prop))
                    {
                        continue;
                    }

                    allProps.Add(prop);
                    if (!IsTrackMetaDataMember(prop.Name, prop.PropertyType, mt))
                    {
                        nonMetaProps.Add(prop);
                    }
                }

                return new CopyMemberSet(
                    allFields.ToArray(),
                    nonMetaFields.ToArray(),
                    allProps.ToArray(),
                    nonMetaProps.ToArray());
            });
        }

        private static void CopyFieldsAndProperties(object source, object target, bool skipMetaDataMembers = false, Type? metaType = null)
        {
            object? aliveSource = UnwrapAliveIl2Cpp(source);
            object? aliveTarget = UnwrapAliveIl2Cpp(target);
            if (aliveSource is null || aliveTarget is null) return;
            source = aliveSource;
            target = aliveTarget;
            Type sourceType = source.GetType();
            Type targetType = target.GetType();
            if (sourceType != targetType && !sourceType.IsAssignableFrom(targetType))
            {
                if (LogOnce($"Clone.TypeMismatch.{sourceType.FullName}.{targetType.FullName}"))
                {
                    MelonLogger.Warning($"[TrackSelector.Set] CopyFieldsAndProperties 타입 불일치로 복사를 건너뜁니다: {sourceType.Name} -> {targetType.Name}");
                }
                return;
            }
            CopyMemberSet members = GetCopyMemberSet(sourceType, skipMetaDataMembers ? metaType : null);

            FieldInfo[] fields = skipMetaDataMembers ? members.NonMetaFields : members.AllFields;
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                try
                {
                    object? val = field.GetValue(source);
                    field.SetValue(target, val);
                }
                catch (Exception ex)
                {
                    if (LogOnce($"Clone.Field.{sourceType.FullName}.{field.Name}"))
                    {
                        MelonLogger.Warning($"[TrackSelector.Set] 필드 복사 건너뜀({sourceType.Name}.{field.Name}): {FormatExceptionMessage(ex)}");
                    }
                }
            }

            PropertyInfo[] props = skipMetaDataMembers ? members.NonMetaProps : members.AllProps;
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo prop = props[i];
                try
                {
                    object? val = prop.GetValue(source);
                    prop.SetValue(target, val);
                }
                catch (Exception ex)
                {
                    if (LogOnce($"Clone.Prop.{sourceType.FullName}.{prop.Name}"))
                    {
                        MelonLogger.Warning($"[TrackSelector.Set] 프로퍼티 복사 건너뜀({sourceType.Name}.{prop.Name}): {FormatExceptionMessage(ex)}");
                    }
                }
            }
        }

    }
}
