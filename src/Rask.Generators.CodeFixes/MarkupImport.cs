using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Rask.Generators.CodeFixes;

// The edits that put a project's Markup class in reach: `using static <Root>.Markup;` written BELOW the namespace line
// (C# reads a namespace's own usings before the file's, so up top a component type would win the name), or the head of a
// chain qualified as `Markup.X` where no import can reach it.
internal static class MarkupImport
{
    // The diagnostic properties the analyzers set (AppMarkupClass in the analyzer assembly, which is not visible here).
    public const string ClassProperty = "RaskMarkupClass";

    public const string QualifyProperty = "RaskMarkupQualify";

    // `root` with `using static {markup};` among the usings of the namespace around `at` — after them, so the plain
    // imports keep their order — or of the file when it has no namespace. Unchanged when the import is already there.
    public static SyntaxNode WithImport(SyntaxNode root, SyntaxNode at, string markup)
    {
        var directive = SyntaxFactory.UsingDirective(
                SyntaxFactory.Token(SyntaxKind.StaticKeyword).WithTrailingTrivia(SyntaxFactory.Space),
                null,
                SyntaxFactory.ParseName(markup))
            .WithTrailingTrivia(SyntaxFactory.EndOfLine("\n"));

        var ns = at.AncestorsAndSelf().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault();
        if (ns is null)
        {
            return root is CompilationUnitSyntax unit && !Imports(unit.Usings, markup)
                ? unit.AddUsings(directive.WithAdditionalAnnotations(Formatter.Annotation))
                : root;
        }

        if (Imports(ns.Usings, markup))
        {
            return root;
        }

        BaseNamespaceDeclarationSyntax updated = ns switch
        {
            // A blank line between the namespace line and the import, as the file's own usings are set off from it.
            FileScopedNamespaceDeclarationSyntax when ns.Usings.Count == 0 =>
                ns.AddUsings(directive.WithLeadingTrivia(SyntaxFactory.EndOfLine("\n"))),
            FileScopedNamespaceDeclarationSyntax => ns.AddUsings(directive),
            _ => ns.AddUsings(directive.WithAdditionalAnnotations(Formatter.Annotation)),
        };
        return root.ReplaceNode(ns, updated);
    }

    // Whether the usings already import the class, however it is spelled.
    public static bool Imports(SyntaxList<UsingDirectiveSyntax> usings, string markup) =>
        usings.Any(u => u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword)
                        && u.Name is { } name
                        && string.Equals(name.ToString().Replace("global::", string.Empty), markup, StringComparison.Ordinal));

    // The shortest spelling of the class that binds at `position`: `Markup` anywhere under its namespace — unless a
    // nearer `Markup` takes the name there — and its full name elsewhere. The class may not be in the semantic model at
    // all (a document seen without its generated sources), so an unbound `Markup` under its namespace counts as it.
    public static string Qualifier(SemanticModel model, int position, string markup)
    {
        var bound = model.GetSpeculativeSymbolInfo(
            position, SyntaxFactory.ParseName("Markup"), SpeculativeBindingOption.BindAsTypeOrNamespace).Symbol;
        if (bound is not null)
        {
            return string.Equals(bound.ToDisplayString(), markup, StringComparison.Ordinal) ? "Markup" : markup;
        }

        var owner = markup.Substring(0, Math.Max(0, markup.LastIndexOf('.')));
        var here = model.GetEnclosingSymbol(position)?.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return owner.Length != 0 && (string.Equals(here, owner, StringComparison.Ordinal)
                                     || here.StartsWith(owner + ".", StringComparison.Ordinal))
            ? "Markup"
            : markup;
    }
}
