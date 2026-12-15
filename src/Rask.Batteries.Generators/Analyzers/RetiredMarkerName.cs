using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     A retired Rask.Data marker on a base list, matched by the name written there: the interface is gone, so the name binds
///     to nothing (CS0246 beside the RASK diagnostic) — or, for one Rask keeps for its own tables, to an internal type the app
///     cannot reach (CS0122).
/// </summary>
internal static class RetiredMarkerName
{
    private const string RaskData = "Rask.Data";

    /// <summary>The name a base list writes — <c>IVersioned</c>, <c>Rask.Data.IVersioned</c>, <c>global::Rask.Data.IVersioned</c>.</summary>
    public static string? Of(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>
    ///     Whether <paramref name="type" />, written on a base list, is Rask.Data's retired marker rather than an app's own
    ///     interface of that name: it binds to nothing, or to Rask.Data's own type that <paramref name="compilation" /> may not
    ///     use (Rask's own assemblies, which reach an internal one, are left alone).
    /// </summary>
    public static bool IsRetired(SemanticModel model, TypeSyntax type, Compilation compilation, CancellationToken cancellationToken)
    {
        var info = model.GetSymbolInfo(type, cancellationToken);
        var bound = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        if (bound is null or IErrorTypeSymbol)
        {
            return true;
        }

        return bound is INamedTypeSymbol named &&
               string.Equals(named.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal) &&
               (named.DeclaredAccessibility == Accessibility.Public || !compilation.IsSymbolAccessibleWithin(named, compilation.Assembly));
    }

    /// <summary>Whether <paramref name="compilation" /> references Rask.Data: where else a name such as <c>IVersioned</c> may be an app's own.</summary>
    public static bool ReferencesRaskData(Compilation compilation) => compilation.GetTypeByMetadataName("Rask.Data.Aggregate`1") is not null;
}
