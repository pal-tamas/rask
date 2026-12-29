using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK365 — a stamp declared with a setter, <c>public Moment CreatedAt { get; private set; }</c>: Rask alone writes one,
///     through its backing field, so it is declared <c>{ get; }</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StampSetterAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK365";

    /// <summary>A stamp is declared with a setter: '{0}' declares '{1}' with a setter: Rask alone writes a stamp, through its backing field — declare it '{{ get; }}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Moment CreatedAt { get; private set; }   // RASK365
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Moment CreatedAt { get; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask365 = new(
        Id,
        "A stamp is declared with a setter",
        "'{0}' declares '{1}' with a setter: Rask alone writes a stamp, through its backing field — declare it '{{ get; }}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A declared 'public Moment CreatedAt { get; }' or 'UpdatedAt { get; }' is the column, and Rask stamps it on save.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask365);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(AnalyzeStamp, SymbolKind.Property);
    }

    // `public Moment CreatedAt { get; private set; }`: Rask writes a stamp through its backing field, so it needs no setter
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

        context.ReportDiagnostic(Diagnostic.Create(Rask365, setter.GetLocation(), property.ContainingType.Name, declaration.Identifier.ValueText));
    }
}
