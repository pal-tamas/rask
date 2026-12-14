using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK351 — an aggregate says a retired marker: <c>IUpdatable</c> or <c>IDeletable</c>, or <c>ISoftDeletes</c> on a root
///     that declares no public <c>Delete()</c>. What an aggregate may be asked is what it declares now: a public
///     <c>Update(…)</c> gets <c>X.Update(id, version, …)</c>, and a public <c>Delete()</c> —
///     <c>public new void Delete() =&gt; base.Delete();</c> — gets <c>X.Delete(id)</c> and an editor's Delete.
/// </summary>
/// <remarks>
///     The two retired interfaces are gone from Rask.Data, so the name binds to nothing (CS0246 beside this); it is matched
///     by name. The quick-fix takes <c>IUpdatable</c> off, and takes <c>IDeletable</c> off for
///     <c>public new void Delete() =&gt; base.Delete();</c> — a <c>Delete()</c> already written is kept, given the
///     <c>new</c> it needs — and writes that member for an <c>ISoftDeletes</c> root, whose delete the trait no longer
///     grants (Fix all).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredMarkerAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK351";

    /// <summary>The marker the diagnostic names, for the quick-fix: <c>IUpdatable</c>, <c>IDeletable</c> or <c>ISoftDeletes</c>.</summary>
    public const string MarkerProperty = "Marker";

    internal const string Updatable = "IUpdatable";
    internal const string Deletable = "IDeletable";
    internal const string SoftDeletes = "ISoftDeletes";

    private const string RaskData = "Rask.Data";

    private static readonly DiagnosticDescriptor Rask351 = new(
        Id,
        "A retired write marker",
        "'{0}' says '{1}': {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "IUpdatable and IDeletable are retired: what an aggregate may be asked is what it declares. A public "
                     + "Update(…) gets X.Update(id, version, …); a public Delete() — 'public new void Delete() => "
                     + "base.Delete();' — gets X.Delete(id) and an editor's Delete, each of which calls that Delete() first. "
                     + "ISoftDeletes stays the storage trait (DeletedAt and the filter), and a root that says it is deleted "
                     + "only once it declares the same public Delete().",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask351);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Only where Rask.Data is referenced: an app of its own may well name an IDeletable of its own.
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Aggregate`1") is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleBaseType);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var baseType = (SimpleBaseTypeSyntax)context.Node;
        if (NameOf(baseType.Type) is not { } name ||
            baseType.Parent?.Parent is not ClassDeclarationSyntax declaration ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } type)
        {
            return;
        }

        var bound = context.SemanticModel.GetTypeInfo(baseType.Type, context.CancellationToken).Type;
        var why = name switch
        {
            Updatable when Retired(bound) =>
                "IUpdatable is retired — a public 'Update(…)' gets 'X.Update(id, version, …)' by itself; take it off",
            Deletable when Retired(bound) =>
                "IDeletable is retired — an aggregate opts into deletion with 'public new void Delete() => base.Delete();'",
            // Beside IDeletable, that one's fix writes the Delete().
            SoftDeletes when IsRaskData(bound) && SoftDeletingRootWithoutDelete(type) &&
                             !declaration.BaseList!.Types.Any(static t => NameOf(t.Type) is Deletable) =>
                "it declares no public 'Delete()', so it is never deleted: ISoftDeletes keeps the row when it is, and no longer "
                + "grants the delete — opt in with 'public new void Delete() => base.Delete();'",
            _ => null,
        };

        if (why is null)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask351,
            baseType.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(MarkerProperty, name),
            type.Name,
            name,
            why));
    }

    // `IDeletable`, `Rask.Data.IDeletable`, `global::Rask.Data.IDeletable`: the name the base list writes.
    private static string? NameOf(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    // The interface is gone, so the name binds to nothing — or, in a compilation that still has one, to Rask.Data's.
    private static bool Retired(ITypeSymbol? bound) => bound is null or { TypeKind: TypeKind.Error } || IsRaskData(bound);

    private static bool IsRaskData(ITypeSymbol? bound) =>
        string.Equals(bound?.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal);

    // A root that gets entries — no plumbing, which Rask deletes itself — says ISoftDeletes and declares no Delete().
    private static bool SoftDeletingRootWithoutDelete(INamedTypeSymbol type) =>
        type.ContainingType is null &&
        AggregateShape.IsWritableAggregate(type) &&
        !AggregateShape.IsInfrastructure(type) &&
        !AggregateShape.IsAccount(type) &&
        !AggregateShape.DeclaresDelete(type);
}
