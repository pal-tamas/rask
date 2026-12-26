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
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK377: a tag written as a string where Rask takes a Culture becomes the member that names it —
// `AddRask(culture: "hu")` → `AddRask(culture: Culture.Hu)`, `c.Cultures.Add("en-GB")` → `c.Cultures.Add(Culture.EnGB)` —
// adding `using Rask.Values;` where the file cannot name Culture yet. Fix all supported: every tag of a document, a
// project or a solution in one pass.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CultureTagCodeFixProvider))]
[Shared]
public sealed class CultureTagCodeFixProvider : CodeFixProvider
{
    private const string ValuesNamespace = "Rask.Values";
    private const string MemberProperty = "Member";
    private const string EquivalenceKey = "RASK377_CultureMember";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK377"];

    public override FixAllProvider GetFixAllProvider() => FixAllProvider.Create(static async (context, document, diagnostics) =>
        diagnostics.IsDefaultOrEmpty ? document : await FixAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (diagnostic.Properties.TryGetValue(MemberProperty, out var member) && member is not null)
        {
            context.RegisterCodeFix(
                CodeAction.Create($"Write Culture.{member}", ct => FixAsync(context.Document, [diagnostic], ct), EquivalenceKey),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> FixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken ct)
    {
        if (await document.GetSyntaxRootAsync(ct).ConfigureAwait(false) is not CompilationUnitSyntax root
            || await document.GetSemanticModelAsync(ct).ConfigureAwait(false) is not { } model)
        {
            return document;
        }

        var replaced = diagnostics
            .Select(d => (Literal: root.FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true) as LiteralExpressionSyntax,
                Member: d.Properties.TryGetValue(MemberProperty, out var m) ? m : null))
            .Where(static r => r.Literal is not null && r.Member is not null)
            .ToDictionary(static r => (SyntaxNode)r.Literal!, static r => r.Member!);
        if (replaced.Count == 0)
        {
            return document;
        }

        var named = NamesCulture(model, replaced.Keys.First().SpanStart);
        var fixedRoot = root.ReplaceNodes(replaced.Keys, (original, _) =>
            ParseExpression("Culture." + replaced[original]).WithTriviaFrom(original));
        return document.WithSyntaxRoot(named ? fixedRoot : WithValues((CompilationUnitSyntax)fixedRoot));
    }

    // Whether `Culture` already names Rask.Values.Culture where the tag stands: a using of the file's, or a global one.
    private static bool NamesCulture(SemanticModel model, int position) =>
        model.GetSpeculativeSymbolInfo(position, ParseTypeName("Culture"), SpeculativeBindingOption.BindAsTypeOrNamespace).Symbol
            is INamedTypeSymbol { ContainingNamespace: { } at } && string.Equals(at.ToDisplayString(), ValuesNamespace, System.StringComparison.Ordinal);

    private static CompilationUnitSyntax WithValues(CompilationUnitSyntax unit) =>
        unit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, System.StringComparison.Ordinal))
            ? unit
            : unit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
}
