using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASKSUP005 — suppresses "an interface's name starts with I" (the .NET analyzers' <b>CA1715</b>, Sonar's <b>S101</b>,
///     the IDE's naming rule <b>IDE1006</b>) on the value-object markers Rask names as what a value IS, not as an
///     interface: <c>record DriverName(string Value) : Text(Value), Unique&lt;Tenant&gt;;</c>,
///     <c>record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive&lt;ChipCode, Tenant&gt;;</c>.
/// </summary>
/// <remarks>
///     <para>
///         A marker reads as the sentence the value object says of itself — a driver's name is unique within the
///         tenant — and an <c>I</c> would read as plumbing in the app's own type line. The names are
///         <see cref="Markers" />, matched by namespace and name whatever the arity, so <c>Unique</c>,
///         <c>Unique&lt;T1&gt;</c> … <c>Unique&lt;T1, T2, T3, T4&gt;</c> are one entry. Rask's own declarations are
///         spared by it as an app's use of them is: no pragma in Rask, nothing in the app's <c>.editorconfig</c>.
///     </para>
///     <para>
///         Only a diagnostic whose place declares one of those interfaces, or names one (the base list of an app's value
///         object), is suppressed; an app's own interface without the prefix still warns.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MarkerNameSuppressor : DiagnosticSuppressor
{
    /// <summary>
    ///     The markers named without the <c>I</c> prefix, as <c>Namespace.Name</c> (no arity). A new marker is one more
    ///     entry here, and one more case in the suppressor's tests.
    /// </summary>
    internal static readonly ImmutableHashSet<string> Markers = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Rask.Values.Unique",
        "Rask.Values.UniqueWhen",
        "Rask.Values.UniqueAcrossTenants",
        "Rask.Values.Exclusive",
        "Rask.Values.ExclusiveWhen");

    private const string Justification =
        "A Rask value-object marker is named as what the value is (Unique<Tenant>, Exclusive<Tenant>), on purpose without the I prefix.";

    private static readonly SuppressionDescriptor DotNet = new("RASKSUP005", "CA1715", Justification);

    private static readonly SuppressionDescriptor Sonar = new("RASKSUP005", "S101", Justification);

    private static readonly SuppressionDescriptor Ide = new("RASKSUP005", "IDE1006", Justification);

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(DotNet, Sonar, Ide);

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            var descriptor = Descriptor(diagnostic.Id);
            if (descriptor is not null && IsMarker(context, diagnostic))
            {
                context.ReportSuppression(Suppression.Create(descriptor, diagnostic));
            }
        }
    }

    private static SuppressionDescriptor? Descriptor(string id) => id switch
    {
        "CA1715" => DotNet,
        "S101" => Sonar,
        "IDE1006" => Ide,
        _ => null,
    };

    // The interface the diagnostic's place declares, or the type its place names.
    private static bool IsMarker(SuppressionAnalysisContext context, Diagnostic diagnostic)
    {
        if (diagnostic.Location.SourceTree is not { } tree)
        {
            return false;
        }

        var model = context.GetSemanticModel(tree);
        var node = tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        var symbol = model.GetDeclaredSymbol(node, context.CancellationToken)
                     ?? node.AncestorsAndSelf()
                         .Select(n => model.GetSymbolInfo(n, context.CancellationToken).Symbol)
                         .FirstOrDefault(static s => s is INamedTypeSymbol);

        return symbol is INamedTypeSymbol { TypeKind: TypeKind.Interface } type && Markers.Contains(NameOf(type.OriginalDefinition));
    }

    private static string NameOf(INamedTypeSymbol type) =>
        type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + type.Name : type.Name;
}
