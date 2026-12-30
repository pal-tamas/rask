using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Builds the EF Core model from the <c>Rask.Data.Entity&lt;TId&gt;</c> types in the compilation, so an app declares
/// aggregates and nothing else — no <c>DbContext</c>, no <c>DbSet</c> property, no
/// <c>IEntityTypeConfiguration</c> class, no registration.
/// </summary>
/// <remarks>
/// <para>
/// Emits a per-assembly <c>[ModuleInitializer]</c> that contributes to <c>Rask.Data.ModelRegistry</c>:
/// each entity is mapped, every value-object property becomes a complex property (no marker — see
/// <c>AggregateShape.IsValueObjectType</c>), its strongly-typed id gets a value converter, and its own static
/// <c>Configure</c> is called last.
/// </para>
/// <para>
/// Generated calls, never reflection. An assembly scan would be removed or mis-answered by the trimmer,
/// and the symptom is a missing table or an unconverted key with a green build.
/// </para>
/// </remarks>
[Generator]
public sealed partial class ModelRegistryGenerator : IIncrementalGenerator
{
    private const string BuilderType = "EntityTypeBuilder";
    private const string BuilderNamespace = "Microsoft.EntityFrameworkCore.Metadata.Builders";

    /// <summary>RASK072: Entity Configure method will not be called.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    ///
    ///     public void Configure(EntityTypeBuilder<Product> builder) => builder.HasIndex(p => p.Name).IsUnique();   // RASK072
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    ///
    ///     public static void Configure(EntityTypeBuilder<Product> builder) => builder.HasIndex(p => p.Name).IsUnique();
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask072 = new(
        "RASK072",
        "Entity Configure method will not be called",
        "'{0}.Configure' {1}, so Rask cannot call it and this entity's mapping rules never reach the "
        + "model; declare it as 'public static void Configure(EntityTypeBuilder<{0}> builder)'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Rask maps every entity it finds and calls a static Configure on it for the rules that "
                     + "are that entity's own. The method is matched by signature, so one that is an instance "
                     + "method, is private, or takes something other than EntityTypeBuilder<TSelf> is simply "
                     + "not found. Without this warning the build stays green, the table is created from "
                     + "conventions alone, and the missing index or length is discovered in production.",
        helpLinkUri: DiagnosticHelp.Link("RASK072"));

    /// <summary>RASK073: Strongly-typed id has no usable value.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public readonly record struct ProductId(Guid Value, string Label);   // RASK073
    ///
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public readonly record struct ProductId(Guid Value);
    ///
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask073 = new(
        "RASK073",
        "Strongly-typed id has no usable value",
        "'{0}' is used as an entity's id but {1}, so Rask cannot build a value converter for it and EF "
        + "Core will refuse the model; give it a single public property (or field) holding the stored "
        + "value and a constructor taking that value",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A strongly-typed id is converted to its underlying value by a generated converter, "
                     + "which needs two things it can see: one property to read the value from, and one "
                     + "constructor to put it back. Reported here rather than left to EF Core, whose own "
                     + "message names the property and not the reason.",
        helpLinkUri: DiagnosticHelp.Link("RASK073"));

    /// <summary>RASK090: DbContext set name cannot be generated.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// namespace Shop.Sales
    /// {
    ///     public sealed partial class Order : Aggregate<OrderId> { }   // RASK090
    /// }
    ///
    /// namespace Shop.Warehouse
    /// {
    ///     public sealed partial class Order : Aggregate<OrderId> { }   // RASK090
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// namespace Shop.Sales
    /// {
    ///     public sealed partial class Order : Aggregate<OrderId> { }
    /// }
    ///
    /// namespace Shop.Warehouse
    /// {
    ///     public sealed partial class Shipment : Aggregate<ShipmentId> { }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask090 = new(
        "RASK090",
        "DbContext set name cannot be generated",
        "'db.{1}' is not generated for '{0}' because {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Every mapped entity gets a named set on DbContext — db.Orders beside db.Set<Order>() — "
                     + "from one documented rule, because an irregular guess is worse than a predictable one. "
                     + "A name two entities land on, or one DbContext already declares, is the case that rule "
                     + "cannot serve: renaming quietly would leave an accessor nobody could predict, and "
                     + "emitting it anyway would give a name that means something other than it says. Rask "
                     + "generates neither and says so; Set<T>() is unambiguous and still there.",
        helpLinkUri: DiagnosticHelp.Link("RASK090"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var candidates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, _) => GetCandidate(ctx))
            .Where(static candidate => candidate is not null)
            .Select(static (candidate, _) => candidate!);

        // `RaskReadFacesOnly` assemblies map their own tables by hand (Rask.Auth's AddRaskAuth does), so a
        // contribution from here would map them a SECOND time — and into every app that merely references
        // the package, auth switched off included, because the contribution is registered by a module
        // initializer that runs when the assembly loads.
        context.RegisterSourceOutput(
            candidates.Collect().Combine(ReadFacesOnly.Of(context)),
            static (spc, pair) =>
            {
                if (!pair.Right)
                {
                    Emit(spc, pair.Left);
                }

                // Always: this records what a type asked for and maps nothing, so it is as safe in a
                // read-faces-only package as anywhere — and an append-only battery table is exactly the
                // case it exists for.
                EmitConventions(spc, pair.Left);
            });
    }

    private static Candidate? GetCandidate(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        // An abstract entity is a base in somebody's hierarchy, not a table. An open generic cannot be
        // mapped as itself, and a closed one has no declaration site to be named at — both skipped
        // silently, because a shared generic base is an ordinary way to factor columns out.
        if (!AggregateShape.IsMappedEntity(symbol) || !AggregateShape.TryGetIdType(symbol, out var idType))
        {
            return null;
        }

        var name = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var (configures, configureProblem) = FindConfigure(symbol, name);
        var valueObjects = ValueObjectPaths(symbol, out var unbuildable, out var referenceValues);
        var (secrets, hashedValues) = StoredOnlyHeldBy(symbol);

        return new Candidate(
            name,
            symbol.Name,
            symbol.ContainingNamespace.IsGlobalNamespace
                ? ""
                : symbol.ContainingNamespace.ToDisplayString(),
            symbol.DeclaredAccessibility == Accessibility.Public,
            configures,
            configureProblem,
            SymbolLocation.From(symbol),
            valueObjects,
            StronglyTypedId.For(idType, ctx.SemanticModel.Compilation),
            AggregateShape.TraitsOf(symbol),
            AggregateShape.TenantKeyOf(symbol, ctx.SemanticModel.Compilation),
            AggregateShape.TenantOf(symbol)?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            ValueCollections(symbol),
            ChildTypeNamesOf(symbol),
            ChildFieldsOf(symbol),
            AggregateShape.IsAggregate(symbol),
            unbuildable,
            referenceValues,
            secrets,
            hashedValues,
            UniquesOf(symbol),
            InitializersOf(symbol, ctx.SemanticModel),
            ExclusivesOf(symbol),
            ArchivedAtOwnerOf(symbol),
            AggregateShape.ArchivedAtOf(symbol) is { } archivedAt && AggregateShape.BackingFieldOf(archivedAt) is not null,
            AggregateShape.ArchivedAtOf(symbol) is { } declared
                ? declared.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "?"
                : null,
            AggregateShape.ArchivedAtOf(symbol) is { } stamped ? ArchivedAtValueOf(stamped.Type) : null,
            UnsetStampsOf(symbol));
    }

    // The stamps the class declares as auto-properties of a moment — `public Moment CreatedAt { get; }` — which hold null
    // until a save stamps them. Registered so every new entity starts them at StampColumn.Unset, as Rask's own tables
    // write it: a context without Rask's interceptors then writes that instant, never NULL into a NOT NULL column, and
    // Rask's interceptor still stamps over it. A stamp that is no auto-property, held by a generic class (no accessor can
    // name it) or of a moment of the app's own with no constructor taking a DateTime is left as it is.
    private static EquatableArray<UnsetStamp> UnsetStampsOf(INamedTypeSymbol symbol)
    {
        var found = new List<UnsetStamp>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var type = symbol; type is not null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (!AggregateShape.IsStamp(property) || !AggregateShape.IsMoment(property.Type) ||
                    property.Type.IsValueType || property.ContainingType.IsGenericType ||
                    AggregateShape.BackingFieldOf(property) is null || !names.Add(property.Name) ||
                    UnsetValueOf(property.Type) is not { } value)
                {
                    continue;
                }

                var moment = property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
                found.Add(new UnsetStamp(
                    property.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    property.Name,
                    moment.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "?",
                    value));
            }
        }

        return new EquatableArray<UnsetStamp>([.. found]);
    }

    // StampColumn.Unset as the stamp's own type: itself for a Moment, and a moment of the app's own made from its instant.
    private static string? UnsetValueOf(ITypeSymbol type)
    {
        var moment = (INamedTypeSymbol)type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        if (moment is { Name: "Moment", ContainingNamespace: { Name: "Values", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } })
        {
            return "unset";
        }

        return moment.InstanceConstructors.Any(static c => c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal &&
                                                           c.Parameters.Length == 1 && c.Parameters[0].Type.SpecialType == SpecialType.System_DateTime)
            ? "new " + moment.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "(unset.Utc.UtcDateTime)"
            : null;
    }

    // What Archive()'s moment — Moment.Now, a Moment — is written into the ArchivedAt as: itself for a Moment, and for a
    // moment of the app's own, declared from it, that moment made from its instant through the constructor that takes one
    // (`new ShelvedAt(at.Utc.UtcDateTime)`), never a cast a Moment would fail.
    private static string ArchivedAtValueOf(ITypeSymbol type)
    {
        var moment = (INamedTypeSymbol)type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        var name = moment.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (moment is { Name: "Moment", ContainingNamespace: { Name: "Values", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } })
        {
            return "at";
        }

        return moment.InstanceConstructors.Any(static c => c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal &&
                                                           c.Parameters.Length == 1 && c.Parameters[0].Type.SpecialType == SpecialType.System_DateTime)
            ? "at is null ? null : new " + name + "(at.Utc.UtcDateTime)"
            : "(" + name + "?)at";
    }

    // The class that declares the entity's ArchivedAt, when Rask can write it — the auto-property's backing field
    // (`public Moment? ArchivedAt { get; }`), else its setter — which Entity<TId>.Archive() and Restore() write
    // through an [UnsafeAccessor] (no reflection). Null when the entity is no archive, its ArchivedAt has neither, or a
    // generic class declares it, which an accessor cannot name.
    private static string? ArchivedAtOwnerOf(INamedTypeSymbol symbol) =>
        AggregateShape.ArchivedAtOf(symbol) is { ContainingType: { IsGenericType: false } owner } archivedAt &&
        (archivedAt.SetMethod is not null || AggregateShape.BackingFieldOf(archivedAt) is not null)
            ? owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            : null;

    // The child entities this aggregate holds. Needed because tenancy is declared on the ROOT and a child
    // has to take its root's answer: a child is part of that aggregate, so it belongs to whichever tenant the
    // root does — through its own TenantId when it declares one, through its parent's when it does not.
    private static EquatableArray<string> ChildTypeNamesOf(INamedTypeSymbol entity)
    {
        var names = new List<string>();

        foreach (var member in GeneratedModelShape.Properties(entity))
        {
            if (GeneratedModelShape.DescribeChild(entity, member) is { } child)
            {
                names.Add(child.ChildType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            }
        }

        return new EquatableArray<string>([.. names]);
    }

    // The children held behind a field EF Core's convention cannot pair with the navigation by name — `_items` behind
    // `Lines` — on the entity or on any base, generic ones included. A field it does pair (`lines`, `_lines`, `_Lines`,
    // `m_lines`, `m_Lines`) is left to it.
    private static EquatableArray<ChildFieldSpec> ChildFieldsOf(INamedTypeSymbol entity)
    {
        var fields = GeneratedModelShape.Properties(entity)
            .Select(p => GeneratedModelShape.DescribeChild(entity, p))
            .Where(static c => c is { Access: ModelChildAccess.Field, Field: { } field } && !PairedByName(c.Name, field.Name))
            .Select(static c => new ChildFieldSpec(c!.Name, c.Field!.Name))
            .ToArray();

        return new EquatableArray<ChildFieldSpec>(fields);
    }

    private static bool PairedByName(string navigation, string field)
    {
        var camel = char.ToLowerInvariant(navigation[0]) + navigation.Substring(1);
        string[] paired = [camel, "_" + camel, "_" + navigation, "m_" + camel, "m_" + navigation];
        return paired.Contains(field, StringComparer.Ordinal);
    }

    // Every collection of values the entity holds, read here rather than at runtime: deciding whether an
    // element type is a value object needs the same rule the rest of the generator applies, and a second
    // implementation over reflection would be free to disagree with it.
    private static EquatableArray<ValueCollectionSpec> ValueCollections(INamedTypeSymbol entity)
    {
        var collections = GeneratedModelShape.ValueCollectionsOf(entity)
            .Select(static c => new ValueCollectionSpec(
                c.Name,
                c.Field?.Name,
                c.ValueObject?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                c.ValueObject is not null && !HasListBehind(c) ? SymbolLocation.From(c.Property) : null))
            .ToArray();

        return new EquatableArray<ValueCollectionSpec>(collections);
    }

    // Every path from the entity down to a value-object property, so nested value objects are mapped all
    // the way. Depth-limited and cycle-guarded: a value object referring to its own type would otherwise
    // walk forever, and a deep graph is a modelling mistake rather than something to support silently.
    //
    // Each path remembers the type at every step, so the registry can drop a path whose type turns out to be a
    // strongly-typed id another entity is keyed by (that one is a converted column, not a complex type), and the
    // single stored property of a one-value type, whose column takes the property's own name.
    //
    // A value object of several values EF Core cannot build is noted on the way (RASK103): it is found exactly
    // where it would be mapped as a complex type, so nothing the mapping skips is ever reported.
    private static EquatableArray<ValueObjectPath> ValueObjectPaths(
        INamedTypeSymbol entity, out EquatableArray<UnbuildableHolder> unbuildable,
        out EquatableArray<ReferenceValue> referenceValues)
    {
        var paths = new List<ValueObjectPath>();
        var holders = new List<UnbuildableHolder>();
        var byReference = new List<ReferenceValue>();
        Walk(entity, [], [], ImmutableHashSet.Create<string>(StringComparer.Ordinal));
        unbuildable = new EquatableArray<UnbuildableHolder>([.. holders]);
        referenceValues = new EquatableArray<ReferenceValue>([.. byReference]);
        return new EquatableArray<ValueObjectPath>([.. paths]);

        void Walk(ITypeSymbol owner, ImmutableArray<string> prefix, ImmutableArray<string> types, ImmutableHashSet<string> seen)
        {
            // A price's amounts are columns of its own, in its one currency (PricingColumns), never value objects.
            if (prefix.Length >= AggregateShape.MaxValueObjectDepth || IsPricing(owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
            {
                return;
            }

            // The entity's own properties and its bases': a value object an abstract base declares is mapped on
            // every aggregate deriving from it, which is the only place it has a table.
            var properties = prefix.Length > 0
                ? AggregateShape.StoredProperties((INamedTypeSymbol)owner)
                : GeneratedModelShape.Properties(entity).Where(IsEntityColumn).Concat(OwnMomentStamps(entity));

            foreach (var property in properties)
            {
                if (AggregateShape.ValueObjectTypeOf(property.Type) is not { } type ||
                    property.GetAttributes().Any(static a =>
                        a.AttributeClass?.ToDisplayString() is "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute"))
                {
                    continue;
                }

                var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (seen.Contains(typeName))
                {
                    continue;
                }

                var singleValue = SingleValueOf(type);

                var path = prefix.Add(property.Name);
                var pathTypes = types.Add(typeName);
                paths.Add(new ValueObjectPath(
                    new EquatableArray<string>([.. path]), new EquatableArray<string>([.. pathTypes]), singleValue, Facets: FacetsOf(type, typeName),
                    DateRange: AggregateShape.IsDateRange(type),
                    ByName: prefix.Length == 0 && property.DeclaredAccessibility != Accessibility.Public));

                if (singleValue is null && UnbuildableHolderOf(type) is { } holder)
                {
                    holders.Add(holder);
                }

                if (!ComparesByValue(type))
                {
                    byReference.Add(new ReferenceValue(typeName, type.Name, SymbolLocation.From(property)));
                }

                Walk(type, path, pathTypes, seen.Add(typeName));
            }
        }
    }

    // The stamps and the ArchivedAt a class declares as a moment of its own (`public ShelvedAt? ArchivedAt { get; }`): Rask
    // writes them, so no form reads them, but their column is the moment's instant, which only this model can say —
    // StampColumn maps Rask's own Moment, and EF Core would take the record for an entity. At any accessibility, as a stamp
    // of Rask's Moment is: a private or protected one is mapped by its name (ValueObjectPath.ByName).
    private static IEnumerable<IPropertySymbol> OwnMomentStamps(INamedTypeSymbol entity)
    {
        var archivedAt = AggregateShape.ArchivedAtOf(entity);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = entity; type is not null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if ((AggregateShape.IsStamp(property) || SymbolEqualityComparer.Default.Equals(property, archivedAt)) &&
                    property is { IsStatic: false, IsIndexer: false, GetMethod: not null } && !AggregateShape.IsComputed(property) &&
                    IsOwnMoment(property.Type) && seen.Add(property.Name))
                {
                    yield return property;
                }
            }
        }
    }

    // A public instance property of the entity that holds state: a computed getter (`Total => new(…)`) is no column.

    // A moment declared from Rask's Moment, not Moment itself.
    private static bool IsOwnMoment(ITypeSymbol type) =>
        AggregateShape.IsMoment(type) &&
        type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is not INamedTypeSymbol
        {
            Name: "Moment", ContainingNamespace: { Name: "Values", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } },
        };

    private static bool IsEntityColumn(IPropertySymbol property) =>
        property is { IsStatic: false, IsIndexer: false, GetMethod: not null, DeclaredAccessibility: Accessibility.Public } &&
        !AggregateShape.IsComputed(property);

    private static bool IsPricing(string typeName) =>
        string.Equals(typeName, "global::Rask.Values.Pricing", StringComparison.Ordinal);

    // Looks for `public static void Configure(EntityTypeBuilder<TSelf>)`. Returns why a near-miss does
    // not match, so the build can say so rather than mapping by convention alone and looking fine.
    private static (bool Matches, string? Problem) FindConfigure(INamedTypeSymbol symbol, string fullyQualifiedName)
    {
        var named = symbol.GetMembers("Configure").OfType<IMethodSymbol>().ToList();
        if (named.Count == 0)
        {
            return (false, null);
        }

        if (named.Any(m => IsConfigure(m, fullyQualifiedName)))
        {
            return (true, null);
        }

        // The closest miss, reported as one reason, so the message names a single thing to change.
        var candidate = named[0];

        if (!candidate.IsStatic)
        {
            return (false, "is an instance method");
        }

        if (candidate.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected
            or Accessibility.ProtectedAndInternal)
        {
            return (false, "is not accessible from the generated model builder");
        }

        if (candidate.Parameters.Length != 1)
        {
            return (false, $"takes {candidate.Parameters.Length} parameters");
        }

        if (!candidate.ReturnsVoid)
        {
            return (false, "does not return void");
        }

        return (false, $"takes {candidate.Parameters[0].Type.ToDisplayString()} rather than the entity's builder");
    }

    private static bool IsConfigure(IMethodSymbol method, string fullyQualifiedName) =>
        method is
        {
            IsStatic: true,
            ReturnsVoid: true,
            IsGenericMethod: false,
            Parameters.Length: 1,
            DeclaredAccessibility: Accessibility.Public or Accessibility.Internal,
        }
        && method.Parameters[0].Type is INamedTypeSymbol { Name: BuilderType, TypeArguments.Length: 1 } builder
        && builder.ContainingNamespace?.ToDisplayString() is BuilderNamespace
        && string.Equals(builder.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), fullyQualifiedName, StringComparison.Ordinal);

    // The using is for HasColumnName, an extension method: the file says where it comes from itself, because an app
    // without implicit usings — or one that never imported EF Core anywhere — has no other way to find it.
    private static void AppendFileHeader(StringBuilder source)
    {
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.AppendLine("using Microsoft.EntityFrameworkCore;");
        source.AppendLine();
        source.AppendLine("namespace Rask.Data.Generated;");
        source.AppendLine();
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<Candidate> candidates)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        // Distinct because a partial class contributes one candidate per declaration, and ordered so the
        // generated file is stable across builds — an unstable one churns the incremental cache and every
        // diff that touches an entity.
        var entities = candidates
            .Distinct()
            .OrderBy(static c => c.FullyQualifiedName, StringComparer.Ordinal)
            .ToList();

        foreach (var entity in entities)
        {
            if (entity.ConfigureProblem is { } problem)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask072, entity.Location?.ToLocation(), entity.SimpleName, problem));
            }

            if (entity.Id is { Problem: { } idProblem, TypeName: { } idTypeName })
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask073, entity.Location?.ToLocation(), idTypeName, idProblem));
            }
        }

        ReportUnbuildableHolders(context, entities);

        var source = new StringBuilder();
        AppendFileHeader(source);
        source.AppendLine("/// <summary>This assembly's contribution to the Rask entity model.</summary>");
        source.AppendLine("file static class __RaskModelRegistry");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Initialize() =>");
        source.AppendLine("        global::Rask.Data.ModelRegistry.Replace(");
        source.AppendLine("            typeof(__RaskModelRegistry), MapEntities, ApplyConfigurations, ConfigureConventions);");
        source.AppendLine();
        EmitNewKeys(source, entities);

        // A strongly-typed id another entity is keyed by is a converted column wherever it appears (a foreign key
        // to Product is a ProductId too), never a complex type.
        var idTypes = new HashSet<string>(
            entities.Select(static e => e.Id.TypeName).Where(static t => t is not null).Select(static t => t!),
            StringComparer.Ordinal);

        ReportReferenceValues(context, entities, idTypes);
        ReportJsonCollectionsWithNoList(context, entities);
        EmitMapEntities(source, entities, idTypes);
        EmitConfigureConventions(source, entities);
        EmitApplyConfigurations(source, entities);

        source.AppendLine("}");

        context.AddSource("__RaskModelRegistry.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));

        EmitDbSets(context, entities);
    }

    /// <summary>
    ///     A named set on <c>DbContext</c> for every mapped entity — <c>db.Orders</c> beside the
    ///     <c>db.Set&lt;Order&gt;()</c> that still works.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Extension members, not properties on a generated context, so an application that brings its own
    ///         DbContext gets them too and nothing has to be <c>partial</c> — the same way <c>Order.Where(…)</c>
    ///         reaches the aggregate.
    ///     </para>
    ///     <para>
    ///         Emitted into the entity's own namespace, which is where code that mentions the entity is already
    ///         looking. One class per namespace, so two namespaces' entities never share a declaration.
    ///     </para>
    /// </remarks>
    private static void EmitDbSets(SourceProductionContext context, List<Candidate> entities)
    {
        foreach (var group in NamedSets(context, entities)
                     .GroupBy(static e => e.Entity.Namespace, StringComparer.Ordinal)
                     .OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var file = group.Key.Length > 0 ? "__RaskDbSets." + group.Key + ".g.cs" : "__RaskDbSets.g.cs";
            context.AddSource(file, SourceText.From(DbSetsSource(group), Encoding.UTF8));
        }
    }

    private static List<(Candidate Entity, string Name)> NamedSets(SourceProductionContext context, List<Candidate> entities)
    {
        // The name is what makes an accessor, so a name two entities claim makes none. Grouped over the whole
        // compilation rather than per namespace: the extension member is reached by name once its namespace is
        // imported, so two namespaces colliding is exactly as ambiguous as one.
        var byName = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            var name = SetNameOf(entity.SimpleName);
            if (!byName.TryGetValue(name, out var claimants))
            {
                byName[name] = claimants = [];
            }

            claimants.Add(entity);
        }

        var named = new List<(Candidate Entity, string Name)>();
        foreach (var pair in byName.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            var (name, claimants) = (pair.Key, pair.Value);

            if (claimants.Count == 1 && !IsDbContextMember(name))
            {
                named.Add((claimants[0], name));
                continue;
            }

            // A name DbContext already declares would lose silently — a member on the type itself wins over an
            // extension member — so it is refused for the same reason a clash between two entities is.
            if (claimants.Count == 1)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask090,
                    claimants[0].Location?.ToLocation(),
                    claimants[0].SimpleName,
                    name,
                    $"DbContext already declares '{name}', and a member on the type itself always wins over an "
                    + $"extension member; reach it as 'db.Set<{claimants[0].SimpleName}>()'"));
                continue;
            }

            foreach (var claimant in claimants)
            {
                var others = string.Join(
                    ", ",
                    claimants.Where(c => !ReferenceEquals(c, claimant)).Select(static c => "'" + c.SimpleName + "'"));

                context.ReportDiagnostic(Diagnostic.Create(
                    Rask090,
                    claimant.Location?.ToLocation(),
                    claimant.SimpleName,
                    name,
                    $"{others} want it too, and an accessor that could mean either is worse than none; rename "
                    + $"one of them, or reach this one as 'db.Set<{claimant.SimpleName}>()'"));
            }
        }

        return named;
    }

    private static string DbSetsSource(IGrouping<string, (Candidate Entity, string Name)> group)
    {
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();

        if (group.Key.Length > 0)
        {
            source.Append("namespace ").Append(group.Key).AppendLine(";");
            source.AppendLine();
        }

        source.AppendLine("/// <summary>The named sets of this namespace's entities.</summary>");
        source.AppendLine("/// <remarks>");
        source.AppendLine("/// On <c>DbContext</c> itself, so an application's own context has them without");
        source.AppendLine("/// being partial. A set resolves for the context that maps the entity — the same");
        source.AppendLine("/// rule <c>Set&lt;T&gt;()</c> follows, because that is all this is.");
        source.AppendLine("/// </remarks>");
        source.AppendLine("public static class __RaskDbSets");
        source.AppendLine("{");
        source.AppendLine("    extension(global::Microsoft.EntityFrameworkCore.DbContext db)");
        source.AppendLine("    {");

        var first = true;
        foreach (var (entity, name) in group.OrderBy(static e => e.Name, StringComparer.Ordinal))
        {
            if (!first)
            {
                source.AppendLine();
            }

            first = false;

            source.Append("        /// <summary>The <see cref=\"").Append(entity.FullyQualifiedName)
                .AppendLine("\" /> table.</summary>");
            source.Append("        ").Append(entity.IsPublic ? "public" : "internal")
                .Append(" global::Microsoft.EntityFrameworkCore.DbSet<").Append(entity.FullyQualifiedName)
                .Append("> ").Append(name).Append(" => db.Set<").Append(entity.FullyQualifiedName)
                .AppendLine(">();");
        }

        source.AppendLine("    }");
        source.AppendLine("}");
        return source.ToString();
    }

    /// <summary>
    ///     The documented pluralisation: <c>s</c>, <c>es</c> after s/x/z/ch/sh, and <c>y</c> to <c>ies</c>
    ///     after a consonant.
    /// </summary>
    /// <remarks>
    ///     Deliberately not clever. An irregular-plural dictionary would be right more often and wrong
    ///     unpredictably, and a name you cannot guess from the type is worse than one you can — a Person
    ///     becomes db.Persons here, and that is the trade.
    /// </remarks>
    internal static string SetNameOf(string name)
    {
        if (name.Length == 0)
        {
            return name;
        }

        if (name.EndsWith("s", StringComparison.Ordinal) || name.EndsWith("x", StringComparison.Ordinal) ||
            name.EndsWith("z", StringComparison.Ordinal) || name.EndsWith("ch", StringComparison.Ordinal) ||
            name.EndsWith("sh", StringComparison.Ordinal))
        {
            return name + "es";
        }

        if (name.EndsWith("y", StringComparison.Ordinal) && name.Length > 1 && !IsVowel(name[name.Length - 2]))
        {
            return name.Substring(0, name.Length - 1) + "ies";
        }

        return name + "s";

        static bool IsVowel(char c) => "aeiouAEIOU".IndexOf(c) >= 0;
    }

    // What a DbContext already declares. An extension member never wins against one of these, so a set that
    // lands on the name would compile and quietly mean something else.
    private static bool IsDbContextMember(string name) => name is
        "Database" or "ChangeTracker" or "Model" or "ContextId" or "Add" or "AddAsync" or "AddRange" or
        "AddRangeAsync" or "Attach" or "AttachRange" or "Dispose" or "DisposeAsync" or "Entry" or "Find" or
        "FindAsync" or "GetService" or "Remove" or "RemoveRange" or "SaveChanges" or "SaveChangesAsync" or
        "Set" or "Update" or "UpdateRange" or "Equals" or "GetHashCode" or "GetType" or "ToString";

    /// <summary>
    ///     Registers the traits every entity says — and a child's tenancy, which is its root's — so they can
    ///     be honoured without reflecting over the base at runtime.
    /// </summary>
    private static void EmitConventions(SourceProductionContext context, ImmutableArray<Candidate> candidates)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        var distinct = candidates.Distinct().ToList();
        ReportCSharpOnlyInitializers(context, distinct);
        var partitioned = PartitionedTypes(distinct);

        var declared = distinct
            .Select(c => (Entity: c, Traits: c.Traits | (partitioned.Contains(c.FullyQualifiedName) ? AggregateShape.PerTenant : 0)))
            .Where(static d => d.Traits != 0 || d.Entity.Collections.Count > 0 || d.Entity.ChildFields.Count > 0 ||
                               d.Entity.Initializers.Count > 0 || d.Entity.ArchivedAtOwner is not null ||
                               d.Entity.UnsetStamps.Count > 0)
            .OrderBy(static d => d.Entity.FullyQualifiedName, StringComparer.Ordinal)
            .ToList();

        if (declared.Count == 0)
        {
            return;
        }

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.AppendLine("namespace Rask.Data.Generated;");
        source.AppendLine();
        source.AppendLine("/// <summary>What this assembly's entities asked of the conventions.</summary>");
        source.AppendLine("file static class __RaskConventions");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Initialize()");
        source.AppendLine("    {");

        foreach (var (entity, traits) in declared)
        {
            DeclareConventions(source, entity, traits);
        }

        for (var i = 0; i < declared.Count; i++)
        {
            DeclareArchivedAt(source, declared[i].Entity, i);
            DeclareUnsetStamps(source, declared[i].Entity, i);
        }

        source.AppendLine("    }");

        for (var i = 0; i < declared.Count; i++)
        {
            AppendArchivedAtSetter(source, declared[i].Entity, i);
            AppendStampFields(source, declared[i].Entity, i);
        }

        source.AppendLine("}");

        context.AddSource("__RaskConventions.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }

    // A child's tenancy is its root's, always — at any depth: a grandchild reaches the root through its parent.
    // Named on the root because that is where the aggregate boundary is; registered for every entity under it
    // because each one's own read face would otherwise be unfiltered. A child of two roots is partitioned when
    // either root is: the safe answer never depends on the order.
    private static HashSet<string> PartitionedTypes(List<Candidate> distinct)
    {
        var partitioned = new HashSet<string>(StringComparer.Ordinal);
        var byName = new Dictionary<string, Candidate>(StringComparer.Ordinal);

        foreach (var candidate in distinct)
        {
            byName[candidate.FullyQualifiedName] = candidate;
        }

        foreach (var root in distinct.Where(static c => (c.Traits & AggregateShape.PerTenant) != 0))
        {
            partitioned.Add(root.FullyQualifiedName);
            Descend(root, depth: 0);
        }

        return partitioned;

        // The same ceiling the runtime walks with, which also makes a cycle impossible to loop on.
        void Descend(Candidate parent, int depth)
        {
            if (depth >= 4)
            {
                return;
            }

            foreach (var child in parent.ChildTypeNames)
            {
                partitioned.Add(child);

                if (byName.TryGetValue(child, out var next))
                {
                    Descend(next, depth + 1);
                }
            }
        }
    }

    // `ConventionRegistry.DeclareArchivedAt(typeof(Truck), …)`: how Entity<TId>.Archive() and Restore() read and write the
    // ArchivedAt the app declares with a private setter — compiled, so nothing is reflected and nothing trimmed away.
    private static void DeclareArchivedAt(StringBuilder source, Candidate entity, int index)
    {
        if (entity.ArchivedAtOwner is not { } owner)
        {
            return;
        }

        source.Append("        global::Rask.Data.ConventionRegistry.DeclareArchivedAt(typeof(").Append(entity.FullyQualifiedName)
            .Append("), static row => __GetArchivedAt").Append(index.ToString(CultureInfo.InvariantCulture)).Append("((").Append(owner)
            .Append(")row), static (row, at) => ");
        if (entity.ArchivedAtByField)
        {
            source.Append("__ArchivedAtField").Append(index.ToString(CultureInfo.InvariantCulture)).Append("((").Append(owner)
                .Append(")row) = ").Append(entity.ArchivedAtValue).AppendLine(");");
        }
        else
        {
            source.Append("__SetArchivedAt").Append(index.ToString(CultureInfo.InvariantCulture)).Append("((").Append(owner)
                .Append(")row, ").Append(entity.ArchivedAtValue).AppendLine("));");
        }
    }

    // Registers with ConventionRegistry.DeclareUnsetStamps a fill that writes the unset instant into each declared stamp's
    // backing field still holding null: what Entity<TId>'s constructor runs, so a stamp no save has written is never null.
    private static void DeclareUnsetStamps(StringBuilder source, Candidate entity, int index)
    {
        if (entity.UnsetStamps.Count == 0)
        {
            return;
        }

        var n = index.ToString(CultureInfo.InvariantCulture);
        source.Append("        global::Rask.Data.ConventionRegistry.DeclareUnsetStamps(typeof(").Append(entity.FullyQualifiedName)
            .AppendLine("), static (row, unset) =>");
        source.AppendLine("        {");
        foreach (var stamp in entity.UnsetStamps)
        {
            source.Append("            __Stamp").Append(n).Append('_').Append(stamp.Name).Append("((").Append(stamp.Owner)
                .Append(")row) ??= ").Append(stamp.Value).AppendLine(";");
        }

        source.AppendLine("        });");
    }

    private static void AppendStampFields(StringBuilder source, Candidate entity, int index)
    {
        var n = index.ToString(CultureInfo.InvariantCulture);
        foreach (var stamp in entity.UnsetStamps)
        {
            source.AppendLine();
            source.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = \"<")
                .Append(stamp.Name).AppendLine(">k__BackingField\")]");
            source.Append("    private static extern ref ").Append(stamp.Type).Append(" __Stamp").Append(n).Append('_').Append(stamp.Name)
                .Append('(').Append(stamp.Owner).AppendLine(" row);");
        }
    }

    private static void AppendArchivedAtSetter(StringBuilder source, Candidate entity, int index)
    {
        if (entity.ArchivedAtOwner is not { } owner)
        {
            return;
        }

        var n = index.ToString(CultureInfo.InvariantCulture);
        source.AppendLine();
        source.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"get_ArchivedAt\")]");
        source.Append("    private static extern ").Append(entity.ArchivedAtType).Append(" __GetArchivedAt").Append(n).Append('(').Append(owner).AppendLine(" row);");
        source.AppendLine();
        if (entity.ArchivedAtByField)
        {
            // `public Moment? ArchivedAt { get; }`: the auto-property's backing field, which EF Core maps as well.
            source.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = \"<ArchivedAt>k__BackingField\")]");
            source.Append("    private static extern ref ").Append(entity.ArchivedAtType).Append(" __ArchivedAtField").Append(n).Append('(').Append(owner).AppendLine(" row);");
        }
        else
        {
            source.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"set_ArchivedAt\")]");
            source.Append("    private static extern void __SetArchivedAt").Append(n).Append('(').Append(owner).Append(" row, ").Append(entity.ArchivedAtType).AppendLine(" value);");
        }
    }

    private static void DeclareConventions(StringBuilder source, Candidate entity, int traits)
    {
        DeclareInitializers(source, entity);

        if (traits != 0)
        {
            source.Append("        global::Rask.Data.ConventionRegistry.Declare(typeof(").Append(entity.FullyQualifiedName)
                .Append("), (global::Rask.Data.TraitSet)").Append(traits.ToString(CultureInfo.InvariantCulture))
                .AppendLine(");");
        }

        if (entity.TenantKey is { } key)
        {
            source.Append("        global::Rask.Data.ConventionRegistry.DeclareTenantKey(typeof(")
                .Append(entity.FullyQualifiedName).Append("), typeof(").Append(key).AppendLine("));");
        }

        if (entity.Tenant is { } tenant)
        {
            source.Append("        global::Rask.Data.ConventionRegistry.DeclareTenant(typeof(")
                .Append(entity.FullyQualifiedName).Append("), typeof(").Append(tenant).AppendLine("));");
        }

        foreach (var collection in entity.Collections)
        {
            source.Append("        global::Rask.Data.ConventionRegistry.DeclareCollection(typeof(")
                .Append(entity.FullyQualifiedName).Append("), ").Append(CodeText.LiteralOrNull(collection.Property))
                .Append(", ").Append(CodeText.LiteralOrNull(collection.Field)).Append(", ")
                .Append(collection.ElementTypeName is { } element ? "typeof(" + element + ")" : "null")
                .AppendLine(");");
        }

        foreach (var child in entity.ChildFields)
        {
            source.Append("        global::Rask.Data.ConventionRegistry.DeclareChildField(typeof(")
                .Append(entity.FullyQualifiedName).Append("), ").Append(CodeText.LiteralOrNull(child.Navigation))
                .Append(", ").Append(CodeText.LiteralOrNull(child.Field)).AppendLine(");");
        }
    }

    private static void EmitMapEntities(StringBuilder source, List<Candidate> entities, HashSet<string> idTypes)
    {
        source.AppendLine("    private static void MapEntities(global::Microsoft.EntityFrameworkCore.ModelBuilder modelBuilder)");
        source.AppendLine("    {");

        foreach (var entity in entities)
        {
            source.Append("        var ").Append(Local(entity)).Append(" = modelBuilder.Entity<")
                .Append(entity.FullyQualifiedName).AppendLine(">();");

            // Value objects become complex properties: part of the row, not a joined table.
            var paths = entity.ValueObjects.Where(p => !p.Types.Any(idTypes.Contains)).ToList();
            EmitComplexProperties(source, Local(entity), paths, depth: 0, indent: "        ");
            EmitUniques(source, Local(entity), entity.Uniques);
            EmitExclusives(source, Local(entity), entity.Exclusives);
        }

        source.AppendLine("    }");
        source.AppendLine();
    }

    // A date range's ends are named after its property and themselves, DatesFrom and DatesTo — the pair of columns a table
    // held before the range did; any other nested column is EF Core's Outer_Inner.
    //
    // Nested value objects are configured through the lambda overload rather than by chaining onto a
    // re-entered builder: EF Core binds a complex type's constructor from the properties declared on the
    // builder it was given, so a nested property configured on a second builder for the same complex type
    // is not there when it binds, and model creation fails with "cannot bind" on the parameter.
    private static void EmitComplexProperties(
        StringBuilder source,
        string receiver,
        List<ValueObjectPath> paths,
        int depth,
        string indent)
    {
        var groups = paths
            .Where(p => p.Segments.Count > 0)
            .GroupBy(p => p.Segments[0], StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var self = group.First(p => p.Segments.Count == 1);
            var nested = group
                .Where(p => p.Segments.Count > 1)
                .Select(p => p with
                {
                    Segments = new EquatableArray<string>(p.Segments.Skip(1)),
                    Types = new EquatableArray<string>(p.Types.Skip(1)),
                    ColumnPrefix = p.ColumnPrefix is null ? group.Key : p.ColumnPrefix + "_" + group.Key,
                })
                .ToList();

            // A one-value type IS its value's column wherever it is held: a converted scalar. On the entity itself
            // it is named after the property, so an index can name it — `HasIndex(c => c.Email)`.
            // Inside another value object it keeps the column the complex mapping gave it — `Price_Currency` — so
            // nothing migrates; and a scalar binds to the constructor of the value object that holds it, which a
            // complex property cannot.
            if (nested.Count == 0 && self.SingleValue is { } held)
            {
                EmitHeldColumn(source, receiver, group.Key, self, held, indent);
                continue;
            }

            // A price: six columns, its amounts in its one currency — Supplier_Gross … Supplier_Currency.
            if (IsPricing(self.Types[0]))
            {
                source.Append(indent).Append("global::Rask.Data.PricingColumns.Map(").Append(receiver)
                    .Append(".ComplexProperty(x => x.").Append(group.Key).Append("), \"")
                    .Append(self.ColumnPrefix is { } owner ? owner + "_" : "").Append(group.Key).AppendLine("\");");
                continue;
            }

            source.Append(indent).Append(receiver).Append(".ComplexProperty(x => x.").Append(group.Key);

            if (self.DateRange)
            {
                EmitDateRangeColumns(source, self.ColumnPrefix is null ? group.Key : self.ColumnPrefix + "_" + group.Key, depth, indent);
                continue;
            }

            if (nested.Count == 0)
            {
                source.AppendLine(");");
                continue;
            }

            var inner = "b" + depth;
            source.Append(", ").Append(inner).AppendLine(" =>").Append(indent).AppendLine("{");
            EmitComplexProperties(source, inner, nested, depth + 1, indent + "    ");
            source.Append(indent).AppendLine("});");
        }
    }

    // A one-value type's column, named at convention strength, so an app's ColumnNames renames it as it renames its siblings.
    private static void EmitHeldColumn(StringBuilder source, string receiver, string property, ValueObjectPath self, string held, string indent)
    {
        source.Append(indent);
        if (self.ColumnPrefix is not null)
        {
            source.Append("global::Rask.Data.ValueObjectColumn.Held(");
        }

        // A stamp or an ArchivedAt the class keeps to itself is out of a lambda's reach: named, as EF Core finds it.
        var column = self.ByName
            ? ".Property<" + self.Types[0] + ">(\"" + property + "\")"
            : ".Property(x => x." + property + ")";
        source.Append("global::Rask.Data.ValueObjectColumn.Map(").Append(receiver)
            .Append(column).Append(", (").Append(self.Types[0])
            .Append(" v) => v.").Append(held).Append(self.Facets is { } facets ? ", " + facets : "").Append(')');

        if (self.ColumnPrefix is { } prefix)
        {
            source.Append(", \"").Append(prefix).Append('_').Append(property).Append("\")");
        }

        source.AppendLine(";");
    }

    private static readonly string[] DateRangeEnds = ["From", "To"];

    // `, b0 => { Held(b0.Property(x => x.From), "DatesFrom"); Held(b0.Property(x => x.To), "DatesTo"); });` at convention
    // strength, so an app's ColumnNames or Columns(x => x.Dates, "Start", "End") still renames them.
    private static void EmitDateRangeColumns(StringBuilder source, string column, int depth, string indent)
    {
        var inner = "b" + depth;
        source.Append(", ").Append(inner).AppendLine(" =>").Append(indent).AppendLine("{");
        foreach (var end in DateRangeEnds)
        {
            source.Append(indent).Append("    global::Rask.Data.ValueObjectColumn.Held(").Append(inner).Append(".Property(x => x.").Append(end)
                .Append("), \"").Append(column).Append(end).AppendLine("\");");
        }

        source.Append(indent).AppendLine("});");
    }

    private static void EmitConfigureConventions(StringBuilder source, List<Candidate> entities)
    {
        source.AppendLine("    private static void ConfigureConventions(");
        source.AppendLine("        global::Microsoft.EntityFrameworkCore.ModelConfigurationBuilder configurationBuilder)");
        source.AppendLine("    {");

        // One registration per id TYPE, not per entity: a foreign key to Product is a ProductId too, and
        // registering the conversion twice for the same type is an error rather than a no-op.
        var ids = entities
            .Select(static e => e.Id)
            .Where(static id => id is { Problem: null, TypeName: not null })
            .GroupBy(static id => id.TypeName!, StringComparer.Ordinal)
            .Select(static g => g.First())
            .OrderBy(static id => id.TypeName, StringComparer.Ordinal)
            .ToList();

        if (ids.Count == 0)
        {
            source.AppendLine("        // No entity uses a strongly-typed id.");
            source.AppendLine("        _ = configurationBuilder;");
        }
        else
        {
            foreach (var id in ids)
            {
                source.Append("        configurationBuilder.Properties<").Append(id.TypeName).AppendLine(">()");
                source.Append("            .HaveConversion<").Append(ConverterName(id)).Append(">()");

                // A Guid's text form, for Rask.Data's GuidIdTextConvention to put in place where the column is text.
                source.AppendLine(IsGuid(id)
                    ? "\n            .HaveAnnotation(\"Rask:GuidIdText\", new " + TextConverterName(id) + "());"
                    : ";");
            }
        }

        EmitSecretConversions(source, entities);
        source.AppendLine("    }");
        source.AppendLine();

        foreach (var id in ids)
        {
            source.Append("    private sealed class ").Append(ConverterName(id))
                .Append(" : global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<")
                .Append(id.TypeName).Append(", ").Append(id.ValueTypeName).AppendLine(">");
            source.AppendLine("    {");
            source.Append("        public ").Append(ConverterName(id)).AppendLine("()");
            source.Append("            : base(static id => id.").Append(id.ValueMember)
                .Append(", static value => new ").Append(id.TypeName).AppendLine("(value))");
            source.AppendLine("        {");
            source.AppendLine("        }");
            source.AppendLine("    }");
            source.AppendLine();

            if (IsGuid(id))
            {
                EmitTextConverter(source, id);
            }
        }
    }

    // Every typed id over a Guid an entity here is keyed by is made where the entity is constructed (Rask.Data.NewKeys), so
    // `new Order { … }` holds its key before the save. In this assembly's own initializer: constructing the entity runs it.
    private static void EmitNewKeys(StringBuilder source, List<Candidate> entities)
    {
        var ids = entities
            .Select(static e => e.Id)
            .Where(static id => id is { Problem: null, TypeName: not null } && IsGuid(id))
            .Select(static id => id.TypeName!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToList();
        if (ids.Count == 0)
        {
            return;
        }

        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void MakeKeys()");
        source.AppendLine("    {");
        foreach (var id in ids)
        {
            source.Append("        global::Rask.Data.NewKeys.Use<").Append(id).Append(">(static () => new ").Append(id)
                .AppendLine("(global::Rask.Uuid.Create()));");
        }

        source.AppendLine("    }");
        source.AppendLine();
    }

    // Lower case, as Guid.ToString() writes it; either case is read.
    private static void EmitTextConverter(StringBuilder source, StronglyTypedId id)
    {
        source.Append("    private sealed class ").Append(TextConverterName(id))
            .Append(" : global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<")
            .Append(id.TypeName).AppendLine(", string>");
        source.AppendLine("    {");
        source.Append("        public ").Append(TextConverterName(id)).AppendLine("()");
        source.Append("            : base(static id => id.").Append(id.ValueMember)
            .Append(".ToString(), static text => new ").Append(id.TypeName)
            .AppendLine("(global::System.Guid.Parse(text)), new global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ConverterMappingHints(size: 36))");
        source.AppendLine("        {");
        source.AppendLine("        }");
        source.AppendLine("    }");
        source.AppendLine();
    }

    private static bool IsGuid(StronglyTypedId id) =>
        string.Equals(id.ValueTypeName, "global::System.Guid", StringComparison.Ordinal);

    private static string TextConverterName(StronglyTypedId id) =>
        ConverterName(id).Replace("Converter", "TextConverter");

    private static void EmitApplyConfigurations(StringBuilder source, List<Candidate> entities)
    {
        source.AppendLine("    private static void ApplyConfigurations(global::Microsoft.EntityFrameworkCore.ModelBuilder modelBuilder)");
        source.AppendLine("    {");

        var configured = entities.Where(static e => e.Configures).ToList();
        if (configured.Count == 0)
        {
            source.AppendLine("        // No entity declares a static Configure.");
            source.AppendLine("        _ = modelBuilder;");
        }
        else
        {
            foreach (var name in configured.Select(static entity => entity.FullyQualifiedName))
            {
                source.Append("        ").Append(name)
                    .Append(".Configure(modelBuilder.Entity<").Append(name).AppendLine(">());");
            }
        }

        source.AppendLine("    }");
    }

    // From the fully qualified name, not the simple one: two entities called Product in two namespaces
    // would otherwise declare the same local twice and the generated registry would not compile.
    private static string Local(Candidate entity) =>
        "__" + entity.FullyQualifiedName.Replace("global::", "").Replace('.', '_');

    private static string ConverterName(StronglyTypedId id) =>
        "__" + LastSegment(id.TypeName!).Replace("<", "").Replace(">", "") + "Converter";

    private static string LastSegment(string dotted)
    {
        var segments = dotted.Split('.');
        return segments[segments.Length - 1];
    }

    // A collection of values the entity holds. Symbols cannot cross a pipeline step, so the element travels
    // as its fully-qualified name, and null there means a primitive collection rather than a JSON one.
    // NoListAt is where a collection of value objects with no list behind it is declared (RASK111), or null.
    private readonly record struct ValueCollectionSpec(
        string Property, string? Field, string? ElementTypeName, SymbolLocation? NoListAt = null);

    // A child collection's navigation and the field behind it, for a field EF Core cannot find by name.
    private readonly record struct ChildFieldSpec(string Navigation, string Field);

    // The member a one-value type's column reads, or null for one of several: a moment's is its UTC instant, read through
    // the public Utc (the positional Value is the record's own), any other's its one stored property.
    private static string? SingleValueOf(INamedTypeSymbol type)
    {
        if (!AggregateShape.HoldsOneValue(type))
        {
            return null;
        }

        return string.Equals(AggregateShape.DeclaredValueBaseOf(type), "Moment", StringComparison.Ordinal)
            ? "Utc.UtcDateTime"
            : AggregateShape.StoredProperties(type).First().Name;
    }

    // Segments and Types run in step, root first. SingleValue names the one stored property of a one-value type,
    // and ColumnPrefix is the owning path's column name once a path has been re-rooted under a nested builder.
    // Facets is the generated `X.__Facets` of a value object declared from Text or Number — the length, precision and
    // scale its column is given — or null for any other.
    private readonly record struct ValueObjectPath(
        EquatableArray<string> Segments,
        EquatableArray<string> Types,
        string? SingleValue,
        string? ColumnPrefix = null,
        string? Facets = null,
        bool DateRange = false,
        bool ByName = false);

    // A value object declared from Text or Number states its column's facets in its generated half; one compiled
    // into a referenced assembly has them only if that assembly ran this generator.
    private static string? FacetsOf(INamedTypeSymbol type, string typeName) =>
        AggregateShape.ValueBaseOf(type) is "Text" or "Number" && !type.IsGenericType &&
        (type.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is RecordDeclarationSyntax { ParameterList: not null }) ||
         !type.GetMembers("__Facets").IsEmpty)
            ? typeName + ".__Facets"
            : null;

    // Internal so the model generator's Create asks "is this a strongly-typed id, and over what" of the same
    // definition the registry registers the value converter from.
    internal readonly record struct StronglyTypedId(string? TypeName, string? ValueTypeName, string? ValueMember, string? Problem)
    {
        // A strongly-typed id is a user-defined type with one public value and a constructor that takes
        // it. Anything the BCL already maps (Guid, int, string, …) is not one and needs no converter.
        public static StronglyTypedId For(ITypeSymbol? idType, Compilation? compilation = null)
        {
            // An id nobody declared, which TypedIdGenerator writes as VehicleId(Guid Value): unresolved here, so named
            // as the generated type it will be.
            if (TypedIdShape.IsImplied(idType))
            {
                return new StronglyTypedId(
                    (compilation is null ? null : ImpliedTypedId.FqnOf(idType!, compilation)) ?? idType!.Name,
                    WireScalars.GuidName,
                    "Value",
                    null);
            }

            if (idType is not INamedTypeSymbol named || IsBuiltIn(named))
            {
                return default;
            }

            var typeName = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            var values = named.GetMembers()
                .OfType<IPropertySymbol>()
                .Where(static p => !p.IsStatic && !p.IsIndexer && p.GetMethod is not null &&
                                   p.DeclaredAccessibility == Accessibility.Public)
                .ToList();

            if (values.Count != 1)
            {
                return new StronglyTypedId(typeName, null, null,
                    values.Count == 0 ? "has no public property to read its value from"
                        : $"has {values.Count} public properties, so which one is the stored value is ambiguous");
            }

            var value = values[0];
            var valueTypeName = value.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            var hasCtor = named.InstanceConstructors.Any(c =>
                c.DeclaredAccessibility == Accessibility.Public &&
                c.Parameters.Length == 1 &&
                SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, value.Type));

            return hasCtor
                ? new StronglyTypedId(typeName, valueTypeName, value.Name, null)
                : new StronglyTypedId(typeName, valueTypeName, value.Name,
                    $"has no public constructor taking a {value.Type.ToDisplayString()}");
        }

        private static bool IsBuiltIn(INamedTypeSymbol type) =>
            type.SpecialType != SpecialType.None ||
            type.ContainingNamespace?.ToDisplayString() is "System";
    }

    private sealed record Candidate(
        string FullyQualifiedName,
        string SimpleName,
        string Namespace,
        bool IsPublic,
        bool Configures,
        string? ConfigureProblem,
        SymbolLocation? Location,
        EquatableArray<ValueObjectPath> ValueObjects,
        StronglyTypedId Id,
        int Traits,
        string? TenantKey,
        string? Tenant,
        EquatableArray<ValueCollectionSpec> Collections,
        EquatableArray<string> ChildTypeNames,
        EquatableArray<ChildFieldSpec> ChildFields,
        bool IsAggregate,
        EquatableArray<UnbuildableHolder> UnbuildableHolders,
        EquatableArray<ReferenceValue> ReferenceValues,
        EquatableArray<string> Secrets,
        EquatableArray<string> HashedValues,
        EquatableArray<UniqueSpec> Uniques,
        EquatableArray<InitializerSpec> Initializers,
        EquatableArray<ExclusiveSpec> Exclusives,
        string? ArchivedAtOwner,
        bool ArchivedAtByField,
        string? ArchivedAtType,
        string? ArchivedAtValue,
        EquatableArray<UnsetStamp> UnsetStamps);

    // A stamp a new entity starts at StampColumn.Unset: the class that declares it, its name, its type (as the backing
    // field's, nullable) and the Unset instant as that type.
    private sealed record UnsetStamp(string Owner, string Name, string Type, string Value);
}
