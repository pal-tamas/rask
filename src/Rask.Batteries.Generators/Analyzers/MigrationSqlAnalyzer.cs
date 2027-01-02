using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK213 — a migration that sends hand-written SQL (<c>migrationBuilder.Sql(…)</c>) and is newer than the
///     app's legacy migrations.
/// </summary>
/// <remarks>
///     <para>
///         A migration's <c>Sql</c> runs on the one database it was written for, and the app's SQLite tests never run
///         it. Rask moves data in C# (<c>b.Data(…)</c>, through the aggregates) and changes the schema with
///         <c>MigrationBuilder</c>'s own operations, which EF Core writes for every provider.
///     </para>
///     <para>
///         An app that already has migrations with SQL names its newest one once, in
///         <c>&lt;RaskLegacyMigrationsThrough&gt;</c>: a migration whose id's timestamp is at or before that one's is
///         history and is not reported; every migration added after it is. Unset, every migration is reported. A
///         suggestion by default; an error under <c>&lt;RaskStrict&gt;</c>. Reported only when the compilation has
///         Rask.Data, which runs the data steps the message names. <c>Sql</c> outside a migration is
///         <see cref="ProviderSpecificCodeAnalyzer" />'s RASK209.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MigrationSqlAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The MSBuild property naming the app's newest legacy migration, as the analyzer reads it.</summary>
    internal const string LegacyMigrationsThrough = "build_property.RaskLegacyMigrationsThrough";

    /// <summary>RASK213: A migration sends hand-written SQL.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Migrations;
    ///
    /// [Migration("20261202080000_FillQuantity")]
    /// public partial class FillQuantity : Migration
    /// {
    ///     protected override void Up(MigrationBuilder migrationBuilder)
    ///     {
    ///         migrationBuilder.Sql("UPDATE orders SET quantity = 1 WHERE quantity = 0");   // RASK213
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Migrations;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public int Quantity { get; private set; }
    /// }
    ///
    /// [Migration("20261202080000_FillQuantity")]
    /// public partial class FillQuantity : Migration
    /// {
    ///     protected override void Up(MigrationBuilder migrationBuilder)
    ///     {
    ///         migrationBuilder.Data(() => Order.Where(o => o.Quantity == 0).ExecuteUpdate(s => s.SetProperty(o => o.Quantity, 1)));
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask213 = new(
        "RASK213",
        "A migration sends hand-written SQL",
        "Migration '{0}' sends hand-written SQL, which only one database runs and the app's SQLite tests do not prove — "
        + "move data in C# with b.Data(…) through the aggregates, change the schema with MigrationBuilder's operations, "
        + "and take Db.Lock(name) for a lock; a migration written before this rule is history, named once in "
        + "<RaskLegacyMigrationsThrough>",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A migration's Sql(…) runs on the one database it was written for and never in the app's SQLite "
                     + "tests. A data move is a data step in C# (b.Data(…)), through the aggregates and their rules; a "
                     + "schema change is one of MigrationBuilder's operations, which EF Core writes for every provider. "
                     + "Migrations at or before the one <RaskLegacyMigrationsThrough> names are history and are not "
                     + "reported. A suggestion by default; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link("RASK213"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask213);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Db") is null
                || start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder") is not { } builder
                || start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.Migrations.Migration") is not { } migration)
            {
                return;
            }

            var attribute = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.Migrations.MigrationAttribute");
            var legacy = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(LegacyMigrationsThrough, out var through)
                         && !string.IsNullOrWhiteSpace(through)
                ? Timestamp(through.Trim())
                : null;

            start.RegisterOperationAction(
                operation => Analyze(operation, builder, migration, attribute, legacy),
                OperationKind.Invocation);
        });
    }

    private static void Analyze(
        OperationAnalysisContext context, INamedTypeSymbol builder, INamedTypeSymbol migration, INamedTypeSymbol? attribute, string? legacy)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!string.Equals(call.TargetMethod.Name, "Sql", StringComparison.Ordinal)
            || !SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, builder)
            || MigrationOf(context.ContainingSymbol, migration) is not { } type)
        {
            return;
        }

        var id = IdOf(type, attribute);
        if (legacy is not null && string.CompareOrdinal(Timestamp(id), legacy) <= 0)
        {
            return;
        }

        var at = call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } ? access.Name : call.Syntax;
        context.ReportDiagnostic(Diagnostic.Create(Rask213, at.GetLocation(), id));
    }

    // The migration the call is written in, or null for a call outside one.
    private static INamedTypeSymbol? MigrationOf(ISymbol? where, INamedTypeSymbol migration)
    {
        for (var type = where as INamedTypeSymbol ?? where?.ContainingType; type is not null; type = type.ContainingType)
        {
            for (var current = type.BaseType; current is not null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current, migration))
                {
                    return type;
                }
            }
        }

        return null;
    }

    // [Migration("20261201093000_AddNotes")] — the id EF Core orders migrations by; the type's name without one.
    private static string IdOf(INamedTypeSymbol type, INamedTypeSymbol? attribute) =>
        type.GetAttributes()
            .Where(a => attribute is not null && SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute))
            .Select(static a => a.ConstructorArguments.FirstOrDefault().Value as string)
            .FirstOrDefault(static id => !string.IsNullOrEmpty(id))
        ?? type.Name;

    // The timestamp a migration id starts with ("20261201093000" of "20261201093000_AddNotes"): ids compare by it, so
    // a cutoff written as either form means the same migration. A name with no timestamp sorts after every digit.
    private static string Timestamp(string id)
    {
        var underscore = id.IndexOf('_');
        return underscore < 0 ? id : id.Substring(0, underscore);
    }
}
