using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK239 — an entity's <c>Id</c> is written by hand (<c>new() { Id = OrderId.Create(), … }</c>, <c>Id = id;</c>) where
///     Rask gives the key itself: a <see cref="Guid" /> key, or a typed id over one.
/// </summary>
/// <remarks>
///     Rask gives such a key where the entity is constructed (<c>Rask.Data.NewKeys</c>), so the line says nothing — or, with
///     a value of the caller's, makes an outside system's id this row's identity, which belongs in a column of its own
///     (<c>Source</c> + <c>ExternalId</c>). An integer key (the store's identity) and a text key (the caller's) are not
///     reported. An error; the quick-fix deletes the assignment. Generated code is not analyzed.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HandWrittenKeyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK239: An entity's key is written by hand.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public OrderLine() { Id = Guid.NewGuid(); }   // RASK239
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public OrderLine() { }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask239 = new(
        "RASK239",
        "An entity's key is written by hand",
        "'{0}' sets its own key '{1}', which Rask gives every new '{0}' where it is constructed — delete the assignment; an outside system's id goes into a column of its own (ExternalId)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Guid key, and a typed id over a Guid, is given by Rask where the entity is constructed: a version-7 "
                     + "Guid from Uuid.Create(), time-ordered and strictly increasing, so new Order { Reference = r } already "
                     + "holds its Id and EF Core sets the stored one over it on load. An Id = … in an object initializer, a "
                     + "constructor or a factory is either a second, redundant maker or an outside value made into the row's "
                     + "identity — an outside system's id belongs in its own column (Source + ExternalId). The quick-fix "
                     + "deletes the assignment.",
        helpLinkUri: DiagnosticHelp.Link("RASK239"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask239);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Entity`1") is not { } entity)
            {
                return;
            }

            var compilation = start.Compilation;
            start.RegisterOperationAction(operation => Analyze(operation, entity, compilation), OperationKind.SimpleAssignment);
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol entityBase, Compilation compilation)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property: { Name: "Id", IsStatic: false } property } ||
            !SymbolEqualityComparer.Default.Equals(property.OriginalDefinition.ContainingType, entityBase) ||
            property.ContainingType.TypeArguments.Length != 1 ||
            SymbolEqualityComparer.Default.Equals(context.ContainingSymbol.ContainingType?.OriginalDefinition, entityBase) ||
            !IsGivenByRask(property.ContainingType.TypeArguments[0], compilation))
        {
            return;
        }

        var keyed = context.ContainingSymbol.ContainingType?.Name ?? property.ContainingType.Name;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask239, assignment.Syntax.GetLocation(), keyed, assignment.Syntax.ToString()));
    }

    // A Guid, or a typed id over one: the keys Rask.Data.NewKeys makes — the same rule the model registry names them by.
    private static bool IsGivenByRask(ITypeSymbol idType, Compilation compilation) =>
        idType.SpecialType == SpecialType.None && idType.TypeKind != TypeKind.TypeParameter &&
        (string.Equals(idType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::System.Guid", StringComparison.Ordinal) ||
         ModelRegistryGenerator.StronglyTypedId.For(idType, compilation) is { Problem: null, ValueTypeName: "global::System.Guid" });
}
