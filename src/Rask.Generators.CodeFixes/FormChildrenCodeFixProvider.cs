using System;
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
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK385 — the children a form does not draw become what its content function returns:
///     <c>Ui.Form.Model(Model)[Ui.Input.Bind(() =&gt; Model.Name)]</c> → <c>Ui.Form.Model(Model)[r =&gt; [Ui.Input.Bind(() =&gt; r.Name)]]</c>.
/// </summary>
/// <remarks>
///     A sequence among them is spread, as the brackets it stood in did. The model is written <c>r</c> only where <c>r</c> is
///     certainly the same object: a field, an auto-property, a parameter or a local the form is over, never assigned again, and
///     used in the content for its members alone. Anywhere else, and over a query, whose copy only the reader can know they
///     meant, the names stay.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(FormChildrenCodeFixProvider))]
[Shared]
public sealed class FormChildrenCodeFixProvider : RaskCodeFixProvider<BracketedArgumentListSyntax>
{
    private const string ComponentFullName = "Rask.Core.Component";

    // The first of these nothing in the content, or around it, is called already.
    private static readonly ImmutableArray<string> Names = ["r", "m", "form", "model"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK385"];

    protected override string Title => "Return them from the form's content function";

    protected override string EquivalenceKey => "RASK385_Content";

    protected override async Task<bool> CanFixAsync(CodeFixContext context, BracketedArgumentListSyntax node) =>
        node.Arguments.All(static child => child.NameColon is null)
        && await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is { } semantics
        && FreeName(semantics, node) is not null;

    protected override async Task<Document> FixAsync(Document document, BracketedArgumentListSyntax node, CancellationToken cancellationToken)
    {
        if (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } semantics
            || FreeName(semantics, node) is not { } name)
        {
            return document;
        }

        // Written over the text, so the lines and the comments between the brackets stay as they were.
        var inside = TextSpan.FromBounds(node.OpenBracketToken.Span.End, node.CloseBracketToken.SpanStart);
        var changes = Spreads(semantics, node, cancellationToken)
            .Concat(ModelUses(semantics, node, cancellationToken).Select(use => new TextChange(use, name)))
            .OrderBy(static change => change.Span.Start).ThenBy(static change => change.Span.Length)
            .Select(change => new TextChange(new TextSpan(change.Span.Start - inside.Start, change.Span.Length), change.NewText ?? ""));
        var text = await node.SyntaxTree.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var content = text.GetSubText(inside).WithChanges(changes);
        var function = SyntaxFactory.ParseBracketedArgumentList("[" + name + " => [" + content.ToString() + "]]").WithTriviaFrom(node);
        return await ReplaceNodeAsync(document, node, function, cancellationToken).ConfigureAwait(false);
    }

    private static string? FreeName(SemanticModel semantics, BracketedArgumentListSyntax children)
    {
        var used = new HashSet<string>(
            children.DescendantTokens().Where(static token => token.IsKind(SyntaxKind.IdentifierToken)).Select(static token => token.ValueText),
            StringComparer.Ordinal);
        return Names.FirstOrDefault(name => !used.Contains(name) && !semantics.LookupSymbols(children.SpanStart, name: name)
            .Any(static symbol => symbol.Kind is SymbolKind.Local or SymbolKind.Parameter or SymbolKind.RangeVariable));
    }

    // A child that is a sequence of children: `rows.Select(…)` stood in the brackets as it is, and a list takes it spread.
    private static IEnumerable<TextChange> Spreads(SemanticModel semantics, BracketedArgumentListSyntax children, CancellationToken cancellationToken)
    {
        var component = semantics.Compilation.GetTypeByMetadataName(ComponentFullName);
        return children.Arguments
            .Where(child => component is not null
                && semantics.GetTypeInfo(child.Expression, cancellationToken).Type is { } type
                && IsSequence(type)
                && !semantics.ClassifyConversion(child.Expression, component).IsImplicit)
            .Select(static child => new TextChange(new TextSpan(child.SpanStart, 0), ".. "));
    }

    private static bool IsSequence(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_Collections_IEnumerable
        || type.AllInterfaces.Any(static face => face.SpecialType == SpecialType.System_Collections_IEnumerable);

    // Where the content names the model to reach a member of it, or nothing when one use is another: it is not the function's
    // argument then, or not certainly.
    private static IReadOnlyList<TextSpan> ModelUses(SemanticModel semantics, BracketedArgumentListSyntax children, CancellationToken cancellationToken)
    {
        if (ModelOf(semantics, children, cancellationToken) is not { } model || !StaysTheSame(model, cancellationToken))
        {
            return [];
        }

        var uses = children.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(name => string.Equals(name.Identifier.ValueText, model.Name, StringComparison.Ordinal)
                && SymbolEqualityComparer.Default.Equals(semantics.GetSymbolInfo(name, cancellationToken).Symbol, model))
            .Select(Named)
            .ToList();
        return uses.All(static use => use.Parent is MemberAccessExpressionSyntax reached && reached.Expression == use)
            ? [.. uses.Select(static use => use.Span)]
            : [];
    }

    // What the form is over — `.Model(Model)`, `.Model(this._draft)` — where that is the very object its content is given.
    private static ISymbol? ModelOf(SemanticModel semantics, BracketedArgumentListSyntax children, CancellationToken cancellationToken)
    {
        var form = (children.Parent as ElementAccessExpressionSyntax)?.Expression;
        while (form is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax step } call)
        {
            if (string.Equals(step.Name.Identifier.ValueText, "Model", StringComparison.Ordinal) && call.ArgumentList.Arguments.Count == 1)
            {
                var given = call.ArgumentList.Arguments[0].Expression;
                return IsNamed(given) && semantics.GetTypeInfo(call, cancellationToken).Type is INamedTypeSymbol { TypeArguments.Length: 1 } over
                    && SymbolEqualityComparer.Default.Equals(semantics.GetTypeInfo(given, cancellationToken).Type, over.TypeArguments[0])
                        ? semantics.GetSymbolInfo(given, cancellationToken).Symbol
                        : null;
            }

            form = step.Expression;
        }

        return null;
    }

    // Held, not computed, and written nowhere but where it is declared: a handler of the content runs later than the render.
    private static bool StaysTheSame(ISymbol model, CancellationToken cancellationToken)
    {
        if (model is IPropertySymbol property && !IsAuto(property, cancellationToken))
        {
            return false;
        }

        ISymbol? around = model is ILocalSymbol or IParameterSymbol ? model.ContainingSymbol : model.ContainingType;
        return around is not null && !around.DeclaringSyntaxReferences
            .SelectMany(declared => declared.GetSyntax(cancellationToken).DescendantNodes().OfType<IdentifierNameSyntax>())
            .Any(name => string.Equals(name.Identifier.ValueText, model.Name, StringComparison.Ordinal) && IsWritten(Named(name)));
    }

    private static bool IsAuto(IPropertySymbol property, CancellationToken cancellationToken) =>
        property.DeclaringSyntaxReferences.Any(declared =>
            declared.GetSyntax(cancellationToken) is PropertyDeclarationSyntax { ExpressionBody: null, AccessorList: { } accessors }
            && accessors.Accessors.All(static accessor => accessor.Body is null && accessor.ExpressionBody is null));

    private static bool IsWritten(ExpressionSyntax use) => use.Parent switch
    {
        AssignmentExpressionSyntax assignment => assignment.Left == use,
        ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => IsWritten(tuple),
        ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
        _ => false,
    };

    // The whole of what names it: `Model`, `this.Model`, or `page.Model`, which is another page's and no name of ours.
    private static ExpressionSyntax Named(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } own && own.Name == name ? own : name;

    private static bool IsNamed(ExpressionSyntax given) =>
        given is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax };
}
