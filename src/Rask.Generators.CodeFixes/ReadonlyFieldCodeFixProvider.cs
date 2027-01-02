using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK336 (a component field cannot move with the page), where the field is built only from the constructor's
// parameters and nothing but its initializer and the constructors assign it: `private InvoiceAttachment _attachment = new(uploads);`
// becomes `private readonly InvoiceAttachment _attachment = new(uploads);`, which the switch builds again. Offered only when the
// analyzer marks the diagnostic so, and withheld where the declaration declares more than one field.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ReadonlyFieldCodeFixProvider))]
[Shared]
public sealed class ReadonlyFieldCodeFixProvider : CodeFixProvider
{
    // The analyzer's property key (Rask.Batteries.Generators' BrowserReadinessAnalyzer), repeated: this assembly cannot reference it.
    private const string ReadonlyProperty = "Readonly";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK336"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null ||
            !diagnostic.Properties.ContainsKey(ReadonlyProperty) ||
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<FieldDeclarationSyntax>() is not { } field ||
            field.Declaration.Variables.Count != 1 ||
            field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Make the field readonly",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(field, Readonly(field)))),
                "RASK336_Readonly"),
            diagnostic);
    }

    // `readonly` goes last among the modifiers (`private readonly`), or first, before the type, where there are none.
    private static FieldDeclarationSyntax Readonly(FieldDeclarationSyntax field)
    {
        if (field.Modifiers.Count == 0)
        {
            var type = field.Declaration.Type;
            var keyword = Token(type.GetLeadingTrivia(), SyntaxKind.ReadOnlyKeyword, TriviaList(Space));
            return field
                .WithDeclaration(field.Declaration.WithType(type.WithLeadingTrivia()))
                .WithModifiers(TokenList(keyword));
        }

        var last = field.Modifiers.Last();
        var added = Token(TriviaList(), SyntaxKind.ReadOnlyKeyword, last.TrailingTrivia);
        return field.WithModifiers(field.Modifiers.Replace(last, last.WithTrailingTrivia(Space)).Add(added));
    }
}
