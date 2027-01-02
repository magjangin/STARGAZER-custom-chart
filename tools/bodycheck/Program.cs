// 모드 본체 net6.0 컴파일 검사 (게임 DLL 불필요)
//
// 왜: CI는 순수 모듈 단위 테스트(net8.0)만 돌리고 모드 본체(net6.0 + 게임 인터롭 참조)는 빌드하지 못한다.
//     그래서 .NET 7+ 전용 API(예: Stopwatch.GetElapsedTime), 모드 내부 타입 오타, 문법 오류처럼
//     "게임 DLL과 무관한" 본체 컴파일 오류도 게임이 있는 PC에서 빌드할 때까지 드러나지 않았다.
//
// 어떻게:
//   1) 모드 소스를 모드 csproj와 같은 설정(BodyCheckConfig.cs)으로 net6.0 참조 어셈블리 + 공개 NuGet의
//      MelonLoader/HarmonyX/Il2CppInterop 에 대고 컴파일한다.
//   2) 같은 소스를 net8.0 참조 어셈블리로도 한 번 더 컴파일한다.
//   3) net6에서만 나는 오류 = .NET 7+ 전용 API 사용 → 보고.
//      양쪽 다 나는 오류 중 게임 인터롭이 없어서 생기는 것(MissingGameSymbols.cs)은 거른다.
//      그 밖의 오류(모드 자체 타입의 멤버 오타, 형식 불일치, 문법 오류 등)는 보고.
//   Roslyn은 오류 형식(못 찾은 게임 타입)이 낀 식에서 연쇄 오류를 내지 않으므로, 게임 타입을 거치지 않는
//   코드만 실제로 검사된다.
//
// 한계(추정 포함):
//   - 게임 타입의 멤버 이름/시그니처가 맞는지는 볼 수 없다(인터롭이 없음). 그건 게임이 있는 PC의 로컬 빌드와 실기 몫.
//   - 모드 코드가 존재하지 않는 BCL 타입을 쓰면(오타) "심볼 못 찾음"으로 분류돼 걸러질 수 있다.
//     단, net8에는 있는 이름이면 net6 전용 오류로 잡힌다.
//   - NuGet의 MelonLoader/Il2CppInterop 버전은 게임 폴더의 것과 미세하게 다를 수 있다.
//
// 사용: dotnet run --project tools/bodycheck -c Release -- [저장소 루트] [--interop <Il2CppAssemblies 폴더>] [--self-test]
//   --interop 를 주면 게임 인터롭도 참조에 넣고 모든 오류를 보고한다(로컬 전체 검사).
//   --self-test 는 일부러 깨뜨린 코드 조각을 섞어 검사기가 그것을 잡는지 확인한다.
// 종료 코드: 0 = 통과, 1 = 보고할 오류 있음, 2 = 실행 오류(참조 못 찾음 등)
//
// STARTRAIL과 STARGAZER 레포가 BodyCheckConfig.cs를 뺀 세 파일을 똑같이 쓴다. 한쪽을 고치면 다른 쪽에도 그대로 옮길 것.

using Microsoft.CodeAnalysis;

internal static class Program
{
    private const string Net6Only = "net6 전용(.NET 7+ API)";
    private const string CompileError = "컴파일 오류";
    private const string SelfTestNet7Path = "<self-test:net7-api>";
    private const string SelfTestTypoPath = "<self-test:typo>";
    private const string SelfTestGamePath = "<self-test:game-type>";

    private static readonly (string Path, string Text)[] SelfTestSources =
    {
        // .NET 7+ 전용 API (STARGAZER Dead End 17과 같은 실수)
        (SelfTestNet7Path, "namespace BodyCheckSelfTest { static class A { static double M(long t) => System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds; } }"),
        // 모드 자체 타입의 없는 멤버 호출
        (SelfTestTypoPath, "namespace BodyCheckSelfTest { static class B { static int Real() => 1; static int M() => Reall(); } }"),
        // 게임 타입 사용은 걸러져야 한다
        (SelfTestGamePath, BodyCheckConfig.SelfTestGameSource),
    };

    private sealed record Options(string Repo, string? Interop, bool SelfTest);

    private static int Main(string[] args)
    {
        try { return Run(ParseArguments(args)); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[bodycheck] 실행 오류: " + ex);
            return 2;
        }
    }

    private static Options ParseArguments(string[] args)
    {
        string? repo = null, interop = null;
        bool selfTest = false;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--interop")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("--interop 뒤에 Il2CppAssemblies 폴더 경로가 필요합니다.");
                interop = args[++i];
            }
            else if (arg == "--self-test") selfTest = true;
            else if (arg.StartsWith('-')) throw new ArgumentException("알 수 없는 옵션: " + arg);
            else if (repo is null) repo = arg;
            else throw new ArgumentException("예상치 못한 인자: " + arg);
        }
        if (selfTest && interop is not null)
            throw new ArgumentException("--interop와 --self-test는 함께 쓸 수 없습니다.");
        return new Options(repo ?? FindRepoRoot(), interop, selfTest);
    }

    private static int Run(Options options)
    {
        var sources = ReadSources(options.Repo);
        int fileCount = sources.Count;
        if (BodyCheckConfig.ImplicitUsings.Length > 0)
            sources.Add(("<implicit-usings>", string.Join("\n", BodyCheckConfig.ImplicitUsings.Select(u => $"global using global::{u};"))));
        if (options.SelfTest) sources.AddRange(SelfTestSources);

        var compiler = new ModCompiler(options.Interop);
        var net6 = compiler.Compile(sources, "6.0.36");
        var net8Keys = new HashSet<string>(compiler.Compile(sources, "8.0.11").Errors.Select(Key));

        var missing = new MissingGameSymbols(net6.Compilation);
        var report = new List<(string Kind, Diagnostic D)>();
        foreach (var d in net6.Errors)
        {
            if (!net8Keys.Contains(Key(d))) report.Add((Net6Only, d));
            else if (options.Interop is not null || !missing.Explains(d)) report.Add((CompileError, d));
        }

        Console.WriteLine($"[bodycheck] 소스 {fileCount}개, 참조: net6.0 + MelonLoader/HarmonyX/Il2CppInterop" +
                          (options.Interop is not null ? " + 게임 인터롭" : " (게임 인터롭 없음)"));
        if (options.Interop is null) Console.WriteLine("[bodycheck] " + missing.Summary);
        foreach (var (kind, d) in report.OrderBy(r => PathOf(r.D)).ThenBy(r => r.D.Location.GetMappedLineSpan().StartLinePosition.Line))
            Console.WriteLine($"  [{kind}] {Where(d)}: {d.Id} {d.GetMessage()}");

        if (options.SelfTest) return JudgeSelfTest(report);
        Console.WriteLine(report.Count == 0
            ? "[bodycheck] 통과: 게임 DLL과 무관한 본체 컴파일 오류 없음"
            : $"[bodycheck] 실패: 오류 {report.Count}건");
        return report.Count == 0 ? 0 : 1;
    }

    /// <summary>자체 검사 조각이 기대대로 잡혔는지 본다. 실제 소스의 오류는 이미 위에 출력됐다.</summary>
    private static int JudgeSelfTest(List<(string Kind, Diagnostic D)> report)
    {
        bool net7Caught = report.Any(r => PathOf(r.D) == SelfTestNet7Path && r.Kind == Net6Only);
        bool typoCaught = report.Any(r => PathOf(r.D) == SelfTestTypoPath && r.Kind == CompileError);
        bool gameIgnored = report.All(r => PathOf(r.D) != SelfTestGamePath);
        Console.WriteLine($"[bodycheck] 자체 검사: .NET 7+ API {(net7Caught ? "잡음" : "놓침")}, 모드 타입 오타 {(typoCaught ? "잡음" : "놓침")}, 게임 타입 사용 {(gameIgnored ? "거름" : "잘못 보고")}");
        bool realErrors = report.Any(r => !PathOf(r.D).StartsWith("<self-test", StringComparison.Ordinal));
        return net7Caught && typoCaught && gameIgnored && !realErrors ? 0 : 1;
    }

    private static List<(string Path, string Text)> ReadSources(string repo)
    {
        string modDir = Path.Combine(repo, BodyCheckConfig.ModFolder);
        if (!Directory.Exists(modDir)) throw new DirectoryNotFoundException("모드 폴더 없음: " + modDir);
        return Directory.EnumerateFiles(modDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsBuildOutput(Path.GetRelativePath(modDir, f)))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Path.GetRelativePath(repo, f).Replace('\\', '/'), File.ReadAllText(f)))
            .ToList();
    }

    private static bool IsBuildOutput(string relativePath)
        => relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).SkipLast(1)
            .Any(s => s.Equals("obj", StringComparison.OrdinalIgnoreCase) || s.Equals("bin", StringComparison.OrdinalIgnoreCase));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(Environment.CurrentDirectory);
        while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, BodyCheckConfig.ModFolder)) && Directory.Exists(Path.Combine(dir.FullName, "tools"))))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("저장소 루트를 찾지 못함. 경로를 인자로 주세요.");
    }

    private static string PathOf(Diagnostic d) => d.Location.GetMappedLineSpan().Path;

    private static string Key(Diagnostic d) => d.Id + "|" + Where(d);

    private static string Where(Diagnostic d)
    {
        var start = d.Location.GetMappedLineSpan().StartLinePosition;
        return $"{PathOf(d)}:{start.Line + 1}:{start.Character + 1}";
    }
}
