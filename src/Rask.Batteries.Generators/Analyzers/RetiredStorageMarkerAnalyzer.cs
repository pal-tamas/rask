using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK365 — a retired storage marker: the property is the declaration. <c>IVersioned</c> (every aggregate has a
///     <c>Version</c>), <c>IHasTimestamps</c> / <c>IHasCreatedAt</c> / <c>IHasUpdatedAt</c> (a declared
///     <c>public Timestamp CreatedAt { get; }</c> is the column, which Rask stamps) and <c>IInfrastructure</c> (Rask's own
///     plumbing only) — each an error; and a stamp declared with a setter, <c>{ get; private set; }</c>, which Rask alone
///     writes — a suggestion.
/// </summary>
/// <remarks>
///     The retired interfaces are gone from Rask.Data (<c>IInfrastructure</c> is internal to it), so the name binds to
///     nothing and is matched as written. The quick-fix takes the marker off, writes the stamps a timestamp marker asked for
///     where the class does not declare them, and makes a stamp's setter go (Fix all).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredStorageMarkerAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK365";

    /// <summary>The marker the diagnostic names, for the quick-fix — or <see cref="StampSetter" /> for a stamp's setter.</summary>
    public const string MarkerProperty = "Marker";

    /// <summary>The <see cref="MarkerProperty" /> of a stamp declared with a setter.</summary>
    public const string StampSetter = "set";

    internal const string Versioned = "IVersioned";
    internal const string Timestamps = "IHasTimestamps";
    internal const string CreatedAt = "IHasCreatedAt";
    internal const string UpdatedAt = "IHasUpdatedAt";
    internal const string Infrastructure = "IInfrastructure";

    private static readonly DiagnosticDescriptor Rask365 = new(
        Id,
        "A retired storage marker: the property is the declaration",
        "'{0}' {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "No marker interface says what a table stores. Every aggregate has a Version concurrency token; a "
                     + "declared 'public Timestamp CreatedAt { get; }' or 'UpdatedAt { get; }' is the column, and Rask stamps "
                     + "it on save; Rask knows its own plumbing tables, and a table of the app's that is truly plumbing is not "
                     + "an aggregate. A stamp declared with a setter is reported as a suggestion: Rask alone writes it.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask365);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Only where Rask.Data is referenced: an app of its own may well name an IVersioned of its own.
            if (!RetiredMarkerName.ReferencesRaskData(start.Compilation))
            {
                return;
            }

            start.RegisterSyntaxNodeAction(AnalyzeMarker, SyntaxKind.SimpleBaseType);
            start.RegisterSymbolAction(AnalyzeStamp, SymbolKind.Property);
        });
    }

    private static void AnalyzeMarker(SyntaxNodeAnalysisContext context)
    {
        var baseType = (SimpleBaseTypeSyntax)context.Node;
        if (RetiredMarkerName.Of(baseType.Type) is not { } name || WhyRetired(name) is not { } why ||
            baseType.Parent?.Parent is not TypeDeclarationSyntax declaration ||
            !RetiredMarkerName.IsRetired(context.SemanticModel, baseType.Type, context.Compilation, context.CancellationToken))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask365,
            baseType.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(MarkerProperty, name),
            declaration.Identifier.ValueText,
            $"says '{name}', which is retired: {why}"));
    }

    private static string? WhyRetired(string marker) => marker switch
    {
        Versioned => "every aggregate has a Version, and a save from a stale copy is refused — take it off",
        Timestamps => "declare 'public Timestamp CreatedAt { get; }' and 'public Timestamp UpdatedAt { get; }', which Rask "
                      + "stamps on save, and take it off",
        CreatedAt => "declare 'public Timestamp CreatedAt { get; }', which Rask stamps when the row is added, and take it off",
        UpdatedAt => "declare 'public Timestamp UpdatedAt { get; }', which Rask stamps whenever a save changes the row, and "
                     + "take it off",
        Infrastructure => "Rask knows its own plumbing tables, and a table of the app's that is truly plumbing is not an "
                          + "aggregate — take it off",
        _ => null,
    };

    // `public Timestamp CreatedAt { get; private set; }`: Rask writes a stamp through its backing field, so it needs no setter
    // and nothing else should have one. Rask's own plumbing that stamps its own rows (a cache entry, a stored file) aside.
    private static void AnalyzeStamp(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.SetMethod is not { IsInitOnly: false } || !AggregateShape.IsStamp(property) ||
            AggregateShape.IsInfrastructure(property.ContainingType) ||
            property.DeclaringSyntaxReferences.Length != 1 ||
            property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is not PropertyDeclarationSyntax
            {
                AccessorList: { } accessors,
            } declaration ||
            accessors.Accessors.FirstOrDefault(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration)) is not { Body: null, ExpressionBody: null } setter)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask365,
            setter.GetLocation(),
            DiagnosticSeverity.Info,
            additionalLocations: null,
            ImmutableDictionary<string, string?>.Empty.Add(MarkerProperty, StampSetter),
            property.ContainingType.Name,
            $"declares '{declaration.Identifier.ValueText}' with a setter: Rask alone writes a stamp, through its backing "
            + $"field — declare it '{{ get; }}'"));
    }
}
