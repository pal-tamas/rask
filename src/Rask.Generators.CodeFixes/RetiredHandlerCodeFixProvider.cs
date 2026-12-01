using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK204 — turns a retired <c>IEventHandler&lt;E&gt;</c>/<c>IDurableHandler&lt;E&gt;</c> into the one shape: a
///     component's <c>Handle(E e)</c> becomes its <c>On(E e)</c>; a handler class becomes a static class whose
///     <c>static Task On(E e, …)</c> takes the services its constructor took (<c>[Immediate]</c> for an
///     <c>IEventHandler</c>, which ran in memory).
/// </summary>
/// <remarks>
///     A class is converted only when it holds nothing but its constructor, the fields that constructor fills and its
///     <c>Handle</c> methods: anything else is state a static class cannot keep, and is the author's to move.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredHandlerCodeFixProvider))]
[Shared]
public sealed class RetiredHandlerCodeFixProvider : RaskCodeFixProvider<TypeDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK204"];

    protected override string Title => "Hear the event with On(E e)";

    protected override string EquivalenceKey => "RASK204_On";

    protected override async Task<bool> CanFixAsync(CodeFixContext context, TypeDeclarationSyntax node)
    {
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        return model?.GetDeclaredSymbol(node, context.CancellationToken) is { } type &&
               (IsComponent(type) || Convertible(node) is not null);
    }

    protected override async Task<Document> FixAsync(Document document, TypeDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(node, cancellationToken) is not { } type)
        {
            return document;
        }

        var replacement = IsComponent(type) ? Component(node) : Static(node);
        return replacement is null ? document : await ReplaceNodeAsync(document, node, replacement, cancellationToken).ConfigureAwait(false);
    }

    private static bool Retired(BaseTypeSyntax type) =>
        type.Type is GenericNameSyntax { Identifier.ValueText: "IEventHandler" or "IDurableHandler", TypeArgumentList.Arguments.Count: 1 }
            or QualifiedNameSyntax { Right: GenericNameSyntax { Identifier.ValueText: "IEventHandler" or "IDurableHandler" } };

    private static GenericNameSyntax? Generic(BaseTypeSyntax type) => type.Type switch
    {
        GenericNameSyntax generic => generic,
        QualifiedNameSyntax { Right: GenericNameSyntax generic } => generic,
        _ => null,
    };

    private static bool IsComponent(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() is "Rask.Core.Component")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsHandle(MemberDeclarationSyntax member) =>
        member is MethodDeclarationSyntax { Identifier.ValueText: "Handle", ParameterList.Parameters.Count: 1 };

    // A component keeps its instance and its services: Handle is renamed, the interfaces go.
    private static TypeDeclarationSyntax Component(TypeDeclarationSyntax node)
    {
        var renamed = node.ReplaceNodes(
            node.Members.Where(IsHandle).Cast<MethodDeclarationSyntax>(),
            static (method, _) => method.WithIdentifier(SyntaxFactory.Identifier(method.Identifier.LeadingTrivia, "On", method.Identifier.TrailingTrivia)));
        return BaseListEdit.Without(renamed, Retired);
    }

    // The constructor's parameters, and the fields it fills from them by name, when that is all the class holds.
    private static (IReadOnlyList<ParameterSyntax> Services, Dictionary<string, string> Fields)? Convertible(TypeDeclarationSyntax node)
    {
        var constructors = node.Members.OfType<ConstructorDeclarationSyntax>().ToList();
        var parameters = node.ParameterList?.Parameters.ToList() ?? [];
        if (constructors.Count > 1 || (constructors.Count == 1 && parameters.Count > 0))
        {
            return null;
        }

        var fields = new Dictionary<string, string>(System.StringComparer.Ordinal);
        if (constructors.Count == 1)
        {
            parameters = [.. constructors[0].ParameterList.Parameters];
            foreach (var statement in constructors[0].Body?.Statements ?? default)
            {
                if (statement is not ExpressionStatementSyntax
                    {
                        Expression: AssignmentExpressionSyntax { Left: var left, Right: IdentifierNameSyntax right },
                    } ||
                    (left is MemberAccessExpressionSyntax { Name: var name } ? name.Identifier.ValueText : (left as IdentifierNameSyntax)?.Identifier.ValueText) is not { } field)
                {
                    return null;
                }

                fields[field] = right.Identifier.ValueText;
            }
        }

        foreach (var member in node.Members)
        {
            var allowed = member is ConstructorDeclarationSyntax || IsHandle(member) ||
                          member is FieldDeclarationSyntax f && f.Declaration.Variables.All(v => fields.ContainsKey(v.Identifier.ValueText) || IsPrimaryCapture(v, parameters));
            if (!allowed)
            {
                return null;
            }
        }

        return (parameters, fields);
    }

    // `private readonly IMailer _mail = mail;` over a primary constructor.
    private static bool IsPrimaryCapture(VariableDeclaratorSyntax variable, List<ParameterSyntax> parameters) =>
        variable.Initializer?.Value is IdentifierNameSyntax { Identifier.ValueText: var from } &&
        parameters.Exists(p => string.Equals(p.Identifier.ValueText, from, System.StringComparison.Ordinal));

    private static ClassDeclarationSyntax? Static(TypeDeclarationSyntax node)
    {
        if (Convertible(node) is not var (services, fields))
        {
            return null;
        }

        foreach (var field in node.Members.OfType<FieldDeclarationSyntax>().SelectMany(static f => f.Declaration.Variables))
        {
            if (field.Initializer?.Value is IdentifierNameSyntax from)
            {
                fields[field.Identifier.ValueText] = from.Identifier.ValueText;
            }
        }

        var immediate = new HashSet<string>(
            node.BaseList!.Types.Where(t => Generic(t) is { Identifier.ValueText: "IEventHandler" }).Select(t => Generic(t)!.TypeArgumentList.Arguments[0].ToString()),
            System.StringComparer.Ordinal);

        var handlers = new List<MemberDeclarationSyntax>();
        foreach (var handle in node.Members.Where(IsHandle).Cast<MethodDeclarationSyntax>())
        {
            handlers.Add(On(handle, services, fields, immediate.Contains(handle.ParameterList.Parameters[0].Type!.ToString())));
        }

        var modifiers = SyntaxFactory.TokenList(node.Modifiers
            .Where(static m => !m.IsKind(SyntaxKind.SealedKeyword) && !m.IsKind(SyntaxKind.PartialKeyword))
            .Append(SyntaxFactory.Token(SyntaxKind.StaticKeyword).WithTrailingTrivia(SyntaxFactory.Space)));
        return SyntaxFactory.ClassDeclaration(node.Identifier.WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed))
            .WithAttributeLists(node.AttributeLists)
            .WithModifiers(modifiers)
            .WithMembers(SyntaxFactory.List(handlers))
            .WithLeadingTrivia(node.GetLeadingTrivia())
            .WithTrailingTrivia(node.GetTrailingTrivia())
            .NormalizeWhitespace()
            .WithLeadingTrivia(node.GetLeadingTrivia())
            .WithTrailingTrivia(node.GetTrailingTrivia());
    }

    // static Task On(E e, IMailer mail) — the services the body uses, its field reads turned into them.
    private static MethodDeclarationSyntax On(
        MethodDeclarationSyntax handle, IReadOnlyList<ParameterSyntax> services, Dictionary<string, string> fields, bool immediate)
    {
        var body = (SyntaxNode?)handle.Body ?? handle.ExpressionBody!;
        var rewritten = body.ReplaceNodes(
            body.DescendantNodes().OfType<IdentifierNameSyntax>().Where(id => fields.ContainsKey(id.Identifier.ValueText)),
            (id, _) => SyntaxFactory.IdentifierName(fields[id.Identifier.ValueText]).WithTriviaFrom(id));
        rewritten = rewritten.ReplaceNodes(
            rewritten.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(static m => m.Expression is ThisExpressionSyntax),
            static (access, _) => access.Name.WithTriviaFrom(access));
        var used = new HashSet<string>(rewritten.DescendantNodes().OfType<IdentifierNameSyntax>().Select(static i => i.Identifier.ValueText), System.StringComparer.Ordinal);

        var parameters = handle.ParameterList.Parameters.AddRange(services.Where(s => used.Contains(s.Identifier.ValueText)).Select(static s => s.WithAttributeLists(default)));
        var method = SyntaxFactory.MethodDeclaration(handle.ReturnType, "On")
            .WithModifiers(SyntaxFactory.TokenList(handle.Modifiers.Where(static m => m.IsKind(SyntaxKind.AsyncKeyword))
                .Prepend(SyntaxFactory.Token(SyntaxKind.StaticKeyword))))
            .WithParameterList(SyntaxFactory.ParameterList(parameters));
        method = rewritten is BlockSyntax block
            ? method.WithBody(block)
            : method.WithExpressionBody((ArrowExpressionClauseSyntax)rewritten).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));
        return immediate
            ? method.WithAttributeLists(SyntaxFactory.SingletonList(SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Immediate"))))))
            : method;
    }
}
