using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Generates every aggregate's three lifecycle events beside it — <c>SupplyCreated(SupplyId Id)</c>,
///     <c>SupplyUpdated(SupplyId Id, Changes&lt;Supply&gt; Changed)</c>, <c>SupplyDeleted(SupplyId Id, SupplyRead Was)</c> —
///     and registers how a save makes each, so every save that inserts, changes or deletes the aggregate raises the one
///     it is, whenever something hears it.
/// </summary>
/// <remarks>
///     <para>
///         Top-level records in the aggregate's namespace, so the aggregate needs no <c>partial</c>. Only a save says one
///         happened.
///     </para>
///     <para>
///         A type of the same name the app declares itself keeps the name, and that one event is not generated
///         (RASK202). Rask's own tables (<c>IInfrastructure</c>) raise none.
///     </para>
/// </remarks>
[Generator]
public sealed class LifecycleEventGenerator : IIncrementalGenerator
{
    /// <summary>RASK202: A type takes the name of an aggregate's lifecycle event.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public sealed record OrderDeleted(Guid Id, string Why);   // RASK202
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public sealed record OrderRemovalNoted(Guid Id, string Why);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask202 = new(
        "RASK202",
        "A type takes the name of an aggregate's lifecycle event",
        "'{0}' is declared here, so '{1}' has no generated {2} event — rename the type, or it stands for the lifecycle event nobody raises",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        true,
        description: "Rask generates XCreated, XUpdated and XDeleted beside every aggregate X, raised by every save that "
                     + "inserts, changes or deletes it. A type the app declares under one of those names in the same "
                     + "namespace keeps it, and the lifecycle event of that name is not generated, so no save raises it.",
        helpLinkUri: DiagnosticHelp.Link("RASK202"));

    private static readonly (string Suffix, string Kind)[] Kinds = [("Created", "XCreated"), ("Updated", "XUpdated"), ("Deleted", "XDeleted")];

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var aggregates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static aggregate => aggregate is not null)
            .Select(static (aggregate, _) => aggregate!);

        context.RegisterSourceOutput(aggregates.Collect(), static (spc, all) => Emit(spc, all));
    }

    /// <summary>The name of <paramref name="aggregate" />'s lifecycle event of <paramref name="suffix" />: <c>SupplyCreated</c>.</summary>
    internal static string NameOf(INamedTypeSymbol aggregate, string suffix) => aggregate.Name + suffix;

    private static Lifecycle? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node, token) is not INamedTypeSymbol symbol ||
            symbol.ContainingType is not null ||
            !AggregateShape.IsWritableAggregate(symbol) ||
            AggregateShape.IsInfrastructure(symbol) ||
            !AggregateShape.TryGetIdType(symbol, out var idType) ||
            idType is null or INamedTypeSymbol { IsTupleType: true })
        {
            return null;
        }

        var ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : "";
        var compilation = ctx.SemanticModel.Compilation;
        var taken = Kinds
            .Where(kind => compilation.GetTypeByMetadataName(Qualified(ns, NameOf(symbol, kind.Suffix))) is not null)
            .Select(static kind => kind.Suffix)
            .ToArray();

        return new Lifecycle(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.Name,
            ns,
            symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            idType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            ReadModelShape.ReadFqn(symbol),
            new EquatableArray<string>(taken),
            SymbolLocation.From(symbol));
    }

    private static string Qualified(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

    private static void Emit(SourceProductionContext context, ImmutableArray<Lifecycle> all)
    {
        // Distinct: a partial aggregate is one candidate per declaration.
        foreach (var lifecycle in all.Distinct().OrderBy(static l => l.AggregateFqn, System.StringComparer.Ordinal))
        {
            foreach (var suffix in lifecycle.Taken)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask202, lifecycle.Location?.ToLocation(), lifecycle.Name + suffix, lifecycle.Name, suffix));
            }

            context.AddSource(lifecycle.AggregateFqn.Replace("global::", "") + ".Lifecycle.g.cs", SourceText.From(Render(lifecycle), Encoding.UTF8));
        }
    }

    private static string Render(Lifecycle l)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        if (l.Namespace.Length > 0)
        {
            s.Append("namespace ").Append(l.Namespace).AppendLine(";");
            s.AppendLine();
        }

        var created = Owned(l, "Created");
        var updated = Owned(l, "Updated");
        var deleted = Owned(l, "Deleted");
        if (created)
        {
            Event(s, l, "Created", $"A <see cref=\"{l.AggregateFqn}\" /> was created: raised by every save that inserts one.",
                $"{l.IdType} Id");
        }

        if (updated)
        {
            Event(s, l, "Updated",
                $"A <see cref=\"{l.AggregateFqn}\" /> changed: raised by every save that really changes one — what changed, and what it was, in <c>Changed</c>.",
                $"{l.IdType} Id, global::Rask.Data.Changes<{l.AggregateFqn}> Changed");
        }

        if (deleted)
        {
            Event(s, l, "Deleted",
                $"A <see cref=\"{l.AggregateFqn}\" /> was deleted: raised by every save that deletes one, carrying its row as it was in <c>Was</c>.",
                $"{l.IdType} Id, {l.ReadFqn} Was");
        }

        s.Append("file static class __").Append(l.Name).AppendLine("Lifecycle");
        s.AppendLine("{");
        s.AppendLine("    /// <summary>Registers how a save makes the aggregate's lifecycle events.</summary>");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register() =>");
        s.Append("        global::Rask.Data.LifecycleEvents.Register(typeof(").Append(l.AggregateFqn).AppendLine("),");
        Maker(s, created, l.Name + "Created", $"static a => new {l.Name}Created((({l.AggregateFqn})a).Id)", ",");
        Maker(s, updated, l.Name + "Updated",
            $"static (a, members, before) => new {l.Name}Updated((({l.AggregateFqn})a).Id, new global::Rask.Data.Changes<{l.AggregateFqn}>(members, before))",
            ",");
        Maker(s, deleted, l.Name + "Deleted", $"static (a, was) => new {l.Name}Deleted((({l.AggregateFqn})a).Id, ({l.ReadFqn})was!)", ");");
        s.AppendLine("}");
        return s.ToString();
    }

    private static bool Owned(Lifecycle l, string suffix) => !l.Taken.Contains(suffix, System.StringComparer.Ordinal);

    // An event the app took the name of is registered as none.
    private static void Maker(StringBuilder s, bool owned, string name, string make, string end) =>
        s.Append("            ").Append(owned ? "typeof(" + name + "), " + make : "null, null").AppendLine(end);

    private static void Event(StringBuilder s, Lifecycle l, string suffix, string summary, string parameters)
    {
        s.Append("/// <summary>").Append(summary).AppendLine("</summary>");
        s.AppendLine("/// <remarks>Generated. Published only when something handles it: a <c>static Task On(E e)</c>, a page, a test's fake.</remarks>");

        s.Append(l.Accessibility).Append(" sealed record ").Append(l.Name).Append(suffix).Append('(').Append(parameters)
            .AppendLine(") : global::Rask.IEvent;");
        s.AppendLine();
    }

    private sealed record Lifecycle(
        string AggregateFqn,
        string Name,
        string Namespace,
        string Accessibility,
        string IdType,
        string ReadFqn,
        EquatableArray<string> Taken,
        SymbolLocation? Location);
}
