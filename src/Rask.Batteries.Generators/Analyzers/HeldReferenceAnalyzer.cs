using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK269 — an entity stores the typed id of another aggregate, or of a child of another aggregate —
///     <c>public VehicleId? VehicleId { get; private set; }</c>, <c>public VehicleId? Truck { get; private set; }</c>,
///     <c>public PistolId PistolId { get; private set; }</c> — where a reference to either is one
///     <c>public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }</c>: an error. RASK196 — an entity holds another
///     aggregate's plain key by hand (<c>public int DriverId</c>), the aggregate found by its name or by the relationship
///     <c>Configure</c> writes out: a suggestion.
/// </summary>
/// <remarks>
///     <para>
///         A typed id names its entity by its type alone (the one aggregate or child keyed by it), so storing it is always a
///         reference, whatever the property is called: RASK269 says so as an error. A plain key names it only by a
///         convention — a relationship <c>Configure</c> writes out by its <c>HasOne&lt;T&gt;()</c>, or the id's name, the
///         aggregate it is named after exactly or the longest one its name ends in — so RASK196 only suggests the move.
///     </para>
///     <para>
///         Neither is reported for the row's own id, a part of a key of several columns, a computed or <c>[NotMapped]</c>
///         property, the tenant's (<c>IBelongsTo&lt;Tenant&gt;</c>), a child's way back to the root holding it, or an
///         aggregate's id of a child it holds itself — what RASK194 refuses a <c>BelongsTo</c> for. Both carry what the
///         quick-fix needs — the reference's name and the aggregate — only where the move is no migration and leaves the
///         read face as it was: an id named <c>{X}Id</c>, whose reference <c>X</c> is mapped to the same column, and a
///         free name for it.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HeldReferenceAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's property naming the reference the id becomes — <c>Vehicle</c>.</summary>
    public const string NavigationProperty = "Navigation";

    /// <summary>The diagnostic's property holding the metadata name of the aggregate, or the child of one, referred to.</summary>
    public const string TargetProperty = "Target";

    private const string NotMappedAttribute = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    /// <summary>RASK269: Another aggregate's or its child's typed id stored by hand.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public ProductId Product { get; private set; }   // RASK269
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Product> Product { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask269 = new(
        "RASK269",
        "Another aggregate's or its child's typed id stored by hand",
        "'{0}.{1}' stores the id of the {6} '{2}' — store a reference to another aggregate, or to a child of one, as "
        + "BelongsTo<{2}>: declare 'public {3} {4} {{ get; private set; }}'{5}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Every reference an aggregate or one of its children stores to another aggregate, or to a child of "
                     + "another aggregate, is a BelongsTo<X>, never X's typed id: public BelongsTo<X>? X { get; private set; } "
                     + "is mapped to the column XId "
                     + "— the same name, type and constraint a hand-written XId had, so the move is no migration — as a "
                     + "relationship that never cascades, read through the read face (Include(x => x.X)), compared in a query "
                     + "with an id, and carried by a form as the id. A property of another name keeps its column with "
                     + "b.Property(x => x.X).HasColumnName(\"…\").",
        helpLinkUri: DiagnosticHelp.Link("RASK269"));

    /// <summary>RASK196: Another aggregate's id held by hand.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<int> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public int CustomerId { get; private set; }   // RASK196
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<int> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer> Customer { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask196 = new(
        "RASK196",
        "Another aggregate's id held by hand",
        "'{0}.{1}' holds the id of a '{2}' by hand — declare 'public {3} {4} {{ get; private set; }}', mapped to the same "
        + "column and to the relationship it stands for",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "An id of another aggregate, written by hand, is a reference no one can read but by hand. "
                     + "public BelongsTo<X>? X { get; private set; } is mapped to the same column — same name, type and "
                     + "constraint, so the move is no migration — as a relationship that never cascades, with no "
                     + "HasOne/WithMany/HasForeignKey to write; the X is read through its read face: Include(x => x.X). "
                     + "A hand-written X navigation beside the id goes too.",
        helpLinkUri: DiagnosticHelp.Link("RASK196"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask269, Rask196);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(BelongsToShape.MetadataName) is null)
            {
                return;
            }

            var aggregates = Aggregates.Of(start.Compilation);
            start.RegisterSymbolAction(ctx => Analyze(ctx, aggregates), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, Aggregates aggregates)
    {
        var entity = (INamedTypeSymbol)context.Symbol;
        if (entity is { IsStatic: true } or { IsGenericType: true } || !AggregateShape.IsEntity(entity))
        {
            return;
        }

        var configured = ConfiguredRelationships.Of(entity, context.Compilation, context.CancellationToken);
        var keyParts = CompositeKeyShape.HasCompositeKey(entity)
            ? new HashSet<string>(CompositeKeyShape.ValidPartsOf(entity).Select(static p => p.Name), StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in entity.GetMembers().OfType<IPropertySymbol>())
        {
            if (keyParts.Contains(property.Name) ||
                property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken) is not PropertyDeclarationSyntax declaration)
            {
                continue;
            }

            if (aggregates.KeyedBy(NullableShape.Underlying(property.Type)) is { } typed)
            {
                if (IsStored(property, declaration) && !IsOwnKey(property) && MayName(entity, typed))
                {
                    Report(context, Rask269, entity, property, declaration, typed);
                }
            }
            else if (AggregateShape.IsMappedEntity(entity) && IsHeldId(property) &&
                     Target(entity, property, configured, aggregates) is { } target && MayName(entity, target) && HasFreeName(entity, target, property))
            {
                Report(context, Rask196, entity, property, declaration, target);
            }
        }
    }

    // The quick-fix's properties ride along only where the move keeps the column: an {X}Id becoming X, a name that is free.
    private static void Report(
        SymbolAnalysisContext context, DiagnosticDescriptor descriptor, INamedTypeSymbol entity, IPropertySymbol property,
        PropertyDeclarationSyntax declaration, INamedTypeSymbol target)
    {
        var suffixed = EndsInKeySuffix(property);
        var navigation = suffixed ? property.Name.Substring(0, property.Name.Length - BelongsToShape.KeySuffix.Length) : property.Name;
        var type = "BelongsTo<" + target.Name + ">" + (NullableShape.IsNullable(property.Type) ? "?" : "");
        var properties = suffixed && HasFreeName(entity, target, property)
            ? ImmutableDictionary<string, string?>.Empty.Add(NavigationProperty, navigation).Add(TargetProperty, MetadataName(target))
            : ImmutableDictionary<string, string?>.Empty;
        var column = suffixed ? "" : $", and keep its column with b.Property(x => x.{navigation}).HasColumnName(\"{property.Name}\")";

        var kind = AggregateShape.IsAggregate(target) ? "aggregate" : "child entity";

        context.ReportDiagnostic(Diagnostic.Create(
            descriptor, declaration.Identifier.GetLocation(), properties, entity.Name, property.Name, target.Name, type, navigation, column, kind));
    }

    // A column of the row: an instance property EF Core maps — public to read, with a setter or a field of its own, not
    // computed, not [NotMapped], not the tenant's.
    private static bool IsStored(IPropertySymbol property, PropertyDeclarationSyntax declaration) =>
        property is { IsStatic: false, IsIndexer: false, IsOverride: false, DeclaredAccessibility: Accessibility.Public } &&
        property.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
        (property.SetMethod is not null || BelongsToShape.IsGetOnlyAuto(declaration)) &&
        !string.Equals(property.Name, AggregateShape.TenantColumn, StringComparison.Ordinal) &&
        !property.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.ToDisplayString(), NotMappedAttribute, StringComparison.Ordinal));

    // The row's own key, which a base declares and a derived entity may restate.
    private static bool IsOwnKey(IPropertySymbol property) => string.Equals(property.Name, "Id", StringComparison.Ordinal);

    // A plain {X}Id the entity declares: public to read, not the row's own key, not the tenant's.
    private static bool IsHeldId(IPropertySymbol property) =>
        property is { IsStatic: false, IsIndexer: false, IsOverride: false, DeclaredAccessibility: Accessibility.Public } &&
        property.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
        EndsInKeySuffix(property) &&
        !string.Equals(property.Name, AggregateShape.TenantColumn, StringComparison.Ordinal);

    private static bool EndsInKeySuffix(IPropertySymbol property) =>
        property.Name.Length > BelongsToShape.KeySuffix.Length && property.Name.EndsWith(BelongsToShape.KeySuffix, StringComparison.Ordinal);

    // The aggregate a plain key names, as the read face would settle it: Configure, then its name. A typed id is RASK269's,
    // to a child of another aggregate too; a plain key names only an aggregate here, a child's name being no convention.
    private static INamedTypeSymbol? Target(
        INamedTypeSymbol entity, IPropertySymbol property, IReadOnlyList<ReadRelationship> configured, Aggregates aggregates)
    {
        var key = NullableShape.Underlying(property.Type);
        var navigation = property.Name.Substring(0, property.Name.Length - BelongsToShape.KeySuffix.Length);

        var stated = configured.FirstOrDefault(r =>
            r.Navigation is null && r.ForeignKeys.Count == 1 && string.Equals(r.ForeignKeys[0], property.Name, StringComparison.Ordinal));
        if (stated is not null)
        {
            // The read face names it by the id only when the id ends in the target's last word; any other name would move.
            return aggregates.Named(stated.PrincipalTypeName) is { } principal &&
                   navigation.EndsWith(LastWord(principal.Name), StringComparison.Ordinal) &&
                   SameKey(principal, key)
                ? principal
                : null;
        }

        return aggregates.ByName(navigation) is { } named && SameKey(named, key) && !IsOwnId(entity, named, navigation) ? named : null;
    }

    // A target a BelongsTo may name from here (RASK194): not the tenant (IBelongsTo<Tenant> keeps that), not the root
    // holding this row, and not a child this row holds itself — each reaches the other already.
    private static bool MayName(INamedTypeSymbol entity, INamedTypeSymbol target) =>
        !target.AllInterfaces.Any(static i => string.Equals(i.Name, "ITenant", StringComparison.Ordinal)) &&
        !BelongsToShape.HoldsAsChild(target, entity) &&
        (AggregateShape.IsAggregate(target) || !BelongsToShape.HoldsAsChild(entity, target));

    // A member of the reference's name is only the hand-written navigation to the same aggregate, which the move replaces.
    private static bool HasFreeName(INamedTypeSymbol entity, INamedTypeSymbol target, IPropertySymbol property)
    {
        var navigation = property.Name.Substring(0, property.Name.Length - BelongsToShape.KeySuffix.Length);
        return entity.GetMembers(navigation).All(m =>
            m is IPropertySymbol held && SymbolEqualityComparer.Default.Equals(NullableShape.Underlying(held.Type), target));
    }

    private static bool IsOwnId(INamedTypeSymbol entity, INamedTypeSymbol target, string navigation) =>
        SymbolEqualityComparer.Default.Equals(entity, target) && string.Equals(navigation, entity.Name, StringComparison.Ordinal);

    private static bool SameKey(INamedTypeSymbol aggregate, ITypeSymbol key) =>
        AggregateShape.TryGetIdType(aggregate, out var id) && SymbolEqualityComparer.Default.Equals(id, key);

    // ForeignTaxCategory -> Category, as ConfiguredReferences settles a configured navigation's name.
    private static string LastWord(string name)
    {
        for (var i = name.Length - 1; i > 0; i--)
        {
            if (char.IsUpper(name[i]))
            {
                return name.Substring(i);
            }
        }

        return name;
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        var names = new List<string>();
        for (var current = type; current is not null; current = current.ContainingType)
        {
            names.Insert(0, current.MetadataName);
        }

        var name = string.Join("+", names);
        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + name : name;
    }

    /// <summary>The compilation's own aggregates by name; its aggregates and children by key type.</summary>
    private sealed class Aggregates
    {
        private readonly Dictionary<string, INamedTypeSymbol?> _byName = new(StringComparer.Ordinal);
        private readonly Dictionary<ITypeSymbol, INamedTypeSymbol?> _byKey = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<string, INamedTypeSymbol> _byFullName = new(StringComparer.Ordinal);

        public static Aggregates Of(Compilation compilation)
        {
            var found = new Aggregates();
            found.Walk(compilation.Assembly.GlobalNamespace);
            return found;
        }

        public INamedTypeSymbol? KeyedBy(ITypeSymbol key) => _byKey.TryGetValue(key, out var aggregate) ? aggregate : null;

        public INamedTypeSymbol? Named(string fullyQualified) => _byFullName.TryGetValue(fullyQualified, out var aggregate) ? aggregate : null;

        // The aggregate named exactly, else the longest one the name ends in; two of one length say nothing.
        public INamedTypeSymbol? ByName(string name)
        {
            if (_byName.TryGetValue(name, out var exact))
            {
                return exact;
            }

            var suffixes = _byName.Where(p => p.Key.Length < name.Length && name.EndsWith(p.Key, StringComparison.Ordinal))
                .GroupBy(static p => p.Key.Length)
                .OrderByDescending(static g => g.Key)
                .FirstOrDefault();
            return suffixes?.Count() == 1 ? suffixes.First().Value : null;
        }

        private void Walk(INamespaceSymbol space)
        {
            foreach (var member in space.GetMembers())
            {
                if (member is INamespaceSymbol nested)
                {
                    Walk(nested);
                }
                else if (member is INamedTypeSymbol type)
                {
                    Add(type);
                }
            }
        }

        private void Add(INamedTypeSymbol type)
        {
            foreach (var nested in type.GetTypeMembers())
            {
                Add(nested);
            }

            if (!AggregateShape.IsMappedEntity(type) || !AggregateShape.TryGetIdType(type, out var key) || key is null)
            {
                return;
            }

            // A typed id keys one entity — an aggregate, or a child of one; one that keys two settles nothing.
            var typed = key is INamedTypeSymbol { SpecialType: SpecialType.None } named &&
                        !string.Equals(named.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal);
            if (typed)
            {
                _byKey[key] = _byKey.ContainsKey(key) ? null : type;
            }

            if (AggregateShape.IsAggregate(type))
            {
                _byName[type.Name] = _byName.ContainsKey(type.Name) ? null : type;
                _byFullName[type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)] = type;
            }
        }
    }
}
