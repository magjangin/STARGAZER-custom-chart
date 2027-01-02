using System.Linq;
using System.Reflection;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed class PatchResolutionLogicTests
    {
        private sealed class Pattern { }
        private sealed class PatternLoader { }
        private sealed class OtherArg { }

        private sealed class FakeLoaderWithUniqueLambda
        {
            private void _Load_b__9_0(Pattern p) { }
            private void _Other_b__1_0(PatternLoader pl) { }
        }

        private sealed class FakeLoaderWithNestedClosure
        {
            private sealed class __c
            {
                public void _Load_b__5_1(Pattern p) { }
            }
        }

        private sealed class FakeLoaderWithAmbiguousClosures
        {
            private void _Load_b__2_0(Pattern p) { }

            private sealed class __c__DisplayClass0_0
            {
                public void _Load_b__2_1(Pattern p) { }
            }
        }

        private sealed class _Load_d__5 { }
        private sealed class Hold__Info { }
        private sealed class Kind__d__Extra { }

        [Fact]
        public void IsCompilerGeneratedClosureType_RequiresDigitAfterStateMachineMarker()
        {
            Assert.True(PatchResolutionLogic.IsCompilerGeneratedClosureType(typeof(_Load_d__5)));
            Assert.False(PatchResolutionLogic.IsCompilerGeneratedClosureType(typeof(Hold__Info)));
            Assert.False(PatchResolutionLogic.IsCompilerGeneratedClosureType(typeof(Kind__d__Extra)));
        }

        [Fact]
        public void TryParseLambdaName_SupportsBothIl2CppAndManagedPatterns()
        {
            Assert.True(PatchResolutionLogic.TryParseLambdaName("_Load_b__5_0", out string owner1));
            Assert.Equal("Load", owner1);

            Assert.True(PatchResolutionLogic.TryParseLambdaName("<Load>b__12_3", out string owner2));
            Assert.Equal("Load", owner2);

            Assert.True(PatchResolutionLogic.TryParseLambdaName("<Load>g__OnPattern|5_0", out string owner3));
            Assert.Equal("Load", owner3);

            Assert.False(PatchResolutionLogic.TryParseLambdaName("Load", out _));
        }

        private sealed class FakeByRefTarget
        {
            public void ExactTarget(ref Pattern p) { }
        }

        private sealed class FakeAlternateOrderTarget
        {
            public void AlternateName() { }
            public void PrimaryName() { }
        }

        [Fact]
        public void ScoreSignature_UnwrapsByRefParameterTypeName()
        {
            MethodInfo method = typeof(FakeByRefTarget).GetMethod(nameof(FakeByRefTarget.ExactTarget))!;
            Assert.Equal(2, PatchResolutionLogic.ScoreSignature(method, 1, new[] { "Pattern" }, exactTypeNames: true));
        }

        [Fact]
        public void ResolveMethodByShortSignature_PrefersPrimaryExactNameEvenIfAlternateEnumeratedFirst()
        {
            var (method, reason) = PatchResolutionLogic.ResolveMethodByShortSignature(
                typeof(FakeAlternateOrderTarget),
                BindingFlags.Public | BindingFlags.Instance,
                new[] { "PrimaryName", "AlternateName" },
                "Name",
                "Void",
                System.Array.Empty<(string, bool)>());

            Assert.NotNull(method);
            Assert.Equal("PrimaryName", method!.Name);
            Assert.Null(reason);
        }

        [Fact]
        public void ResolveLambdaMethod_RequiresExactParameterTypeMatch()
        {
            var (chosen, ambiguous) = PatchResolutionLogic.ResolveLambdaMethod(
                typeof(FakeLoaderWithUniqueLambda),
                "Load",
                1,
                new[] { "Pattern" });

            Assert.NotNull(chosen);
            Assert.Equal("_Load_b__9_0", chosen!.Name);
            Assert.Single(ambiguous);
        }

        [Fact]
        public void ResolveLambdaMethod_FindsLambdaInNestedClosureType()
        {
            var (chosen, _) = PatchResolutionLogic.ResolveLambdaMethod(
                typeof(FakeLoaderWithNestedClosure),
                "Load",
                1,
                new[] { "Pattern" });

            Assert.NotNull(chosen);
            Assert.Equal("_Load_b__5_1", chosen!.Name);
            Assert.Equal(typeof(FakeLoaderWithNestedClosure).GetNestedType("__c", BindingFlags.NonPublic), chosen.DeclaringType);
        }

        [Fact]
        public void ResolveLambdaMethod_PrefersOuterDeclaringTypeWhenMultipleExist()
        {
            var (chosen, _) = PatchResolutionLogic.ResolveLambdaMethod(
                typeof(FakeLoaderWithAmbiguousClosures),
                "Load",
                1,
                new[] { "Pattern" });

            Assert.NotNull(chosen);
            Assert.Equal(typeof(FakeLoaderWithAmbiguousClosures), chosen!.DeclaringType);
            Assert.Equal("_Load_b__2_0", chosen.Name);
        }

        [Fact]
        public void PickByNamespaceAffinity_PrefersUniqueLongestNamespaceTail()
        {
            var candidates = new[]
            {
                "Stargazer.Editor.PlayerBase",
                "Stargazer.Play.PlayerBase",
            };

            Assert.Equal(1, PatchResolutionLogic.PickByNamespaceAffinity("Il2CppStargazer.Play.PlayerBase", candidates));
        }

        [Fact]
        public void PickByNamespaceAffinity_TieOrNoOverlap_ReturnsMinusOne()
        {
            Assert.Equal(-1, PatchResolutionLogic.PickByNamespaceAffinity(
                "Il2CppStargazer.Play.PlayerBase",
                new[] { "A.Play.PlayerBase", "B.Play.PlayerBase" }));
            Assert.Equal(-1, PatchResolutionLogic.PickByNamespaceAffinity(
                "Il2CppStargazer.Play.PlayerBase",
                new[] { "X.PlayerBase", "Y.PlayerBase" }));
        }

        [Fact]
        public void PickByNamespaceAffinity_NestedTypesCompareOuterNamespace()
        {
            Assert.Equal(0, PatchResolutionLogic.PickByNamespaceAffinity(
                "Il2CppStargazer.Play.StargazerPlayer+INNER_PatternLoader",
                new[] { "Stargazer.Play.StargazerPlayer+INNER_PatternLoader", "Other.StargazerPlayer+INNER_PatternLoader" }));
        }

        [Fact]
        public void GetShortTypeKey_StripsNamespacePreservingNestedType()
        {
            Assert.Equal("StargazerPlayer+INNER_PatternLoader",
                PatchResolutionLogic.GetShortTypeKey("Il2CppStargazer.Play.StargazerPlayer+INNER_PatternLoader"));
        }

        private enum FakeJudgement { BLUE = 0 }

        private sealed class FakeOuterWithUniqueFallback
        {
            private sealed class PlayResultBuffer { }
        }

        private sealed class FakeOuterWithAmbiguousFallback
        {
            private sealed class PlayResultA { }
            private sealed class PlayResultB { }
        }

        private sealed class FakeJudgeExtensions
        {
            public static FakeJudgement FromTimeDifference(float a, float b, ref float timing) => FakeJudgement.BLUE;
            public static FakeJudgement RenamedMethod(float a, float b, float nonRef) => FakeJudgement.BLUE;
            public static void ProcessBufferRenamed(OtherArg arg) { }
        }

        [Fact]
        public void ResolveNestedType_FallsBackOnlyWhenUnique()
        {
            var (unique, usedFallback) = PatchResolutionLogic.ResolveNestedType(
                typeof(FakeOuterWithUniqueFallback), "INNER_Result", "Result");
            Assert.NotNull(unique);
            Assert.True(usedFallback);
            Assert.Equal("PlayResultBuffer", unique!.Name);

            var (ambiguous, usedFallback2) = PatchResolutionLogic.ResolveNestedType(
                typeof(FakeOuterWithAmbiguousFallback), "INNER_Result", "Result");
            Assert.Null(ambiguous);
            Assert.False(usedFallback2);
        }

        [Fact]
        public void ResolveMethodByShortSignature_MatchesAlternateNameAndByRefDistinction()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var (method, reason) = PatchResolutionLogic.ResolveMethodByShortSignature(
                typeof(FakeJudgeExtensions),
                flags,
                new[] { "FromTimeDiffernce", "FromTimeDifference" },
                "TimeDiffer",
                "FakeJudgement",
                new[] { ("Single", false), ("Single", false), ("Single", true) });

            Assert.NotNull(method);
            Assert.Equal("FromTimeDifference", method!.Name);
            Assert.NotNull(reason);
        }

        [Fact]
        public void ResolveMethodByShortSignature_FallsBackByUniqueFragmentAndSignature()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var (method, reason) = PatchResolutionLogic.ResolveMethodByShortSignature(
                typeof(FakeJudgeExtensions),
                flags,
                new[] { "BufferProcess" },
                "Buffer",
                "Void",
                new[] { ("OtherArg", false) });

            Assert.NotNull(method);
            Assert.Equal("ProcessBufferRenamed", method!.Name);
            Assert.Equal("이름 조각+시그니처 유일", reason);
        }

        private sealed class FakeLoaderWithTwoOuterLambdas
        {
            private void _Load_b__1_0(Pattern p) { }
            private void _Load_b__2_0(Pattern p) { }
        }

        private sealed class FakeSignatureOverloads
        {
            public void Target(PatternLoader loader) { }
            public void Target(Pattern pattern) { }
        }

        [Fact]
        public void ResolveLambdaMethod_ReturnsNullWhenOuterLambdasAreAmbiguous()
        {
            var (chosen, ambiguous) = PatchResolutionLogic.ResolveLambdaMethod(
                typeof(FakeLoaderWithTwoOuterLambdas),
                "Load",
                1,
                new[] { "Pattern" });

            Assert.Null(chosen);
            Assert.Equal(2, ambiguous.Count);
        }

        [Fact]
        public void PickBestBySignature_PrefersExactTypeMatchAndRespectsExactFlag()
        {
            MethodInfo[] methods = typeof(FakeSignatureOverloads).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            MethodInfo? best = PatchResolutionLogic.PickBestBySignature(methods, 1, new[] { "Pattern" }, exactTypeNames: false);
            Assert.NotNull(best);
            Assert.Equal(typeof(Pattern), best!.GetParameters()[0].ParameterType);

            MethodInfo? loaderOnly = methods[0].GetParameters()[0].ParameterType == typeof(PatternLoader) ? methods[0] : methods[1];
            Assert.Equal(-1, PatchResolutionLogic.ScoreSignature(loaderOnly, 1, new[] { "Pattern" }, exactTypeNames: true));
            Assert.Equal(1, PatchResolutionLogic.ScoreSignature(loaderOnly, 1, new[] { "Pattern" }, exactTypeNames: false));
        }

        [Fact]
        public void FindDispatchTableMismatches_ConsistentTable_ReturnsEmpty()
        {
            var specs = new[] { ("A.Play", true), ("A.Set", false) };
            var handlers = new System.Collections.Generic.Dictionary<string, bool> { ["A.Play"] = true, ["A.Set"] = false };
            Assert.Empty(PatchResolutionLogic.FindDispatchTableMismatches(specs, handlers, new[] { "A.Play" }));
        }

        [Fact]
        public void FindDispatchTableMismatches_ReportsEveryKindOfDrift()
        {
            var specs = new[] { ("A.Play", true), ("A.Set", true), ("A.NoHandler", false), ("A.Play", true) };
            var handlers = new System.Collections.Generic.Dictionary<string, bool>
            {
                ["A.Play"] = true,
                ["A.Set"] = false,
                ["A.Orphan"] = false,
            };

            var problems = PatchResolutionLogic.FindDispatchTableMismatches(specs, handlers, new[] { "A.Ghost" });

            Assert.Contains(problems, p => p.Contains("중복") && p.Contains("A.Play"));
            Assert.Contains(problems, p => p.Contains("단계 불일치") && p.Contains("A.Set"));
            Assert.Contains(problems, p => p.Contains("매핑 누락") && p.Contains("A.NoHandler"));
            Assert.Contains(problems, p => p.Contains("PatchSpec 없는 핸들러") && p.Contains("A.Orphan"));
            Assert.Contains(problems, p => p.Contains("포커스") && p.Contains("A.Ghost"));
            Assert.Equal(5, problems.Count);
        }

        private enum EJudgements { BLUE }

        private sealed class FakeJudgementExtension
        {
            private EJudgements FromTimeDiffernce(float noteTiming, float patternTime, out float judgeTiming)
            {
                judgeTiming = noteTiming - patternTime;
                return EJudgements.BLUE;
            }
        }

        // 회귀 방지(2026-11-19): 실제 게임의 FromTimeDiffernce/TryJudgeHead는 인스턴스 메서드다.
        // Static 전용 플래그로 찾으면 조용히 실패하므로 JudgeAllPerfectPatch는 Instance|Static을 함께 넘긴다.
        [Fact]
        public void ResolveMethodByShortSignature_InstanceJudgeMethod_RequiresInstanceFlag()
        {
            var expected = new[] { ("Single", false), ("Single", false), ("Single", true) };
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;

            var (staticOnly, _) = PatchResolutionLogic.ResolveMethodByShortSignature(
                typeof(FakeJudgementExtension), any | BindingFlags.Static,
                new[] { "FromTimeDiffernce" }, "TimeDiffer", "EJudgements", expected);
            var (both, reason) = PatchResolutionLogic.ResolveMethodByShortSignature(
                typeof(FakeJudgementExtension), any | BindingFlags.Static | BindingFlags.Instance,
                new[] { "FromTimeDiffernce" }, "TimeDiffer", "EJudgements", expected);

            Assert.Null(staticOnly);
            Assert.NotNull(both);
            Assert.Equal("FromTimeDiffernce", both!.Name);
            Assert.Null(reason);
        }

        // ── 타입 개명 폴백(FindUniqueMethodAcrossTypes) ──
        private sealed class ITravelResultData { }

        // Il2CppInterop은 IL2CPP 인터페이스를 일반 클래스로 만든다. 이름으로 흉내 내고 isEligibleType으로 거른다.
        private class ITrackRecordModuleLike
        {
            public virtual void SaveTrackRecord(ITravelResultData result) { }
        }

        private sealed class RenamedTrackRecordModule
        {
            public void SaveTrackRecord(ITravelResultData result) { }
            public void SaveTrackRecord(ITravelResultData result, int extra) { }
            public void Save() { }
        }

        private sealed class SecondRecordModule
        {
            public void SaveRecord(ITravelResultData result) { }
        }

        private sealed class UnrelatedSaver
        {
            public void SaveTrackRecord(OtherArg arg) { }
        }

        private static readonly string[] SaveNames = { "SaveTrackRecord", "SaveRecord" };

        [Fact]
        public void FindUniqueMethodAcrossTypes_PicksUniqueConcreteMatch_SkippingIneligibleAndWrongSignature()
        {
            var (chosen, candidates) = PatchResolutionLogic.FindUniqueMethodAcrossTypes(
                new[] { typeof(ITrackRecordModuleLike), typeof(RenamedTrackRecordModule), typeof(UnrelatedSaver) },
                SaveNames, 1, new[] { "ITravelResultData" },
                t => t != typeof(ITrackRecordModuleLike));

            Assert.Single(candidates);
            Assert.NotNull(chosen);
            Assert.Equal(typeof(RenamedTrackRecordModule), chosen!.DeclaringType);
            Assert.Single(chosen.GetParameters());
        }

        [Fact]
        public void FindUniqueMethodAcrossTypes_Ambiguous_ReturnsNullWithAllCandidates()
        {
            var (chosen, candidates) = PatchResolutionLogic.FindUniqueMethodAcrossTypes(
                new[] { typeof(RenamedTrackRecordModule), typeof(SecondRecordModule) },
                SaveNames, 1, new[] { "ITravelResultData" },
                _ => true);

            Assert.Null(chosen);
            Assert.Equal(2, candidates.Count);
        }

        [Fact]
        public void FindUniqueMethodAcrossTypes_EligibilityThrows_TreatedAsIneligible()
        {
            var (chosen, candidates) = PatchResolutionLogic.FindUniqueMethodAcrossTypes(
                new[] { typeof(RenamedTrackRecordModule) },
                SaveNames, 1, new[] { "ITravelResultData" },
                _ => throw new System.InvalidOperationException("class ptr lookup failed"));

            Assert.Null(chosen);
            Assert.Empty(candidates);
        }

        [Fact]
        public void TryParseLambdaName_AndPickByNamespaceAffinity_HandleEmptyInputsSafely()
        {
            Assert.False(PatchResolutionLogic.TryParseLambdaName(string.Empty, out string owner));
            Assert.Equal(string.Empty, owner);
            Assert.Equal(-1, PatchResolutionLogic.PickByNamespaceAffinity(string.Empty, new[] { "A.B.C" }));
            Assert.Equal(-1, PatchResolutionLogic.PickByNamespaceAffinity("A.B.C", System.Array.Empty<string>()));
        }

        private class FakeBaseTarget
        {
            public void Listen(OtherArg a) { }
        }

        private sealed class FakeDerivedTarget : FakeBaseTarget
        {
            public new void Listen(OtherArg a) { }
        }

        private sealed class FakeDepth2Outer
        {
            private sealed class __c__DisplayClass1_0
            {
                private sealed class _Play_d__3
                {
                    private void _Load_b__7_0(Pattern p) { }
                }
            }
        }

        private interface IUnlockItem { }
        private sealed class FakeOtherUnlock { }
        private class FakeUnlockModuleBase
        {
            public bool IsUnlocked(IUnlockItem item) => false;
        }
        private sealed class FakeUnlockModuleDerived : FakeUnlockModuleBase
        {
            public new bool IsUnlocked(IUnlockItem item) => false;
            public bool IsUnlocked(FakeOtherUnlock other) => false;
            public bool IsUnlocked(IUnlockItem item, int mode) => false;
        }
        private sealed class FakeAmbiguousUnlockModule
        {
            public bool IsUnlocked(OtherArg a) => false;
            public bool IsUnlocked(Pattern p) => false;
        }

        [Fact]
        public void ScoreSignature_RejectsExtraExpectedTypeNamesBeyondParamCount()
        {
            MethodInfo method = typeof(FakeByRefTarget).GetMethod(nameof(FakeByRefTarget.ExactTarget))!;
            Assert.Equal(-1, PatchResolutionLogic.ScoreSignature(method, 1, new[] { "Pattern", "Extra" }, exactTypeNames: false));
        }

        [Fact]
        public void PickBestBySignature_PrefersDeclaredTypeOnEqualScore()
        {
            MethodInfo[] methods = typeof(FakeDerivedTarget).GetMethods(BindingFlags.Public | BindingFlags.Instance);
            MethodInfo? best = PatchResolutionLogic.PickBestBySignature(
                methods.Where(m => m.Name == "Listen"),
                1,
                System.Array.Empty<string>(),
                exactTypeNames: false,
                declaringType: typeof(FakeDerivedTarget));

            Assert.NotNull(best);
            Assert.Equal(typeof(FakeDerivedTarget), best!.DeclaringType);
        }

        [Fact]
        public void ResolveLambdaMethod_FindsDepth2StateMachineLambda()
        {
            var (chosen, _) = PatchResolutionLogic.ResolveLambdaMethod(
                typeof(FakeDepth2Outer),
                "Load",
                1,
                new[] { "Pattern" });

            Assert.NotNull(chosen);
            Assert.Equal("_Load_b__7_0", chosen!.Name);
        }

        [Fact]
        public void NormalizeMemberStem_AndCollectionMatching_WorkAsExpected()
        {
            Assert.Equal("player", PatchResolutionLogic.NormalizeMemberStem("_player"));
            Assert.Equal("player", PatchResolutionLogic.NormalizeMemberStem("m_player"));
            Assert.Equal("Player", PatchResolutionLogic.NormalizeMemberStem("Player"));
            Assert.True(PatchResolutionLogic.MatchesCollectionElementShortName(typeof(Pattern[]), "Pattern"));
            Assert.True(PatchResolutionLogic.MatchesCollectionElementShortName(typeof(System.Collections.Generic.List<Pattern>), "Pattern"));
        }

        [Fact]
        public void ResolveUnlockMethodCandidate_PrefersDeclaredAndExpectedParam_AndRefusesTrueAmbiguity()
        {
            var (chosen, reason, ambiguous, _) = PatchResolutionLogic.ResolveUnlockMethodCandidate(
                typeof(FakeUnlockModuleDerived),
                "IsUnlocked",
                typeof(bool),
                preferredParamCount: 1,
                expectedFirstParamShortName: "IUnlockItem");

            Assert.NotNull(chosen);
            Assert.Null(reason);
            Assert.False(ambiguous);
            Assert.Equal(typeof(FakeUnlockModuleDerived), chosen!.DeclaringType);
            Assert.Equal("IUnlockItem", chosen.GetParameters()[0].ParameterType.Name);

            var (ambigMethod, _, isAmbiguous, count) = PatchResolutionLogic.ResolveUnlockMethodCandidate(
                typeof(FakeAmbiguousUnlockModule),
                "IsUnlocked",
                typeof(bool),
                preferredParamCount: 1,
                expectedFirstParamShortName: "IUnlockItem");

            Assert.Null(ambigMethod);
            Assert.True(isAmbiguous);
            Assert.Equal(2, count);
        }

        private class MetaBase { }
        private sealed class Meta : MetaBase, IMetaMarker { }
        private interface IMetaMarker { }

        private sealed class ExactAndWideCtors
        {
            public ExactAndWideCtors(object wide) { }
            public ExactAndWideCtors(Meta exact) { }
            public ExactAndWideCtors(int unrelated) { }
        }

        private sealed class WideningCtors
        {
            public WideningCtors(object wide) { }
            public WideningCtors(MetaBase narrower) { }
            public WideningCtors(Meta a, int b) { }
        }

        private sealed class AmbiguousCtors
        {
            public AmbiguousCtors(MetaBase viaBase) { }
            public AmbiguousCtors(IMetaMarker viaInterface) { }
        }

        private static ConstructorInfo? PickFor<T>(System.Type argType) =>
            PatchResolutionLogic.PickSingleArgumentConstructor(typeof(T).GetConstructors(), argType);

        [Fact]
        public void PickSingleArgumentConstructor_PrefersExactThenMostSpecific()
        {
            Assert.Equal(typeof(Meta), PickFor<ExactAndWideCtors>(typeof(Meta))!.GetParameters()[0].ParameterType);
            Assert.Equal(typeof(MetaBase), PickFor<WideningCtors>(typeof(Meta))!.GetParameters()[0].ParameterType);
        }

        [Fact]
        public void PickSingleArgumentConstructor_ReturnsNullWhenAmbiguousOrMissing_AndAcceptsSoleWideCandidate()
        {
            Assert.Null(PickFor<AmbiguousCtors>(typeof(Meta)));
            // 받을 수 있는 생성자가 object 하나뿐이면 그것이 가장 구체적인 후보다.
            Assert.Equal(typeof(object), PickFor<ExactAndWideCtors>(typeof(OtherArg))!.GetParameters()[0].ParameterType);
            Assert.Null(PickFor<AmbiguousCtors>(typeof(OtherArg)));
        }

        private enum CompiledEnum { None, Blue = 3 }
        private enum OtherEnum { None, Blue = 3 }

        [Theory]
        [InlineData(typeof(CompiledEnum), "Blue", 3, null)]
        [InlineData(typeof(CompiledEnum), "Blue", 0, "값이 바뀌었습니다(0 -> 3)")]
        [InlineData(typeof(CompiledEnum), "Gold", 3, "Gold 이(가) 없습니다")]
        [InlineData(typeof(OtherEnum), "Blue", 3, "인터롭 타입")]
        public void DescribeEnumMismatch_ReportsEveryDifference(System.Type runtimeEnum, string member, int expected, string? reason)
        {
            string? actual = PatchResolutionLogic.DescribeEnumMismatch(runtimeEnum, typeof(CompiledEnum), member, expected);
            if (reason is null) Assert.Null(actual);
            else Assert.Contains(reason, actual);
        }

        [Fact]
        public void FindDispatchTableMismatches_DetectsDuplicatesMissingHandlersPhaseAndOrphans()
        {
            var specs = new[]
            {
                ("A.Load", true),
                ("A.Load", true),
                ("B.Show", false),
                ("C.MissingHandler", true),
            };
            var handlers = new System.Collections.Generic.Dictionary<string, bool>
            {
                ["A.Load"] = true,
                ["B.Show"] = true,
                ["D.OrphanHandler"] = false,
            };
            var focused = new[] { "A.Load", "E.OrphanFocused" };

            var problems = PatchResolutionLogic.FindDispatchTableMismatches(specs, handlers, focused);

            Assert.Contains(problems, p => p.Contains("중복") && p.Contains("A.Load"));
            Assert.Contains(problems, p => p.Contains("단계 불일치") && p.Contains("B.Show"));
            Assert.Contains(problems, p => p.Contains("핸들러 없음") && p.Contains("C.MissingHandler"));
            Assert.Contains(problems, p => p.Contains("PatchSpec 없는 핸들러") && p.Contains("D.OrphanHandler"));
            Assert.Contains(problems, p => p.Contains("PatchSpec 없는 포커스") && p.Contains("E.OrphanFocused"));
        }

        private sealed class FakeOuterForNested
        {
            public sealed class _Load_d__5 { }
            public sealed class Hold__Info { }
            public sealed class INNER_ResultData { }
            public sealed class AmbiguousItemOne { }
            public sealed class AmbiguousItemTwo { }
        }

        [Fact]
        public void IsCompilerGeneratedClosureType_RequiresDigitsAfterStateMachineMarker()
        {
            Assert.True(PatchResolutionLogic.IsCompilerGeneratedClosureType(typeof(FakeOuterForNested._Load_d__5)));
            Assert.False(PatchResolutionLogic.IsCompilerGeneratedClosureType(typeof(FakeOuterForNested.Hold__Info)));
        }

        [Fact]
        public void ResolveNestedType_ExactFallbackAndAmbiguousBehavior()
        {
            var (exact, exactFallback) = PatchResolutionLogic.ResolveNestedType(typeof(FakeOuterForNested), "INNER_ResultData", "Result");
            Assert.Equal(typeof(FakeOuterForNested.INNER_ResultData), exact);
            Assert.False(exactFallback);

            var (fallback, usedFallback) = PatchResolutionLogic.ResolveNestedType(typeof(FakeOuterForNested), "OldResult", "Result");
            Assert.Equal(typeof(FakeOuterForNested.INNER_ResultData), fallback);
            Assert.True(usedFallback);

            var (ambiguous, ambigFallback) = PatchResolutionLogic.ResolveNestedType(typeof(FakeOuterForNested), "Missing", "AmbiguousItem");
            Assert.Null(ambiguous);
            Assert.False(ambigFallback);
        }
    }
}
