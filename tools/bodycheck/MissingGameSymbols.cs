using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>게임 인터롭이 없어서 생긴 오류인지 가려내고, 거른 수를 센다.</summary>
internal sealed class MissingGameSymbols
{
    // 참조가 없어 심볼을 못 찾을 때 나는 오류. 게임 인터롭이 없는 CI에서는 이것들을 거른다.
    private static readonly HashSet<string> MissingSymbolIds = new()
    {
        "CS0246", // 형식 또는 네임스페이스 이름을 찾을 수 없음
        "CS0234", // 네임스페이스에 형식/네임스페이스가 없음 (using Il2CppSomeGame.Play 등)
        "CS0400", // 전역 네임스페이스에서 찾을 수 없음
        "CS0012", // 참조되지 않은 어셈블리에 정의된 형식 (MelonLoader API가 UnityEngine 형식을 노출할 때)
        "CS0138", // using 지시문이 형식을 가리킴 — 못 찾은 이름과 겹칠 때
        "CS0518", // 미리 정의된 형식이 없음 (Il2CppInterop이 끌어오는 형식 등)
        "CS0616", // 특성 클래스가 아님 — 못 찾은 특성 형식에서 연쇄
    };

    // 형식 변환 오류. 원본 형식이 못 찾은 게임 형식이면 연쇄 오류로 본다(IsTainted).
    private static readonly HashSet<string> ConversionErrorIds = new() { "CS1503", "CS0029", "CS0266", "CS1662" };

    // 형식 머리(상속·구현)에서 나는 오류. 바깥 형식의 상속 계층에 못 찾은 형식이 있으면 연쇄 오류로 본다.
    private static readonly HashSet<string> InheritanceErrorIds = new() { "CS0115", "CS0508", "CS0534", "CS0535", "CS0539", "CS0738" };

    private readonly CSharpCompilation _compilation;
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = new();
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private int _notFound, _tainted;

    public MissingGameSymbols(CSharpCompilation compilation) => _compilation = compilation;

    public string Summary => $"게임 인터롭이 없어 거른 오류: '심볼 못 찾음' {_notFound}건(이름 {_names.Count}종), 게임 형식이 낀 문장의 연쇄 오류 {_tainted}건";

    public bool Explains(Diagnostic d)
    {
        bool missing = MissingSymbolIds.Contains(d.Id);
        // `SixtarGlobal.X` 처럼 못 찾은 이름이 멤버 접근의 왼쪽이면 게임 정적 형식으로 본다(CS0103으로 나옴).
        if (missing || IsUnknownTypeReceiver(d))
        {
            _notFound++;
            if (!missing || d.Id is "CS0246" or "CS0234") _names.Add(FirstQuoted(d.GetMessage()));
            return true;
        }
        // 못 찾은 게임 형식이 낀 문장에서 나는 연쇄 오류(예: 'Text?' == null, 오류 형식의 .Count가 LINQ 메서드 그룹으로 잡힘)
        if (!IsTainted(d)) return false;
        _tainted++;
        return true;
    }

    private static bool IsUnknownTypeReceiver(Diagnostic d)
    {
        if (d.Id != "CS0103" || d.Location.SourceTree is not { } tree) return false;
        var node = tree.GetRoot().FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true);
        return node is IdentifierNameSyntax id && id.Parent is MemberAccessExpressionSyntax ma && ma.Expression == id
               && id.Identifier.ValueText.Length > 0 && char.IsUpper(id.Identifier.ValueText[0]);
    }

    // 오류 위치를 감싸는 가장 작은 문장(중첩 문장 본문은 제외)이나 멤버 머리 부분에 못 찾은 형식이 하나라도 있으면 true.
    // 이런 문장은 게임 인터롭 없이는 바르게 검사할 수 없으므로 거른다. 같은 문장 안의 다른 실수도 함께 가려진다(한계).
    private bool IsTainted(Diagnostic d)
    {
        var tree = d.Location.SourceTree;
        if (tree == null) return false;
        if (!_models.TryGetValue(tree, out var model)) _models[tree] = model = _compilation.GetSemanticModel(tree);
        var node = tree.GetRoot().FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true);

        // 변환 오류(인자/대입)는 오류 위치의 식 자신이 못 찾은 형식이면 연쇄 오류다.
        // 예: AudioClip(게임 인터롭)이 없으면 'AudioClip?' 지역 변수를 object? 인자로 넘기는 곳이 CS1503으로 나온다.
        if (ConversionErrorIds.Contains(d.Id) && node is ExpressionSyntax && ContainsError(model.GetTypeInfo(node).Type)) return true;

        SyntaxNode anchor = node.AncestorsAndSelf().FirstOrDefault(n => n is StatementSyntax
                               or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax
                               or AttributeSyntax or ParameterSyntax or BaseTypeSyntax
                               or MemberDeclarationSyntax) ?? node;
        // 오류가 난 식 자신과 그 바깥 식은 당연히 오류 형식이므로 제외하고, 나머지(수신 식·인자·선언 형식 등)만 본다.
        var own = new HashSet<SyntaxNode>(node.AncestorsAndSelf().TakeWhile(n => n != anchor));
        var scope = anchor.DescendantNodesAndSelf(n => n == anchor
            || n is not (StatementSyntax or ArrowExpressionClauseSyntax or MemberDeclarationSyntax or AccessorListSyntax));
        if (scope.Any(n => !own.Contains(n) && UsesMissingType(model, n))) return true;

        return (anchor is BaseTypeSyntax or MemberDeclarationSyntax || InheritanceErrorIds.Contains(d.Id))
               && InheritsMissingType(model.GetEnclosingSymbol(d.Location.SourceSpan.Start)?.ContainingType ?? model.GetDeclaredSymbol(anchor) as INamedTypeSymbol);
    }

    private static bool UsesMissingType(SemanticModel model, SyntaxNode n)
    {
        if (n is VariableDeclaratorSyntax or ParameterSyntax) return SymbolContainsError(model.GetDeclaredSymbol(n));
        if (n is not ExpressionSyntax) return false; // TypeSyntax도 ExpressionSyntax다
        var type = model.GetTypeInfo(n);
        if (ContainsError(type.Type) || ContainsError(type.ConvertedType)) return true;
        var symbol = model.GetSymbolInfo(n);
        return SymbolContainsError(symbol.Symbol) || symbol.CandidateSymbols.Any(SymbolContainsError);
    }

    private static bool InheritsMissingType(INamedTypeSymbol? type)
    {
        for (var t = type; t != null; t = t.ContainingType)
        {
            for (var b = t.BaseType; b != null; b = b.BaseType)
                if (ContainsError(b)) return true;
            if (t.AllInterfaces.Any(i => ContainsError(i))) return true;
        }
        return false;
    }

    private static bool SymbolContainsError(ISymbol? s) => s switch
    {
        null => false,
        IMethodSymbol m => ContainsError(m.ReturnType) || ContainsError(m.ReceiverType) || m.Parameters.Any(p => ContainsError(p.Type)) || m.TypeArguments.Any(x => ContainsError(x)),
        IPropertySymbol p => ContainsError(p.Type) || ContainsError(p.ContainingType),
        IFieldSymbol f => ContainsError(f.Type) || ContainsError(f.ContainingType),
        ILocalSymbol l => ContainsError(l.Type),
        IParameterSymbol p => ContainsError(p.Type),
        IEventSymbol e => ContainsError(e.Type),
        ITypeSymbol t => ContainsError(t),
        _ => false,
    };

    private static bool ContainsError(ITypeSymbol? t, int depth = 0)
    {
        if (t == null || depth > 8) return false;
        if (t.TypeKind == TypeKind.Error || t is IErrorTypeSymbol) return true;
        return t switch
        {
            IArrayTypeSymbol a => ContainsError(a.ElementType, depth + 1),
            IPointerTypeSymbol p => ContainsError(p.PointedAtType, depth + 1),
            INamedTypeSymbol n => n.TypeArguments.Any(x => ContainsError(x, depth + 1)) || ContainsError(n.ContainingType, depth + 1),
            _ => false,
        };
    }

    private static string FirstQuoted(string message)
    {
        int a = message.IndexOf('\''), b = a >= 0 ? message.IndexOf('\'', a + 1) : -1;
        return a >= 0 && b > a ? message.Substring(a + 1, b - a - 1) : message;
    }
}
