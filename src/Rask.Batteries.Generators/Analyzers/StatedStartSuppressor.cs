using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASKSUP006 — suppresses "do not initialize unnecessarily" (<b>CA1805</b>) on a stored property of an aggregate or of a
///     child: <c>public bool Urgent { get; private set; } = false;</c>. There the initializer tells Rask where the member starts,
///     so a create draft may leave it out (<b>RASK354</b>); without it a <c>false</c> would be one nobody said.
/// </summary>
/// <remarks>A field, a static or computed property, and any other type's property still hear CA1805.</remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StatedStartSuppressor : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Stated = new(
        "RASKSUP006",
        "CA1805",
        "The initializer says where a stored member of an aggregate or its child starts, which a create draft that leaves it out is read by (RASK354).");

    /// <inheritdoc />
    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(Stated);

    /// <inheritdoc />
    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            if (IsStoredStart(context, diagnostic))
            {
                context.ReportSuppression(Suppression.Create(Stated, diagnostic));
            }
        }
    }

    private static bool IsStoredStart(SuppressionAnalysisContext context, Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree is { } tree &&
        tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>() is { Initializer: not null } declaration &&
        context.GetSemanticModel(tree).GetDeclaredSymbol(declaration, context.CancellationToken) is { IsStatic: false } property &&
        AggregateShape.IsEntity(property.ContainingType);
}
