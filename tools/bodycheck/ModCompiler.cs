using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>모드 소스를 공개 NuGet 참조(와 있으면 게임 인터롭)에 대고 메모리에서 컴파일한다.</summary>
internal sealed class ModCompiler
{
    private readonly string _packages = NuGetPackageRoot();
    private readonly List<string> _references;

    public ModCompiler(string? interopDir)
    {
        _references = new List<string>
        {
            PackageDll("lavagang.melonloader", "0.7.3", "MelonLoader.dll"),
            PackageDll("harmonyx", "2.10.2", "0Harmony.dll"),
            PackageDll("il2cppinterop.runtime", "1.5.1", "Il2CppInterop.Runtime.dll"),
            PackageDll("il2cppinterop.common", "1.5.1", "Il2CppInterop.Common.dll"),
        };
        if (interopDir is null) return;
        if (!Directory.Exists(interopDir)) throw new DirectoryNotFoundException("인터롭 폴더 없음: " + interopDir);
        _references.AddRange(Directory.GetFiles(interopDir, "*.dll"));
    }

    /// <param name="netVersion">.NET 참조 어셈블리 패키지 버전(6.0.36 등)</param>
    public (CSharpCompilation Compilation, ImmutableArray<Diagnostic> Errors) Compile(List<(string Path, string Text)> sources, string netVersion)
    {
        int major = int.Parse(netVersion.Split('.')[0]);
        var symbols = new List<string> { "RELEASE", "NET", "NETCOREAPP", "NETCOREAPP3_1_OR_GREATER", $"NET{major}_0" };
        for (int v = 5; v <= major; v++) symbols.Add($"NET{v}_0_OR_GREATER");

        var parse = new CSharpParseOptions(BodyCheckConfig.LanguageVersion, preprocessorSymbols: symbols);
        var trees = sources.Select(s => CSharpSyntaxTree.ParseText(s.Text, parse, s.Path));
        var references = RefPack(netVersion).Concat(_references).Select(p => MetadataReference.CreateFromFile(p));
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable,
            allowUnsafe: BodyCheckConfig.AllowUnsafe,
            optimizationLevel: OptimizationLevel.Release);
        var compilation = CSharpCompilation.Create("ModBody", trees, references, options);
        return (compilation, compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToImmutableArray());
    }

    private static string NuGetPackageRoot()
    {
        string? root = typeof(ModCompiler).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "NuGetPackageRoot")?.Value;
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            root = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                   ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        return root;
    }

    private IEnumerable<string> RefPack(string version)
    {
        string[] parts = version.Split('.');
        string tfm = parts.Length >= 2 ? $"net{parts[0]}.{parts[1]}" : "net" + version;
        string dir = Path.Combine(_packages, "microsoft.netcore.app.ref", version, "ref", tfm);
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException("참조 어셈블리 없음(복원 필요): " + dir);
        return Directory.GetFiles(dir, "*.dll");
    }

    private string PackageDll(string id, string version, string dll)
    {
        string lib = Path.Combine(_packages, id, version, "lib");
        if (!Directory.Exists(lib)) throw new DirectoryNotFoundException("패키지 없음(복원 필요): " + lib);
        // net6.0 > netstandard2.1 > netstandard2.0 순으로 고른다.
        foreach (string tfm in new[] { "net6.0", "netstandard2.1", "netstandard2.0" })
        {
            string p = Path.Combine(lib, tfm, dll);
            if (File.Exists(p)) return p;
        }
        var any = Directory.GetFiles(lib, dll, SearchOption.AllDirectories).FirstOrDefault();
        return any ?? throw new FileNotFoundException($"{id} {version}에 {dll} 없음");
    }
}
