using Microsoft.CodeAnalysis.CSharp;

/// <summary>이 레포의 모드 csproj와 맞춰야 하는 값. 나머지 세 파일은 두 레포가 똑같이 쓴다.</summary>
internal static class BodyCheckConfig
{
    public const string ModFolder = "STARGAZER custom chart";
    public const LanguageVersion LanguageVersion = Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest;
    public const bool AllowUnsafe = false;

    // 모드 csproj가 ImplicitUsings=disable 이라 넣지 않는다(넣으면 본체 빌드에서만 나는 using 누락을 놓친다).
    public static readonly string[] ImplicitUsings = Array.Empty<string>();

    /// <summary>자체 검사용: 게임 타입을 쓰는 정상 코드. 인터롭이 없어도 오류로 보고되면 안 된다.</summary>
    public const string SelfTestGameSource = "using Il2CppStargazer.Play; namespace BodyCheckSelfTest { static class C { static object M(StargazerNote p) => p.Something(); } }";
}
