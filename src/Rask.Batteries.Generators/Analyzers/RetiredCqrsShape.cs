using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     One way code is written against the retired Rask.Cqrs API — a base type, a call, an attribute — and what replaces it.
///     <see cref="CqrsRetiredAnalyzer" /> hands every node of <see cref="Kind" /> to <see cref="Match" />.
/// </summary>
/// <remarks>
///     A shape whose type is deleted matches by name, when the name binds to nothing (an error type), so the build names the
///     replacement where it would otherwise say only CS0246. A shape whose type still exists checks the binding.
/// </remarks>
internal abstract class RetiredCqrsShape
{
    /// <summary>The shape's name, carried on the diagnostic for the quick-fix to pick its rewrite by.</summary>
    public abstract string Name { get; }

    /// <summary>The syntax this shape is written as.</summary>
    public abstract SyntaxKind Kind { get; }

    /// <summary>Where the retired shape is written and the sentence naming its replacement, or null when the node is not it.</summary>
    public abstract (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context);
}
