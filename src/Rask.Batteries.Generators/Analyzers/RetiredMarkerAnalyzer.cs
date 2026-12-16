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
///     RASK351 — an aggregate says a retired marker: <c>IUpdatable</c>, <c>IDeletable</c> or <c>ISoftDeletes</c>. What an
///     aggregate may be asked is what it declares now: a public <c>Update(…)</c> gets <c>X.Update(id, version, …)</c>, a
///     public <c>Delete()</c> — <c>public new void Delete() =&gt; base.Delete();</c> — gets <c>X.Delete(id)</c> and an
///     editor's Delete, and a row that must be kept is archived, not soft-deleted.
/// </summary>
/// <remarks>
///     The retired interfaces are gone from Rask.Data, so the name binds to nothing (CS0246 beside this); it is matched
///     by name. The quick-fix takes <c>IUpdatable</c> off, takes <c>IDeletable</c> off for
///     <c>public new void Delete() =&gt; base.Delete();</c> — a <c>Delete()</c> already written is kept, given the
///     <c>new</c> it needs — and takes <c>ISoftDeletes</c> off for the archive: <c>public Moment? ArchivedAt { get; }</c>
///     and its <c>Archive()</c> / <c>Restore()</c> openers (Fix all).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredMarkerAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK351";

    /// <summary>
    ///     The shape the diagnostic names, for the quick-fix: <c>IUpdatable</c>, <c>IDeletable</c>, <c>ISoftDeletes</c>, or
    ///     <see cref="PrivateFactory" />.
    /// </summary>
    public const string MarkerProperty = "Marker";

    internal const string Updatable = "IUpdatable";
    internal const string Deletable = "IDeletable";
    internal const string SoftDeletes = "ISoftDeletes";
    internal const string BelongsTo = "IBelongsTo";
    internal const string Tenant = "ITenant";
    internal const string User = "IUser";

    /// <summary>A private factory, which is no entry any more (CrudNamesAnalyzer reports it under this id).</summary>
    internal const string PrivateFactory = "PrivateFactory";

    private const string RaskData = "Rask.Data";

    // One id for every retired write shape, so an app moves in one Fix-all pass: the markers here, and the private factory
    // CrudNamesAnalyzer finds.
    internal static readonly DiagnosticDescriptor Rask351 = new(
        Id,
        "A retired marker or factory",
        "'{0}' says '{1}': {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "IUpdatable and IDeletable are retired: what an aggregate may be asked is what it declares. A public "
                     + "Update(…) gets X.Update(id, version, …); a public Delete() — 'public new void Delete() => "
                     + "base.Delete();' — gets X.Delete(id) and an editor's Delete, each of which calls that Delete() first. "
                     + "ISoftDeletes is retired too: archiving replaces soft delete — a row that must be kept declares "
                     + "'public Moment? ArchivedAt { get; }' and opens Archive() and Restore(). A private static factory "
                     + "is no entry any more: the public opener is, under the same name and parameters. The last markers are "
                     + "retired too: IBelongsTo<Tenant> becomes 'public BelongsTo<Tenant> Tenant { get; }', ITenant the base "
                     + "TenantAggregate<TKey>, IUser the base UserAggregate<TKey>.",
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

        // Rask's own bases say the markers for the app: TenantAggregate, UserAggregate, AccountAggregate.
        if (type.ContainingNamespace?.ToDisplayString() is RaskData or "Rask.Auth")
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
            SoftDeletes when Retired(bound) =>
                "ISoftDeletes is retired — archiving replaces soft delete: declare 'public Moment? ArchivedAt { get; }' and "
                + "open 'Archive()' and 'Restore()'",
            BelongsTo when baseType.Type is GenericNameSyntax or QualifiedNameSyntax { Right: GenericNameSyntax } && Retired(bound) =>
                "IBelongsTo is retired — a row declares its tenant: 'public BelongsTo<Tenant> Tenant { get; }', which Rask "
                + "writes ('BelongsTo<Tenant>?' when a row may belong to none)",
            Tenant when Retired(bound) =>
                "ITenant is retired — the tenant derives from 'TenantAggregate<TKey>' instead of 'Aggregate<TKey>'",
            User when Retired(bound) =>
                "IUser is retired — the user derives from 'UserAggregate<TKey>' (Rask.Auth) instead of 'Aggregate<TKey>', which carries the account, and declares "
                + "'public BelongsTo<Tenant>? Tenant { get; }' when the app has tenants",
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
        GenericNameSyntax generic => generic.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    // The interface is gone, so the name binds to nothing — or, in a compilation that still has one, to Rask.Data's.
    private static bool Retired(ITypeSymbol? bound) => bound is null or { TypeKind: TypeKind.Error } || IsRaskData(bound);

    private static bool IsRaskData(ITypeSymbol? bound) =>
        string.Equals(bound?.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal);
}
