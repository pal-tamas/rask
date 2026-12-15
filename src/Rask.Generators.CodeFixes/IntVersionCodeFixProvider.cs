using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     An <see cref="int" /> handed where an aggregate's <c>RowVersion</c> is taken — <c>X.Rename(id, 3, name)</c>,
///     <c>X.Update(id, apply, version: read)</c> with <c>int read</c> — is CS1503 now that the version is a value of its
///     own; this writes <c>new RowVersion(3)</c> in its place.
/// </summary>
/// <remarks>
///     The number a caller holds is usually one read off a row — pass <c>row.Version</c> instead where it can be; the fix
///     keeps what was written, so the code builds and says the same. Fix all does a document, a project or the solution.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(IntVersionCodeFixProvider))]
[Shared]
public sealed class IntVersionCodeFixProvider : CodeFixProvider
{
    private const string Id = "CS1503";
    private const string Title = "Pass it as a RowVersion";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<ArgumentSyntax>() is { } argument &&
                IsNumber(model, argument.Expression, context.CancellationToken) &&
                TakesVersion(model, argument, context.CancellationToken))
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, ct => WrapAsync(context.Document, argument, ct), Id + "_RowVersion"),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> WrapAsync(Document document, ArgumentSyntax argument, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var wrapped = SyntaxFactory.ParseExpression($"new global::Rask.Values.RowVersion({argument.Expression.WithoutTrivia()})")
            .WithTriviaFrom(argument.Expression);
        return document.WithSyntaxRoot(root.ReplaceNode(argument.Expression, wrapped));
    }

    private static bool IsNumber(SemanticModel model, ExpressionSyntax expression, CancellationToken cancellationToken) =>
        model.GetTypeInfo(expression, cancellationToken).Type?.SpecialType == SpecialType.System_Int32;

    // Whether the parameter the argument goes to — in any candidate the call could be — is a RowVersion or a RowVersion?.
    private static bool TakesVersion(SemanticModel model, ArgumentSyntax argument, CancellationToken cancellationToken)
    {
        if (argument.Parent is not ArgumentListSyntax list || list.Parent is not InvocationExpressionSyntax and not BaseObjectCreationExpressionSyntax)
        {
            return false;
        }

        var info = model.GetSymbolInfo(list.Parent, cancellationToken);
        IMethodSymbol[] candidates = info.Symbol is IMethodSymbol bound ? [bound] : [.. info.CandidateSymbols.OfType<IMethodSymbol>()];
        var index = list.Arguments.IndexOf(argument);
        return candidates.Any(method => ParameterOf(method, argument, index) is { } parameter && IsRowVersion(parameter.Type));
    }

    private static IParameterSymbol? ParameterOf(IMethodSymbol method, ArgumentSyntax argument, int index)
    {
        var parameters = method.Parameters;
        if (argument.NameColon is { } named)
        {
            return parameters.FirstOrDefault(p => string.Equals(p.Name, named.Name.Identifier.ValueText, StringComparison.Ordinal));
        }

        return index < parameters.Length ? parameters[index] : null;
    }

    private static bool IsRowVersion(ITypeSymbol type)
    {
        var held = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
        return held is INamedTypeSymbol { Name: "RowVersion", Arity: 0, ContainingType: null } named &&
               string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal);
    }
}
