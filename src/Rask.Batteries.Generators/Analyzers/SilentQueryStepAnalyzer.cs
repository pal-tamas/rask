using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK395 — a step of EF Core's written after <c>AsQueryable()</c>: <c>Order.AsQueryable().Include(o =&gt; o.Lines)</c> loads no line. EF Core
///     adds its own steps to its own queries alone and hands any other back as it was, and says nothing.
/// </summary>
/// <remarks>
///     <c>AsNoTracking()</c> does nothing there either, and is not named: rows read through Rask are tracked by nobody. A read face off a
///     <c>DbSet</c> is EF Core's own query.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SilentQueryStepAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK395";

    private static readonly ImmutableHashSet<string> Owners = ImmutableHashSet.Create(
        StringComparer.Ordinal, "EntityFrameworkQueryableExtensions", "RelationalQueryableExtensions");

    /// <summary>RASK395: A step of EF Core's does nothing after AsQueryable().</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Warehouse> Warehouse { get; private set; }
    /// }
    ///
    /// public static class Orders
    /// {
    ///     public static Task<List<OrderRead>> Load() => Order.AsQueryable().Include(o => o.Warehouse).ToListAsync();   // RASK395
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Warehouse> Warehouse { get; private set; }
    /// }
    ///
    /// public static class Orders
    /// {
    ///     public static Task<List<OrderRead>> Load() => Order.Include(o => o.Warehouse).AsQueryable().ToListAsync();
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask395 = new(
        Id,
        "A step of EF Core's does nothing after AsQueryable()",
        "'{0}' does nothing here: EF Core adds it to its own queries alone, and this one reads through Rask — {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "AsQueryable() hands out a query for LINQ of your own, which Rask runs. Include, AsSplitQuery and EF Core's other steps hand such a "
                     + "query back as it was, without a word. The query itself has them: write them before AsQueryable().",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask395);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.IReadModel") is { } readModel)
            {
                start.RegisterOperationAction(c => Analyze(c, readModel), OperationKind.Invocation);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol readModel)
    {
        var call = (IInvocationOperation)context.Operation;
        if (Instead(call.TargetMethod.Name) is not { } instead
            || !IsEfCore(call.TargetMethod.ContainingType)
            || call.Arguments.FirstOrDefault()?.Value is not { } query
            || !IsReadFace(call.TargetMethod.TypeArguments.FirstOrDefault(), readModel)
            || IsEfCoresOwn(query))
        {
            return;
        }

        // The first silent step says it: a ThenInclude after it would only say it again.
        if (query.WithoutImplicitConversion() is IInvocationOperation before && Instead(before.TargetMethod.Name) is not null && IsEfCore(before.TargetMethod.ContainingType))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask395, call.Syntax.GetLocation(), call.TargetMethod.Name, instead));
    }

    // What to write in a step's place, or null for a step that is none of these.
    private static string? Instead(string step) => step switch
    {
        "Include" or "ThenInclude" or "AsSplitQuery" => "write it before AsQueryable(), on the query itself",
        "IgnoreQueryFilters" => "say what is meant on the query itself: Across(\"why\"), or WithArchived()",
        "AsTracking" => "no row read through Rask is tracked: load the one to change with Find",
        "AsSingleQuery" or "IgnoreAutoIncludes" or "TagWith" or "TagWithCallSite" => "leave it out",
        _ => null,
    };

    private static bool IsEfCore(INamedTypeSymbol type) =>
        Owners.Contains(type.Name) && string.Equals(type.ContainingNamespace.ToDisplayString(), "Microsoft.EntityFrameworkCore", StringComparison.Ordinal);

    private static bool IsReadFace(ITypeSymbol? row, INamedTypeSymbol readModel) =>
        row is not null && row.AllInterfaces.Contains(readModel, SymbolEqualityComparer.Default);

    // Whether the query starts from a set of a context's, through any LINQ since.
    private static bool IsEfCoresOwn(IOperation query)
    {
        while (true)
        {
            query = query.WithoutImplicitConversion();
            if (query.Type is INamedTypeSymbol { Name: "DbSet", Arity: 1 })
            {
                return true;
            }

            if (query is not IInvocationOperation { TargetMethod.IsExtensionMethod: true } step || step.Arguments.FirstOrDefault()?.Value is not { } source)
            {
                return false;
            }

            query = source;
        }
    }
}
