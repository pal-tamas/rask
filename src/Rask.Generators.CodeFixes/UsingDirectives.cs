using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

// The usings a fix adds: whether a short type name already binds where the fix writes it, and the file's usings with one
// more namespace in its ordinal place among them.
internal static class UsingDirectives
{
    // Whether `shortName` binds at `position` to the type `qualifiedName`: through a using of this file, or a global one.
    public static bool Binds(SemanticModel model, int position, string shortName, string qualifiedName) =>
        model.GetSpeculativeSymbolInfo(position, SyntaxFactory.ParseName(shortName), SpeculativeBindingOption.BindAsTypeOrNamespace)
            .Symbol is INamedTypeSymbol found
        && string.Equals(found.ToDisplayString(), qualifiedName, StringComparison.Ordinal);

    // The file's usings with `using {name};` in its ordinal place among the plain ones.
    public static CompilationUnitSyntax With(CompilationUnitSyntax unit, string name)
    {
        var directive = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(name))
            .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)
            .WithAdditionalAnnotations(Formatter.Annotation);
        var at = 0;
        while (at < unit.Usings.Count
               && string.CompareOrdinal(unit.Usings[at].Name?.ToString(), name) < 0
               && unit.Usings[at].GlobalKeyword.RawKind == 0)
        {
            at++;
        }

        return unit.WithUsings(unit.Usings.Insert(at, directive));
    }

    private const string Tasks = "System.Threading.Tasks";

    // The text change that adds `using System.Threading.Tasks;` after the file's last using, when the fix writes a bare
    // `Task<…>` where the file has no such using in scope (a project without implicit usings); null when it binds already.
    // A text change, not a rewritten root: Fix all merges each fix's changes, and the same insertion from two fixes of one
    // file is one change, where two reformatted roots would conflict.
    public static async Task<TextChange?> TasksAsync(Document document, int position, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model is null || Binds(model, position, "Task", Tasks + ".Task") ||
            await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not CompilationUnitSyntax unit)
        {
            return null;
        }

        var newline = unit.DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString();
        var at = unit.Usings.Count > 0 ? unit.Usings[unit.Usings.Count - 1].FullSpan.End : 0;
        return new TextChange(new TextSpan(at, 0), "using " + Tasks + ";" + (newline.Length == 0 ? "\n" : newline));
    }
}
