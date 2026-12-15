using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK370 — a model's <c>IValidatableObject</c> becomes <c>IRules</c>, its
///     <c>IEnumerable&lt;ValidationResult&gt; Validate(ValidationContext context)</c> a
///     <c>public async IAsyncEnumerable&lt;Problem&gt; Rules()</c>; on an aggregate or an entity the interface goes and the
///     method becomes <c>protected override async IAsyncEnumerable&lt;Problem&gt; Saving()</c>.
/// </summary>
/// <remarks>
///     Each <c>yield return new ValidationResult("…", [nameof(Member)])</c> becomes <c>yield return Problem.At(Member,
///     "…")</c>, and one naming no member <c>Problem.Whole("…")</c>; a result naming several members, or built another way,
///     is left as written for the author. Offered only for an iterator that does not read its <c>ValidationContext</c>,
///     which <c>Rules()</c> has none of.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ValidatableObjectCodeFixProvider))]
[Shared]
public sealed class ValidatableObjectCodeFixProvider : RaskCodeFixProvider<TypeDeclarationSyntax>
{
    private const string ValuesNamespace = "Rask.Values";
    private const string Contract = "IValidatableObject";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK370"];

    protected override string Title => "Write the rules in Rules()";

    protected override string EquivalenceKey => "RASK370_Rules";

    protected override Task<bool> CanFixAsync(CodeFixContext context, TypeDeclarationSyntax node) =>
        Task.FromResult(Entry(node) is not null && Validate(node) is not null);

    protected override async Task<Document> FixAsync(Document document, TypeDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null || Entry(node) is not { } entry || Validate(node) is not { } validate)
        {
            return document;
        }

        var entity = await IsEntityAsync(document, node, cancellationToken).ConfigureAwait(false);
        var members = model.GetDeclaredSymbol(node, cancellationToken) is { } type
            ? type.GetMembers().Select(static m => m.Name).ToImmutableHashSet(System.StringComparer.Ordinal)
            : ImmutableHashSet<string>.Empty;

        var rewritten = node.ReplaceNode(validate, Rules(validate, entity, members));
        rewritten = entity
            ? Without(rewritten, entry)
            : rewritten.ReplaceNode(
                rewritten.BaseList!.Types.First(t => t.IsEquivalentTo(entry)),
                SimpleBaseType(IdentifierName("IRules")).WithTriviaFrom(entry));

        var changed = root.ReplaceNode(node, rewritten);
        if (changed is CompilationUnitSyntax unit && !UsingDirectives.Binds(model, node.SpanStart, "Problem", ValuesNamespace + ".Problem"))
        {
            changed = UsingDirectives.With(unit, ValuesNamespace);
        }

        return document.WithSyntaxRoot(changed);
    }

    // The type without the interface on its base list; the entry left last ends its line as the one taken off did.
    private static TypeDeclarationSyntax Without(TypeDeclarationSyntax type, BaseTypeSyntax entry)
    {
        var last = type.BaseList!.Types.Last();
        var without = BaseListEdit.Without(type, t => t.IsEquivalentTo(entry));
        return without.BaseList is { Types.Count: > 0 } list && last.IsEquivalentTo(entry)
            ? without.ReplaceNode(list.Types.Last(), list.Types.Last().WithTrailingTrivia(last.GetTrailingTrivia()))
            : without;
    }

    // Whether the type is an aggregate or an entity — a Rask.Data Entity — whose rules are its Saving().
    private static async Task<bool> IsEntityAsync(Document document, TypeDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        for (var current = model?.GetDeclaredSymbol(node, cancellationToken)?.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Entity", ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } })
            {
                return true;
            }
        }

        return false;
    }

    // The base-list entry naming IValidatableObject.
    private static BaseTypeSyntax? Entry(TypeDeclarationSyntax node) =>
        node.BaseList?.Types.FirstOrDefault(static t => t.Type switch
        {
            IdentifierNameSyntax { Identifier.ValueText: Contract } => true,
            QualifiedNameSyntax { Right.Identifier.ValueText: Contract } => true,
            _ => false,
        });

    // The type's Validate(ValidationContext): an iterator that never reads its context.
    private static MethodDeclarationSyntax? Validate(TypeDeclarationSyntax node) =>
        node.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(static method =>
            string.Equals(method.Identifier.ValueText, "Validate", System.StringComparison.Ordinal) &&
            method.ParameterList.Parameters.Count == 1 &&
            method.Body is { } body &&
            body.DescendantNodes().OfType<YieldStatementSyntax>().Any() &&
            !body.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Any(name => string.Equals(name.Identifier.ValueText, method.ParameterList.Parameters[0].Identifier.ValueText, System.StringComparison.Ordinal)));

    private static MethodDeclarationSyntax Rules(MethodDeclarationSyntax validate, bool entity, ImmutableHashSet<string> members)
    {
        var block = validate.Body ?? SyntaxFactory.Block();
        var body = block.ReplaceNodes(
            block.DescendantNodes().OfType<YieldStatementSyntax>().Where(static y => y.IsKind(SyntaxKind.YieldReturnStatement)),
            (original, _) => original.Expression is { } said && Problem(said, members) is { } problem
                ? original.WithExpression(problem.WithTriviaFrom(said))
                : original);

        var modifiers = entity
            ? TokenList(Token(SyntaxKind.ProtectedKeyword), Token(SyntaxKind.OverrideKeyword), Token(SyntaxKind.AsyncKeyword))
            : TokenList(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.AsyncKeyword));

        return validate
            .WithModifiers(TokenList(modifiers.Select(static m => m.WithTrailingTrivia(Space))))
            .WithExplicitInterfaceSpecifier(null)
            .WithReturnType(ParseTypeName("IAsyncEnumerable<Problem>").WithTrailingTrivia(Space))
            .WithIdentifier(Identifier(entity ? "Saving" : "Rules"))
            .WithParameterList(ParameterList().WithTrailingTrivia(validate.ParameterList.GetTrailingTrivia()))
            .WithBody(body)
            .WithLeadingTrivia(validate.GetLeadingTrivia());
    }

    // `new ValidationResult("…", [nameof(Member)])` as `Problem.At(Member, "…")`; with no member `Problem.Whole("…")`. Null
    // for anything else.
    private static ExpressionSyntax? Problem(ExpressionSyntax? said, ImmutableHashSet<string> members)
    {
        var arguments = said switch
        {
            ObjectCreationExpressionSyntax { Type: var type, ArgumentList: { } list } when Named(type) => list.Arguments,
            ImplicitObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
            _ => default,
        };

        if (arguments.Count == 1)
        {
            return ParseExpression("Problem.Whole(" + arguments[0].Expression + ")");
        }

        if (arguments.Count != 2 || Single(arguments[1].Expression) is not { } element || Member(element, members) is not { } member)
        {
            return null;
        }

        return ParseExpression("Problem.At(" + member + ", " + arguments[0].Expression + ")");
    }

    private static bool Named(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax { Identifier.ValueText: "ValidationResult" } => true,
        QualifiedNameSyntax { Right.Identifier.ValueText: "ValidationResult" } => true,
        _ => false,
    };

    // The one element of `[x]`, `new[] { x }` or `new string[] { x }`.
    private static ExpressionSyntax? Single(ExpressionSyntax names) => names switch
    {
        CollectionExpressionSyntax { Elements.Count: 1 } collection when collection.Elements[0] is ExpressionElementSyntax only => only.Expression,
        ImplicitArrayCreationExpressionSyntax { Initializer.Expressions.Count: 1 } array => array.Initializer.Expressions[0],
        ArrayCreationExpressionSyntax { Initializer.Expressions.Count: 1 } array => array.Initializer.Expressions[0],
        _ => null,
    };

    // `nameof(Member)` or `"Member"`, naming a member of the type: the member, as Problem.At takes it.
    private static string? Member(ExpressionSyntax element, ImmutableHashSet<string> members)
    {
        var name = element switch
        {
            InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments.Count: 1 } call
                when call.ArgumentList.Arguments[0].Expression is IdentifierNameSyntax named => named.Identifier.ValueText,
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
            _ => null,
        };

        return name is not null && members.Contains(name) ? name : null;
    }
}
