using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The aggregate boundary, guarded by the build: RASK319 — a <c>HasMany&lt;X&gt;</c> whose <c>X</c> is an aggregate of
///     its own; RASK320 — one entity held by the <c>HasMany</c> of more than one parent; RASK321 — <c>OnDelete(DeleteBehavior.Cascade)</c> (or <c>ClientCascade</c>) on a key from one aggregate to
///     another. All three errors.
/// </summary>
/// <remarks>
///     <para>
///         Inside an aggregate the root holds its parts — <c>HasMany&lt;X&gt;</c> — and saves and deletes them with
///         itself. Across aggregates one only holds the other's key (<c>BelongsTo&lt;X&gt;</c>): it never lists it, and
///         never deletes it. A <c>HasOne&lt;X&gt;</c> only reads the one row that names this one, so it is no part and
///         may be of another aggregate.
///     </para>
///     <para>
///         RASK320 and RASK321 need every parent of the compilation, so they are reported as it ends: a build shows them,
///         the editor's live analysis may not. An entity no <c>HasMany</c> holds belongs to no aggregate the
///         analyzer knows of, and a cascade to or from it is left alone.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AggregateBoundaryAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK319's id: a <c>HasMany</c> of another aggregate.</summary>
    public const string AggregateHeldId = "RASK319";

    /// <summary>RASK320's id: an entity with more than one parent.</summary>
    public const string ManyParentsId = "RASK320";

    /// <summary>RASK321's id: a cascade across aggregates.</summary>
    public const string CascadeAcrossId = "RASK321";

    private const string DataNamespace = "Rask.Data";

    /// <summary>An aggregate holds another aggregate as its part: '{0}.{1}' is a {2}&lt;{3}&gt;, and {3} is its own aggregate: reference it with BelongsTo on the side that belongs, or hold its keys in a part (a link row).</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public sealed partial class Customer : Aggregate<CustomerId>
    /// {
    ///     public HasMany<Order> Orders { get; } = [];   // RASK319
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer> Customer { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor AggregateHeld = new(
        AggregateHeldId,
        "An aggregate holds another aggregate as its part",
        "'{0}.{1}' is a {2}<{3}>, and {3} is its own aggregate: reference it with BelongsTo on the side that belongs, or hold its keys in a part (a link row)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "HasMany<X> lists the aggregate's own parts: loaded, saved and deleted with it. An "
                     + "aggregate has its own version, rules and writes, so another one is never a part — the side that "
                     + "belongs holds the key (BelongsTo<X>), and the other reads it back through a query.",
        helpLinkUri: DiagnosticHelp.Link(AggregateHeldId));

    /// <summary>An entity is the part of more than one parent: '{0}' is held by {1} — an entity is the part of one parent: split the type, one child type per parent (rows .</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Line : Entity<Guid>;
    ///
    /// public sealed partial class Cart : Aggregate<CartId>
    /// {
    ///     public HasMany<Line> Lines { get; } = [];   // RASK320
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<Line> Lines { get; } = [];   // RASK320
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class CartLine : Entity<Guid>;
    ///
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Cart : Aggregate<CartId>
    /// {
    ///     public HasMany<CartLine> Lines { get; } = [];
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor ManyParents = new(
        ManyParentsId,
        "An entity is the part of more than one parent",
        "'{0}' is held by {1} — an entity is the part of one parent: split the type, one child type per parent (rows "
        + "that each have one parent); or, for a row that is really shared, build an aggregate around it that the "
        + "others reference with BelongsTo; a rule across parents is a range saying Exclusive<…, Tenant>",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An entity has no identity outside its aggregate: its parent loads, saves and deletes it. Two parents "
                     + "listing the same entity type make one row the part of two aggregates, each saving it on its own "
                     + "version — the boundary drawn twice.",
        helpLinkUri: DiagnosticHelp.Link(ManyParentsId),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>A delete cascades across aggregates: '{0}' cascades a delete between '{1}' (aggregate {2}) and '{3}' (aggregate {4}) — across aggregates a non-null .</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public BelongsTo<Product> Product { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<OrderLine> b) =>
    ///         b.Reference(l => l.Product).OnDelete(DeleteBehavior.Cascade);   // RASK321
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public BelongsTo<Product> Product { get; private set; }
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor CascadeAcross = new(
        CascadeAcrossId,
        "A delete cascades across aggregates",
        "'{0}' cascades a delete between '{1}' (aggregate {2}) and '{3}' (aggregate {4}) — across aggregates a non-null "
        + "reference refuses the delete, and a nullable one is cleared by the deleted aggregate's event: drop the "
        + "OnDelete({5})",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A cascade deletes rows of another aggregate behind its back: none of its rules are asked, none of its "
                     + "events are raised, and its version is not checked. Inside one aggregate the cascade is how its "
                     + "parts go with it; across two, the reference refuses the delete (NoAction, the default), or — when "
                     + "it is nullable — the other aggregate lets go of it from the deleted one's event.",
        helpLinkUri: DiagnosticHelp.Link(CascadeAcrossId),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(AggregateHeld, ManyParents, CascadeAcross);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Entity`1") is null)
            {
                return;
            }

            var parts = new ConcurrentBag<Part>();
            var cascades = new ConcurrentBag<Cascade>();
            start.RegisterSymbolAction(c => Holders(c, parts), SymbolKind.NamedType);
            start.RegisterOperationAction(c => Cascades(c, cascades), OperationKind.Invocation);
            start.RegisterCompilationEndAction(end => Report(end, [.. parts], [.. cascades]));
        });
    }

    // Every part a type declares — HasMany<X> — and RASK319 for one that is an aggregate.
    private static void Holders(SymbolAnalysisContext context, ConcurrentBag<Part> parts)
    {
        var owner = (INamedTypeSymbol)context.Symbol;
        if (!AggregateShape.IsEntity(owner))
        {
            return;
        }

        foreach (var property in owner.GetMembers().OfType<IPropertySymbol>())
        {
            if (property is { IsStatic: true } or { IsIndexer: true } || PartOf(property.Type) is not { } part)
            {
                continue;
            }

            var (kind, held) = part;
            var location = property.Locations.FirstOrDefault();
            if (AggregateShape.IsAggregate(held))
            {
                context.ReportDiagnostic(Diagnostic.Create(AggregateHeld, location, owner.Name, property.Name, kind, held.Name));
                continue;
            }

            parts.Add(new Part(owner, property, held, location));
        }
    }

    // HasMany<X> of Rask.Data, and its X — an entity. A HasOne<X> only reads the row that names this one: no part.
    private static (string Kind, INamedTypeSymbol Held)? PartOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "HasMany", TypeArguments.Length: 1 } part &&
        string.Equals(part.ContainingNamespace?.ToDisplayString(), DataNamespace, StringComparison.Ordinal) &&
        part.TypeArguments[0] is INamedTypeSymbol held && AggregateShape.IsEntity(held)
            ? (part.Name, held)
            : null;

    // `….OnDelete(DeleteBehavior.Cascade)` (or ClientCascade) on a relationship a Configure declares: the two entities it joins.
    private static void Cascades(OperationAnalysisContext context, ConcurrentBag<Cascade> cascades)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.Name is not "OnDelete" ||
            Unwrapped(Argument(call, 0)) is not IFieldReferenceOperation
            {
                Field: { Name: "Cascade" or "ClientCascade" } behavior,
            } ||
            behavior.ContainingType?.Name is not "DeleteBehavior" ||
            Joined(Receiver(call)) is not { } joined)
        {
            return;
        }

        cascades.Add(new Cascade(joined.Entity, joined.Other, behavior.Name, call.Syntax.GetLocation()));
    }

    // The builder's entity and the entity the chain relates it to: b.HasOne<X>()…, b.HasMany(x => x.Lines)…,
    // b.Reference(x => x.Pistol).
    private static (INamedTypeSymbol Entity, INamedTypeSymbol Other)? Joined(IOperation? receiver)
    {
        INamedTypeSymbol? related = null;
        while (receiver is IInvocationOperation step)
        {
            if (step.TargetMethod.Name is "HasOne" or "HasMany" or "Reference" && Related(step) is { } found)
            {
                related = found;
            }

            receiver = Receiver(step);
        }

        return Builder(receiver) is { } entity && related is not null && AggregateShape.IsEntity(related)
            ? (entity, related)
            : null;
    }

    // HasOne<X>(), HasMany(x => x.Lines) and Reference(x => x.Pistol) all name it as their last type argument.
    private static INamedTypeSymbol? Related(IInvocationOperation step) =>
        step.TargetMethod is { IsGenericMethod: true } method &&
        method.TypeArguments[method.TypeArguments.Length - 1] is INamedTypeSymbol named && AggregateShape.IsEntity(named)
            ? named
            : null;

    private static void Report(CompilationAnalysisContext context, IReadOnlyList<Part> parts, IReadOnlyList<Cascade> cascades)
    {
        var parents = new Dictionary<INamedTypeSymbol, List<Part>>(SymbolEqualityComparer.Default);
        foreach (var part in parts)
        {
            if (!parents.TryGetValue(part.Held, out var held))
            {
                parents[part.Held] = held = [];
            }

            held.Add(part);
        }

        foreach (var pair in parents)
        {
            var owners = pair.Value.Select(static p => p.Owner).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
            if (owners.Count < 2)
            {
                continue;
            }

            var named = string.Join(" and ", pair.Value.Select(static p => "'" + p.Owner.Name + "." + p.Property.Name + "'").OrderBy(static n => n, StringComparer.Ordinal));
            foreach (var part in pair.Value)
            {
                context.ReportDiagnostic(Diagnostic.Create(ManyParents, part.Location, pair.Key.Name, named));
            }
        }

        foreach (var cascade in cascades)
        {
            if (RootOf(cascade.Entity, parents) is { } from && RootOf(cascade.Other, parents) is { } to &&
                !SymbolEqualityComparer.Default.Equals(from, to))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    CascadeAcross, cascade.Location, "OnDelete(DeleteBehavior." + cascade.Behavior + ")",
                    cascade.Entity.Name, from.Name, cascade.Other.Name, to.Name, "DeleteBehavior." + cascade.Behavior));
            }
        }
    }

    // The aggregate an entity is part of: itself for an aggregate, its one parent's root for a part; null for an entity no
    // part names (or one with several parents, RASK320's), which the analyzer cannot place.
    private static INamedTypeSymbol? RootOf(INamedTypeSymbol entity, Dictionary<INamedTypeSymbol, List<Part>> parents)
    {
        var current = entity;
        for (var depth = 0; depth < 8; depth++)
        {
            if (AggregateShape.IsAggregate(current))
            {
                return current;
            }

            if (!parents.TryGetValue(current, out var held) ||
                held.Select(static p => p.Owner).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).Skip(1).Any())
            {
                return null;
            }

            current = held[0].Owner;
        }

        return null;
    }

    private sealed record Part(INamedTypeSymbol Owner, IPropertySymbol Property, INamedTypeSymbol Held, Location? Location);

    private sealed record Cascade(INamedTypeSymbol Entity, INamedTypeSymbol Other, string Behavior, Location Location);
}
