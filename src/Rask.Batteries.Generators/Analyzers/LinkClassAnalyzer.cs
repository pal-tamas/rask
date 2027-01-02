using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK386 — an aggregate keeps which rows of another it refers to in a list of parts that say nothing else: a class of the two ids,
///     <c>HasMany&lt;MastLamp&gt;</c>, where <c>BelongsToMany&lt;Lamp&gt;</c> needs none.
/// </summary>
/// <remarks>
///     A part that says more — a date, a number, a method of its own — is a part of the aggregate and no finding. A suggestion everywhere:
///     the class may be named by a query or a test that has to be written anew, so <c>&lt;RaskStrict&gt;</c> leaves it one.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LinkClassAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK386: A class that only links two entities.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Lamp : Aggregate<LampId>;
    ///
    /// public sealed partial class Mast : Aggregate<MastId>
    /// {
    ///     public HasMany<MastLamp> Lamps { get; } = [];   // RASK386
    /// }
    ///
    /// public sealed partial class MastLamp : Entity<(Mast, Lamp)>;
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Lamp : Aggregate<LampId>;
    ///
    /// public sealed partial class Mast : Aggregate<MastId>
    /// {
    ///     public BelongsToMany<Lamp> Lamps { get; } = [];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        "RASK386",
        "A class that only links two entities",
        "'{0}.{1}' holds rows that say nothing but which '{2}' — declare 'public {3}<{2}> {1} {{ get; }} = [];', and '{4}' is not needed",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A class whose rows hold the ids of two entities and nothing else is a table, not a part of the aggregate. A "
                     + "BelongsToMany<X> keeps the ids with no class: an entry takes them as a list, both ends read as rows, and an id "
                     + "that names nothing is refused under the list. The table stays as it is: b.Reference(m => m.Lamps) takes the "
                     + "names it has, KeepsRowId() the id of its rows.",
        helpLinkUri: DiagnosticHelp.Link("RASK386"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.BelongsToMany`1") is null)
            {
                return;
            }

            start.RegisterSymbolAction(Analyze, SymbolKind.Property);
        });
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsStatic || !HasManyShape.Is(property.Type) ||
            ((INamedTypeSymbol)property.Type).TypeArguments[0] is not INamedTypeSymbol link ||
            LinkClass.TargetOf(property.ContainingType, link) is not { } target ||
            property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken) is not PropertyDeclarationSyntax declaration)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule, declaration.Type.GetLocation(), property.ContainingType.Name, property.Name, target.Name,
            HasManyShape.HoldsOne(property.Type) ? "BelongsToOneOrMany" : "BelongsToMany", link.Name));
    }
}
