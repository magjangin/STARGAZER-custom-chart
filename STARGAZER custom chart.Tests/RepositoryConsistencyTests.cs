using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace STARGAZER_custom_chart.Tests
{
    // 코드 상수와 문서·버전 파일이 서로 어긋나지 않는지 본다.
    // AGENTS.md §1은 "고정 빌드를 바꾸면 GameVersionLogic 상수와 본 문서를 함께 갱신할 것"이라고 적어 두었지만
    // 사람(에이전트)이 한쪽만 고치면 런타임 [Health] 경고가 엉뚱한 빌드와 비교하게 된다. 그 약속을 테스트로 고정한다.
    // CHANGELOG 버전 제목도 릴리즈 노트를 뽑는 원천이라(tools/release.ps1) 순서·중복을 함께 확인한다.
    public sealed class RepositoryConsistencyTests
    {
        private static string RepoRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir, "AGENTS.md")) && File.Exists(Path.Combine(dir, "CHANGELOG.md")))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }

            throw new InvalidOperationException("저장소 루트(AGENTS.md + CHANGELOG.md)를 찾지 못했습니다: " + AppContext.BaseDirectory);
        }

        private static string ReadRepoFile(params string[] parts) =>
            File.ReadAllText(Path.Combine(RepoRoot(), Path.Combine(parts)));

        [Fact]
        public void AgentsMd_PinnedSteamIds_MatchGameVersionLogicConstants()
        {
            string agents = ReadRepoFile("AGENTS.md");

            Match build = Regex.Match(agents, @"\*\*Steam Build ID\*\*:\s*`(\d+)`");
            Match app = Regex.Match(agents, @"\*\*Steam App ID\*\*:\s*`(\d+)`");

            Assert.True(build.Success, "AGENTS.md에서 Steam Build ID 줄을 찾지 못했습니다.");
            Assert.True(app.Success, "AGENTS.md에서 Steam App ID 줄을 찾지 못했습니다.");
            Assert.Equal(GameVersionLogic.PinnedSteamBuildId, build.Groups[1].Value);
            Assert.Equal(GameVersionLogic.SteamAppId, app.Groups[1].Value);
        }

        [Fact]
        public void Changelog_VersionHeadings_AreUniqueStrictlyDescending_AndTopMatchesCsproj()
        {
            string changelog = ReadRepoFile("CHANGELOG.md");
            var versions = new List<Version>();
            foreach (Match match in Regex.Matches(changelog, @"(?m)^## \[(\d+\.\d+\.\d+)\]"))
            {
                versions.Add(Version.Parse(match.Groups[1].Value));
            }

            Assert.NotEmpty(versions);
            for (int i = 1; i < versions.Count; i++)
            {
                Assert.True(versions[i - 1] > versions[i], $"CHANGELOG 버전 순서가 잘못됐습니다: {versions[i - 1]} 다음에 {versions[i]}");
            }

            XDocument csproj = XDocument.Parse(ReadRepoFile("STARGAZER custom chart", "STARGAZER custom chart.csproj"));
            string? csprojVersion = null;
            foreach (XElement element in csproj.Descendants())
            {
                if (element.Name.LocalName == "Version" && !string.IsNullOrWhiteSpace(element.Value))
                {
                    csprojVersion = element.Value.Trim();
                    break;
                }
            }

            Assert.NotNull(csprojVersion);
            Assert.Equal(Version.Parse(csprojVersion!), versions[0]);

            string asmInfo = ReadRepoFile("STARGAZER custom chart", "Properties", "AssemblyInfo.cs");
            Match melonInfo = Regex.Match(asmInfo, @"MelonInfo\(\s*typeof\([^)]*\)\s*,\s*""[^""]*""\s*,\s*""(\d+\.\d+\.\d+)""");
            Assert.True(melonInfo.Success, "Properties/AssemblyInfo.cs에서 MelonInfo 버전을 찾지 못했습니다.");
            Assert.Equal(csprojVersion, melonInfo.Groups[1].Value);
        }

        [Fact]
        public void RuntimeSrc_DoesNotUseSystemLinq()
        {
            string srcDir = Path.Combine(RepoRoot(), "STARGAZER custom chart", "src");
            foreach (string file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
            {
                string content = File.ReadAllText(file);
                Assert.DoesNotMatch(@"(?m)^\s*using\s+System\.Linq\s*;", content);
            }
        }

        [Fact]
        public void AgentsMd_HandoverLinks_ExistAndGameEnvironmentMatchesConstants()
        {
            string root = RepoRoot();
            string agents = ReadRepoFile("AGENTS.md");
            foreach (Match match in Regex.Matches(agents, @"\]\(([^)#]+\.md)\)"))
            {
                string relPath = match.Groups[1].Value;
                if (relPath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string fullPath = Path.Combine(root, relPath.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(fullPath), $"AGENTS.md 링크 대상 파일이 존재하지 않습니다: {relPath}");
            }

            string gameEnv = ReadRepoFile("docs", "handover", "game-environment.md");
            Match build = Regex.Match(gameEnv, @"\*\*Steam Build ID\*\*:\s*`(\d+)`");
            Match app = Regex.Match(gameEnv, @"\*\*Steam App ID\*\*:\s*`(\d+)`");
            Assert.True(build.Success, "docs/handover/game-environment.md에서 Steam Build ID 줄을 찾지 못했습니다.");
            Assert.True(app.Success, "docs/handover/game-environment.md에서 Steam App ID 줄을 찾지 못했습니다.");
            Assert.Equal(GameVersionLogic.PinnedSteamBuildId, build.Groups[1].Value);
            Assert.Equal(GameVersionLogic.SteamAppId, app.Groups[1].Value);
        }

        // Dead End를 추가할 때마다 AGENTS.md·docs/README.md 색인의 "Dead Ends 1~N"을 손으로 고쳐 왔고, 실제로 범위가
        // 뒤처진 적이 있다(v1.3.19에서 1~24로 동기화). 번호가 1부터 빠짐없이 이어지는지와 색인의 N이 마지막 번호인지 본다.
        [Fact]
        public void DeadEnds_NumberingIsContiguous_AndIndexRangesMatch()
        {
            string deadEnds = ReadRepoFile("docs", "handover", "dead-ends.md");
            var numbers = new List<int>();
            foreach (Match match in Regex.Matches(deadEnds, @"(?m)^(\d+)\. \*\*"))
            {
                numbers.Add(int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            }

            Assert.NotEmpty(numbers);
            for (int i = 0; i < numbers.Count; i++)
            {
                Assert.True(numbers[i] == i + 1, $"dead-ends.md 번호가 이어지지 않습니다: {i + 1}번 자리에 {numbers[i]}");
            }

            int last = numbers[numbers.Count - 1];
            foreach (string[] indexFile in new[] { new[] { "AGENTS.md" }, new[] { "docs", "README.md" } })
            {
                string text = ReadRepoFile(indexFile);
                Match range = Regex.Match(text, @"Dead Ends 1~(\d+)");
                string label = string.Join("/", indexFile);
                Assert.True(range.Success, $"{label}에서 'Dead Ends 1~N' 색인을 찾지 못했습니다.");
                Assert.True(range.Groups[1].Value == last.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    $"{label}의 Dead Ends 범위(1~{range.Groups[1].Value})가 dead-ends.md 마지막 번호({last})와 다릅니다.");
            }
        }
    }
}
