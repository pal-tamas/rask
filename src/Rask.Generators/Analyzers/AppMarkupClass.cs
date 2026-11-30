using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Generators.Analyzers;

/// <summary>
///     The class markup outside a component imports: the project's generated <c>&lt;Root&gt;.Markup</c> (every entry it
///     can build), or Rask.Core's <c>Rask.Markup</c> (the framework tags alone) when the project has none.
/// </summary>
internal static class AppMarkupClass
{
    /// <summary>The diagnostic property that carries the class's full name to a code fix.</summary>
    public const string Property = "RaskMarkupClass";

    /// <summary>The diagnostic property set when the import cannot reach the name, so a fix qualifies it instead.</summary>
    public const string QualifyProperty = "RaskMarkupQualify";

    /// <summary>The project's Markup class, or <c>Rask.Markup</c>, or null when Rask.Core is not referenced.</summary>
    public static INamedTypeSymbol? Find(Compilation compilation, AnalyzerOptions options)
    {
        var root = options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.RootNamespace", out var configured)
                   && !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim()
            : CSharpNames.Namespace(compilation.AssemblyName ?? string.Empty);
        if (root.Length != 0
            && compilation.GetTypeByMetadataName(root + ".Markup") is { } own
            && BuilderEntry.IsMarkupClass(own))
        {
            return own;
        }

        return compilation.GetTypeByMetadataName("Rask.Markup");
    }

    /// <summary>
    ///     Whether <c>using static</c> of the Markup class, written among the usings of the namespace around
    ///     <paramref name="at" />, reaches <paramref name="component" />'s entry: not when the component is nested in a
    ///     type (its name wins from there), nor when it is declared in the very namespace the code is in — C# reads a
    ///     namespace's own types before the usings written inside it — nor when a <c>using</c> beside the import already
    ///     brings the component's namespace in, which makes the name ambiguous (CS0229). There only <c>Markup.X</c>
    ///     reaches the entry.
    /// </summary>
    public static bool ImportReaches(
        INamedTypeSymbol component, INamedTypeSymbol enclosing, SyntaxNode at, SemanticModel model, CancellationToken cancellationToken)
    {
        if (component.ContainingType is not null
            || SymbolEqualityComparer.Default.Equals(component.ContainingNamespace, enclosing.ContainingNamespace))
        {
            return false;
        }

        var usings = at.AncestorsAndSelf().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault() is { } ns
            ? ns.Usings
            : (at.SyntaxTree.GetRoot(cancellationToken) as CompilationUnitSyntax)?.Usings ?? default;
        return !usings.Any(u => u.StaticKeyword.IsKind(SyntaxKind.None) && u.Alias is null && u.Name is { } name
                                && SymbolEqualityComparer.Default.Equals(
                                    model.GetSymbolInfo(name, cancellationToken).Symbol, component.ContainingNamespace));
    }
}
