using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using Il2CppStargazer.Travel;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// STARGAZER 전곡 해금 및 볼트(VOLT) 제한 해제 패치 (오프라인 영구 보존용)
    /// 1. TrackLoader.INNER_TrackData.get_IsUnlocked: 항상 true 반환 (잠금 해제)
    /// 2. TrackLoader.INNER_TrackData.get_LockType: 항상 ELockType.NONE 반환 (VOLT/DLC/어드벤처 자물쇠 아이콘 제거)
    /// 3. TrackLoader.INNER_TrackData.get_UnlockCost: 항상 0 반환
    /// 4. ITrackData.get_IsUnlocked: 항상 true 반환
    /// 5. ITrackData.get_LockType: 항상 ELockType.NONE 반환
    /// 6. UserDataLoader.INNER_UnlockDataModule.IsUnlocked: 항상 true 반환
    /// 7. UserDataLoader.INNER_CurrencyModule.GetVolts: 볼트 999,999 반환
    /// </summary>
    public static class TrackUnlockAllPatch
    {
        private const int TotalPatchCount = 7;

        private const string InnerTrackDataTypeName = "Il2CppStargazer.TrackLoader+INNER_TrackData";
        private const string ITrackDataTypeName = "Il2CppStargazer.Travel.ITrackData";
        private const string UnlockDataModuleTypeName = "Il2CppStargazer.UserDataLoader+INNER_UnlockDataModule";
        private const string CurrencyModuleTypeName = "Il2CppStargazer.UserDataLoader+INNER_CurrencyModule";
        private const string LockTypeEnumName = "Il2CppStargazer.Travel.ELockType";

        private static readonly HashSet<string> _patched = new HashSet<string>(StringComparer.Ordinal);

        // 못 찾은 대상 경고는 씬 로드마다 반복하지 않도록 키별로 한 번만 남긴다.
        private static readonly HashSet<string> _warned = new HashSet<string>(StringComparer.Ordinal);
        private static bool _disabledLogged;
        private static int _lastScanAssemblyCount = -1;
        private static bool _lockTypeEnumValidated;
        private static bool _lockTypeEnumMatches = true;
        private static string _lockTypeEnumHealthNote = "ELockType.NONE 값 변경됨";

        public static void Initialize(HarmonyLib.Harmony harmony)
        {
            if (!CustomConfig.UnlockAll)
            {
                if (!_disabledLogged)
                {
                    _disabledLogged = true;
                    MelonLogger.Msg("[UnlockAllPatch] UnlockAll=false 라 전곡 해금 훅을 걸지 않습니다.");
                    HookHealth.ReportDisabled("전곡 해금", "설정으로 꺼짐");
                }
                return;
            }

            if (_patched.Count >= TotalPatchCount)
            {
                return;
            }

            int currentAssemblyCount = AppDomain.CurrentDomain.GetAssemblies().Length;
            if (_lastScanAssemblyCount == currentAssemblyCount)
            {
                return;
            }
            _lastScanAssemblyCount = currentAssemblyCount;

            int patchedBefore = _patched.Count;
            Type? lockTypeEnum = StargazerCustomChartMod.ResolveGameType(LockTypeEnumName);
            bool lockTypeValid = ValidateLockTypeEnumConstant(lockTypeEnum);
            PatchAllUnlockTargets(harmony, lockTypeEnum, lockTypeValid);

            string? healthNote = lockTypeEnum is null
                ? "ELockType 미발견"
                : (lockTypeValid ? null : _lockTypeEnumHealthNote);
            HookHealth.Report("전곡 해금", _patched.Count, TotalPatchCount, healthNote);
            if (_patched.Count != patchedBefore)
            {
                MelonLogger.Msg($"[UnlockAllPatch] 전곡 해금 패치 적용 ({_patched.Count}/{TotalPatchCount}개 훅 등록)");
            }
        }

        private static void PatchAllUnlockTargets(HarmonyLib.Harmony harmony, Type? lockTypeEnum, bool lockTypeValid)
        {
            // 대상 타입을 컴파일 타임 typeof 대신 ResolveGameType(네임스페이스 변경 시 짧은 이름 폴백)으로 찾고,
            // 각 패치를 개별 try/catch로 격리해 한 타입이 바뀌어도 나머지 해금 패치가 살아남도록 한다.
            Type? innerTrackDataType = StargazerCustomChartMod.ResolveGameType(InnerTrackDataTypeName);
            Type? iTrackDataType = StargazerCustomChartMod.ResolveGameType(ITrackDataTypeName);
            Type? unlockModuleType = StargazerCustomChartMod.ResolveGameType(UnlockDataModuleTypeName);
            Type? currencyModuleType = StargazerCustomChartMod.ResolveGameType(CurrencyModuleTypeName);

            // 1. INNER_TrackData.get_IsUnlocked
            PatchGetter(harmony, innerTrackDataType, InnerTrackDataTypeName, typeof(bool), "IsUnlocked", nameof(Get_IsUnlocked_Prefix), "Unlocked");

            // 2. INNER_TrackData.get_LockType
            if (lockTypeValid)
            {
                PatchGetter(harmony, innerTrackDataType, InnerTrackDataTypeName, lockTypeEnum, "LockType", nameof(Get_LockType_Prefix), "TrackLockType");
            }

            // 3. INNER_TrackData.get_UnlockCost
            PatchGetter(harmony, innerTrackDataType, InnerTrackDataTypeName, typeof(int), "UnlockCost", nameof(Get_UnlockCost_Prefix), "Cost", "Price");

            // 4. ITrackData.get_IsUnlocked
            PatchGetter(harmony, iTrackDataType, ITrackDataTypeName, typeof(bool), "IsUnlocked", nameof(Get_IsUnlocked_Prefix), "Unlocked");

            // 5. ITrackData.get_LockType
            if (lockTypeValid)
            {
                PatchGetter(harmony, iTrackDataType, ITrackDataTypeName, lockTypeEnum, "LockType", nameof(Get_LockType_Prefix), "TrackLockType");
            }

            // 6. UserDataLoader.INNER_UnlockDataModule.IsUnlocked
            PatchMethod(harmony, unlockModuleType, UnlockDataModuleTypeName, "IsUnlocked", nameof(UnlockDataModule_IsUnlocked_Prefix), typeof(bool), preferredParamCount: 1, expectedFirstParamShortName: "IUnlockItem", "IsTrackUnlocked", "CheckUnlocked");

            // 7. UserDataLoader.INNER_CurrencyModule.GetVolts
            PatchMethod(harmony, currencyModuleType, CurrencyModuleTypeName, "GetVolts", nameof(CurrencyModule_GetVolts_Prefix), typeof(long), preferredParamCount: 0, expectedFirstParamShortName: null, "GetVolt", "GetCurrency");
        }

        private static bool ValidateLockTypeEnumConstant(Type? lockTypeEnum)
        {
            if (_lockTypeEnumValidated)
            {
                return _lockTypeEnumMatches;
            }

            if (lockTypeEnum is null || !lockTypeEnum.IsEnum)
            {
                return true;
            }

            _lockTypeEnumValidated = true;
            try
            {
                // ResolveGameType이 짧은 이름 폴백으로 다른 ELockType을 골랐다면 프리픽스의 ref ELockType과 반환 타입이 어긋난다.
                // Harmony 패치 예외(또는 잘못된 크기 쓰기)를 기다리지 않고 LockType 패치만 미리 뺀다.
                if (lockTypeEnum != typeof(ELockType))
                {
                    _lockTypeEnumMatches = false;
                    _lockTypeEnumHealthNote = "ELockType 타입 불일치";
                    if (_warned.Add("enum.ELockType.Identity"))
                    {
                        MelonLogger.Warning($"[UnlockAllPatch] 런타임 LockType 열거형({lockTypeEnum.FullName})이 컴파일 시 인터롭 타입({typeof(ELockType).FullName})과 달라 LockType 패치를 건너뜁니다.");
                    }

                    return false;
                }

                int runtimeValue = Convert.ToInt32(Enum.Parse(lockTypeEnum, "NONE"));
                if (runtimeValue != (int)ELockType.NONE)
                {
                    _lockTypeEnumMatches = false;
                    _lockTypeEnumHealthNote = "ELockType.NONE 값 변경됨";
                    if (_warned.Add("enum.ELockType.NONE"))
                    {
                        MelonLogger.Warning($"[UnlockAllPatch] ELockType.NONE 값이 변경되어({(int)ELockType.NONE} -> {runtimeValue}) LockType 패치를 건너뜁니다.");
                    }
                }
            }
            catch (Exception ex)
            {
                _lockTypeEnumMatches = false;
                _lockTypeEnumHealthNote = "ELockType.NONE 검증 실패";
                if (_warned.Add("enum.ELockType.Parse"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] ELockType.NONE 검증 실패로 LockType 패치를 건너뜁니다: {StargazerCustomChartMod.FormatExceptionMessage(ex)}");
                }
            }

            return _lockTypeEnumMatches;
        }

        private static void PatchGetter(
            HarmonyLib.Harmony harmony,
            Type? targetType,
            string targetTypeLabel,
            Type? expectedReturnType,
            string propName,
            string prefixMethodName,
            params string[] alternatePropNames)
        {
            string key = $"{targetTypeLabel}.get_{propName}";
            if (_patched.Contains(key)) return;

            if (targetType is null)
            {
                if (_warned.Add($"type.{targetTypeLabel}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {targetTypeLabel} 타입을 찾을 수 없습니다.");
                }
                return;
            }

            if (expectedReturnType is null)
            {
                if (_warned.Add($"ret.{key}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {key} 기대 반환 타입을 찾을 수 없습니다.");
                }
                return;
            }

            try
            {
                MethodInfo? getter = ResolveGetter(targetType, expectedReturnType, key, propName, alternatePropNames);
                ApplyPrefixPatch(harmony, getter, key, prefixMethodName);
            }
            catch (Exception ex)
            {
                if (_warned.Add($"ex.{key}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {key} 패치 중 예외: {StargazerCustomChartMod.FormatExceptionMessage(ex)}");
                }
            }
        }

        private static MethodInfo? ResolveGetter(
            Type targetType,
            Type expectedReturnType,
            string key,
            string propName,
            string[] alternatePropNames)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo? getter = FindGetterByName(targetType, propName, expectedReturnType, Flags);
            if (getter != null)
            {
                return getter;
            }

            foreach (string altName in alternatePropNames)
            {
                getter = FindGetterByName(targetType, altName, expectedReturnType, Flags);
                if (getter != null)
                {
                    if (_warned.Add($"resolve.{key}.{getter.Name}"))
                    {
                        MelonLogger.Warning($"[UnlockAllPatch][resolve] {key} 대신 대체 프로퍼티 '{getter.Name}' 으로 연결합니다.");
                    }
                    return getter;
                }
            }

            // ELockType 같은 고유 enum 반환 타입이면 이름이 완전히 바뀌어도 유일한 인자 0개 getter로 폴백한다.
            getter = expectedReturnType.IsEnum ? FindSingleEnumGetter(targetType, expectedReturnType, Flags) : null;
            if (getter != null && _warned.Add($"resolve.enum.{key}.{getter.Name}"))
            {
                MelonLogger.Warning($"[UnlockAllPatch][resolve] {key} 대신 반환 타입({expectedReturnType.Name}) 유일 getter '{getter.Name}' 으로 연결합니다.");
            }

            return getter;
        }

        private static MethodInfo? FindSingleEnumGetter(Type targetType, Type expectedReturnType, BindingFlags flags)
        {
            MethodInfo? single = null;
            foreach (MethodInfo candidate in PatchResolutionLogic.SafeGetMethods(targetType, flags))
            {
                if (candidate.DeclaringType == targetType
                    && !candidate.IsAbstract
                    && !candidate.IsGenericMethod
                    && !candidate.IsGenericMethodDefinition
                    && !candidate.ContainsGenericParameters
                    && candidate.Name.StartsWith("get_", StringComparison.Ordinal)
                    && PatchResolutionLogic.SafeGetParameterCount(candidate) == 0
                    && candidate.ReturnType == expectedReturnType)
                {
                    if (single is not null)
                    {
                        return null;
                    }

                    single = candidate;
                }
            }

            return single;
        }

        private static MethodInfo? FindGetterByName(Type targetType, string propName, Type expectedReturnType, BindingFlags flags)
        {
            try
            {
                MethodInfo? found = AccessTools.PropertyGetter(targetType, propName);
                if (found != null
                    && !found.IsAbstract
                    && PatchResolutionLogic.SafeGetParameterCount(found) == 0
                    && found.ReturnType == expectedReturnType)
                {
                    return found;
                }
            }
            catch
            {
            }

            string getterName = $"get_{propName}";
            foreach (MethodInfo candidate in PatchResolutionLogic.SafeGetMethods(targetType, flags))
            {
                if (!candidate.IsAbstract
                    && !candidate.IsGenericMethod
                    && !candidate.IsGenericMethodDefinition
                    && !candidate.ContainsGenericParameters
                    && string.Equals(candidate.Name, getterName, StringComparison.Ordinal)
                    && PatchResolutionLogic.SafeGetParameterCount(candidate) == 0
                    && candidate.ReturnType == expectedReturnType)
                {
                    return candidate;
                }
            }

            return null;
        }

        private static void PatchMethod(
            HarmonyLib.Harmony harmony,
            Type? targetType,
            string targetTypeLabel,
            string methodName,
            string prefixMethodName,
            Type expectedReturnType,
            int? preferredParamCount = null,
            string? expectedFirstParamShortName = null,
            params string[] alternateMethodNames)
        {
            string key = $"{targetTypeLabel}.{methodName}";
            if (_patched.Contains(key)) return;

            if (targetType is null)
            {
                if (_warned.Add($"type.{targetTypeLabel}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {targetTypeLabel} 타입을 찾을 수 없습니다.");
                }
                return;
            }

            try
            {
                var (method, fallbackReason, wasAmbiguous, candidateCount) = PatchResolutionLogic.ResolveUnlockMethodCandidate(
                    targetType,
                    methodName,
                    expectedReturnType,
                    preferredParamCount,
                    expectedFirstParamShortName,
                    alternateMethodNames);

                if (fallbackReason is not null && method is not null && _warned.Add($"resolve.method.{key}.{method.Name}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch][resolve] {key} 대신 {fallbackReason} 후보 '{method.Name}' 로 연결합니다.");
                }

                if (wasAmbiguous)
                {
                    if (_warned.Add(key + "#ambiguous"))
                    {
                        MelonLogger.Warning($"[UnlockAllPatch] {key} 후보 {candidateCount}개가 모호해 엉뚱한 오버로드를 건드리지 않도록 건너뜁니다.");
                    }
                    return;
                }

                ApplyPrefixPatch(harmony, method, key, prefixMethodName);
            }
            catch (Exception ex)
            {
                if (_warned.Add($"ex.{key}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {key} 패치 중 예외: {StargazerCustomChartMod.FormatExceptionMessage(ex)}");
                }
            }
        }

        private static void ApplyPrefixPatch(HarmonyLib.Harmony harmony, MethodInfo? method, string key, string prefixMethodName)
        {
            if (method is null)
            {
                if (_warned.Add(key))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] {key} 메서드를 찾을 수 없습니다.");
                }
                return;
            }

            MethodInfo? prefix = typeof(TrackUnlockAllPatch).GetMethod(prefixMethodName, BindingFlags.Static | BindingFlags.NonPublic);
            if (prefix is null)
            {
                if (_warned.Add($"prefix.{prefixMethodName}"))
                {
                    MelonLogger.Warning($"[UnlockAllPatch] 내부 프리픽스 {prefixMethodName} 을(를) 찾지 못했습니다.");
                }
                return;
            }

            harmony.Patch(method, prefix: new HarmonyMethod(prefix));
            _patched.Add(key);
            MelonLogger.Msg($"[UnlockAllPatch] ✓ {key} 패치 성공");
        }

        private static bool Get_IsUnlocked_Prefix(ref bool __result)
        {
            if (CustomConfig.UnlockAll)
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static bool Get_LockType_Prefix(ref ELockType __result)
        {
            if (CustomConfig.UnlockAll)
            {
                __result = ELockType.NONE;
                return false;
            }
            return true;
        }

        private static bool Get_UnlockCost_Prefix(ref int __result)
        {
            if (CustomConfig.UnlockAll)
            {
                __result = 0;
                return false;
            }
            return true;
        }

        private static bool UnlockDataModule_IsUnlocked_Prefix(ref bool __result)
        {
            if (CustomConfig.UnlockAll)
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static bool CurrencyModule_GetVolts_Prefix(ref long __result)
        {
            if (CustomConfig.UnlockAll)
            {
                __result = 999999L;
                return false;
            }
            return true;
        }
    }
}
