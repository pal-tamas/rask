using System;
using System.Collections.Generic;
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
///     A value object put where the value it holds is taken — <c>new() { Name = name }</c>, <c>Tags = [tag]</c>,
///     <c>Send(name)</c> — is CS0029, CS0266 or CS1503; this reads the value: <c>name.Value</c>, <c>name?.Value</c> for an
///     optional one, <c>paidAt.Utc.UtcDateTime</c> for a moment.
/// </summary>
/// <remarks>
///     There is no conversion on purpose: litres and a price would add up, and a password be written unmasked. So it is never
///     offered for a <c>Password</c> or a <c>Secret</c>, nor where the value would still not go: an optional number where one
///     must be given.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(HeldValueCodeFixProvider))]
[Shared]
public sealed class HeldValueCodeFixProvider : CodeFixProvider
{
    private const string Title = "Take the value it holds";
    private const string Key = "Rask_HeldValue";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["CS0029", "CS0266", "CS1503"];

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
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            if (((node as ArgumentSyntax)?.Expression ?? node) is ExpressionSyntax given && Read(given, model, context.CancellationToken) is { } read)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(given, read))), Key), diagnostic);
            }
        }
    }

    // The expression with the value read off it, or null where it holds none that goes there.
    private static ExpressionSyntax? Read(ExpressionSyntax given, SemanticModel model, CancellationToken cancellationToken)
    {
        var info = model.GetTypeInfo(given, cancellationToken);
        var optional = info.Nullability.FlowState == NullableFlowState.MaybeNull;
        var member = Targets(given, model, cancellationToken)
            .Select(target => HeldValue.ReadAs(info.Type, optional, target, model.Compilation))
            .FirstOrDefault(static read => read is not null);
        if (member is null)
        {
            return null;
        }

        var read = Primary(given.WithoutTrivia()) + (optional ? "?." : ".") + member;
        return SyntaxFactory.ParseExpression(read).WithTriviaFrom(given);
    }

    // What the expression is given to: the member it is assigned to, the parameter it is an argument of — of any method the call
    // could be — or the element of the collection it is an item of.
    private static IEnumerable<ITypeSymbol> Targets(ExpressionSyntax given, SemanticModel model, CancellationToken cancellationToken)
    {
        switch (given.Parent)
        {
            case ArgumentSyntax { Parent: BaseArgumentListSyntax { Parent: { } call } list } argument:
                return Methods(call, model, cancellationToken).Select(method => ParameterOf(method, argument, list.Arguments.IndexOf(argument))).OfType<ITypeSymbol>();
            case InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.CollectionInitializerExpression):
                return ElementOf(model.GetTypeInfo(initializer.Parent!, cancellationToken).Type);
            case ExpressionElementSyntax { Parent: CollectionExpressionSyntax collection }:
                return ElementOf(model.GetTypeInfo(collection, cancellationToken).ConvertedType);
            case AssignmentExpressionSyntax assignment when assignment.Right == given:
                return Known(model.GetTypeInfo(assignment.Left, cancellationToken).Type);
            // A branch, or what is in brackets, goes where the whole does.
            case ConditionalExpressionSyntax conditional when conditional.Condition != given:
                return Targets(conditional, model, cancellationToken);
            case SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax chosen }:
                return Targets(chosen, model, cancellationToken);
            case ParenthesizedExpressionSyntax inner:
                return Targets(inner, model, cancellationToken);
            default:
                return Known(model.GetTypeInfo(given, cancellationToken).ConvertedType);
        }
    }

    private static IEnumerable<IMethodSymbol> Methods(SyntaxNode call, SemanticModel model, CancellationToken cancellationToken)
    {
        var info = model.GetSymbolInfo(call, cancellationToken);
        return info.Symbol is IMethodSymbol bound ? [bound] : info.CandidateSymbols.OfType<IMethodSymbol>();
    }

    private static ITypeSymbol? ParameterOf(IMethodSymbol method, ArgumentSyntax argument, int index)
    {
        if (argument.NameColon is { } named)
        {
            return method.Parameters.FirstOrDefault(p => string.Equals(p.Name, named.Name.Identifier.ValueText, StringComparison.Ordinal))?.Type;
        }

        var parameter = index < method.Parameters.Length ? method.Parameters[index] : method.Parameters.LastOrDefault(static p => p.IsParams);
        return parameter is { IsParams: true } ? ElementOf(parameter.Type).FirstOrDefault() : parameter?.Type;
    }

    private static IEnumerable<ITypeSymbol> ElementOf(ITypeSymbol? collection) => collection switch
    {
        IArrayTypeSymbol array => [array.ElementType],
        INamedTypeSymbol { TypeArguments.Length: 1 } list => [list.TypeArguments[0]],
        _ => [],
    };

    private static IEnumerable<ITypeSymbol> Known(ITypeSymbol? type) => type is null or IErrorTypeSymbol ? [] : [type];

    // The expression as a member is read off it: in brackets, unless it stands alone.
    private static string Primary(ExpressionSyntax given) =>
        given is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax or
            ParenthesizedExpressionSyntax or ThisExpressionSyntax or ObjectCreationExpressionSyntax
            ? given.ToString()
            : "(" + given + ")";
}
