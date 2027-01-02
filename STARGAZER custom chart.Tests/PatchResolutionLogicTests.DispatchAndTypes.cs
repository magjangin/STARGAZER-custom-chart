using System.Reflection;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    public sealed partial class PatchResolutionLogicTests
    {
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
