using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Maps <c>public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }</c> — and a computed one,
///     <c>public BelongsTo&lt;Pistol&gt; Pistol =&gt; ModifiedPistol ?? OriginalPistol;</c>, as a stored computed column (RASK295):
///     registers the reference — its column <c>VehicleId</c>, of the vehicle's key type, and how the id is read off it and
///     written back — and, for the aggregate (or the child of another aggregate) it names, the typed <c>Id</c> of a reference
///     and the conversion of its typed id: <c>Vehicle = vehicleId</c>.
/// </summary>
/// <remarks>
///     The column keeps the name and the type a hand-written <c>VehicleId</c> had, so its index and its foreign key are the
///     same and the move is no migration. Nothing is added to the entity: the registration runs as the assembly loads, and
///     writes a private setter through an <c>UnsafeAccessor</c>.
/// </remarks>
[Generator]
public sealed class BelongsToGenerator : IIncrementalGenerator
{
    /// <summary>RASK194: A BelongsTo cannot be mapped.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer>? Customer { get; init; }   // RASK194
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer>? Customer { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask194 = new(
        "RASK194",
        "A BelongsTo cannot be mapped",
        "'{0}.{1}' cannot be a BelongsTo: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "public BelongsTo<Vehicle>? Vehicle { get; private set; } on an entity is mapped as the column VehicleId, "
                     + "of Vehicle's key type, and as a relationship that never cascades. That needs a plain property the "
                     + "row's id is written back through — a setter, or { get; } and its backing field — on an entity Rask's generated code can name, an aggregate "
                     + "(or a child of another aggregate) to refer to that is neither the tenant, nor the root holding this row, nor "
                     + "a child this row holds, and a free name for the column. "
                     + "A form model carries it as that id.",
        helpLinkUri: DiagnosticHelp.Link("RASK194"));

    /// <summary>RASK295: A computed reference cannot be computed by the database.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Warehouse>? Chosen { get; private set; }
    ///
    ///     public BelongsTo<Warehouse> Default { get; private set; }
    ///
    ///     public BelongsTo<Warehouse> Source => Pick(Chosen, Default);   // RASK295
    ///
    ///     private static BelongsTo<Warehouse> Pick(BelongsTo<Warehouse>? chosen, BelongsTo<Warehouse> fallback) => chosen ?? fallback;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Warehouse>? Chosen { get; private set; }
    ///
    ///     public BelongsTo<Warehouse> Default { get; private set; }
    ///
    ///     public BelongsTo<Warehouse> Source => Chosen ?? Default;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask295 = new(
        "RASK295",
        "A computed reference cannot be computed by the database",
        "'{0}.{1}' cannot be a computed column: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "public BelongsTo<Pistol> Pistol => ModifiedPistol ?? OriginalPistol; is mapped as the stored computed column PistolId, "
                     + "whose SQL is the getter's body. The body may read the row's own mapped members — its BelongsTo references among "
                     + "them — constants, ??, ?:, arithmetic, comparisons, &&, ||, !, casts, HasValue, GetValueOrDefault, Math.Abs and "
                     + "string.Concat; a method call, another entity, a navigation, a pattern or ?. is something the database cannot compute.",
        helpLinkUri: DiagnosticHelp.Link("RASK295"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var references = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is PropertyDeclarationSyntax { Type: var type } && Names(type),
                static (ctx, token) => Describe(ctx, token))
            .Where(static reference => reference is not null)
            .Select(static (reference, _) => reference!);

        context.RegisterSourceOutput(references.Collect(), static (spc, all) => Emit(spc, all));
    }

    // BelongsTo<X>, BelongsTo<X>?, Rask.Data.BelongsTo<X>: the syntax alone, before any symbol is asked for.
    private static bool Names(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => Names(nullable.ElementType),
        QualifiedNameSyntax qualified => Names(qualified.Right),
        AliasQualifiedNameSyntax alias => Names(alias.Name),
        GenericNameSyntax { Identifier.ValueText: "BelongsTo" or "BelongsToMany" or "BelongsToOneOrMany", TypeArgumentList.Arguments.Count: 1 } => true,
        _ => false,
    };

    private static Reference? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.Node is not PropertyDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, token) is not { } property)
        {
            return null;
        }

        if (BelongsToShape.TargetOf(property.Type) is not { } target)
        {
            return DescribeMany(property, ctx.SemanticModel.Compilation);
        }

        var entity = property.ContainingType;
        var key = BelongsToShape.KeyTypeOf(property);
        var optional = BelongsToShape.IsOptional(property);
        // An id nobody declared is a struct this generator sees only as the unresolved name: named and nulled as one.
        var implied = TypedIdShape.IsImplied(key);
        var keyName = implied
            ? ImpliedTypedId.FqnOf(key!, ctx.SemanticModel.Compilation) ?? key!.Name
            : key?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? "";

        var problems = BelongsToShape.ProblemsOf(property, declaration);
        var computed = BelongsToShape.IsComputed(property);
        string? value = null;
        if (computed && BelongsToShape.ComputedBodyOf(declaration) is { } body)
        {
            var read = ComputedReferenceBody.Read(body, entity, ctx.SemanticModel, token);
            problems.AddRange(read.Problems);
            value = read.Lambda;
        }

        return new Reference(
            entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            entity.Name,
            property.Name,
            target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            keyName,
            optional && (implied || key is { IsValueType: true }) ? keyName + "?" : keyName,
            optional,
            property.SetMethod is null,
            new EquatableArray<string>([.. problems]),
            Target.Of(target, key, ctx.SemanticModel.Compilation),
            SymbolLocation.From(property))
        {
            Value = value,
            IsComputed = computed,
        };
    }

    // BelongsToMany<Pistol> Pistols { get; } = []: the table of the two ids, and the same typed Id and conversions of its target.
    private static Reference? DescribeMany(IPropertySymbol property, Compilation compilation)
    {
        if (BelongsToShape.ManyTargetOf(property.Type) is not { } target || !AggregateShape.TryGetIdType(target, out var key))
        {
            return null;
        }

        var entity = property.ContainingType;
        var keyName = TypedIdShape.IsImplied(key)
            ? ImpliedTypedId.FqnOf(key!, compilation) ?? key!.Name
            : key!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new Reference(
            entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), entity.Name, property.Name,
            target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), keyName, keyName,
            Optional: false, GetOnly: true, new EquatableArray<string>([]), Target.Of(target, key, compilation), SymbolLocation.From(property))
        {
            IsMany = true,
            AtLeastOne = string.Equals(property.Type.Name, "BelongsToOneOrMany", System.StringComparison.Ordinal),
        };
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<Reference> all)
    {
        foreach (var entity in all.Distinct().GroupBy(static r => r.EntityTypeName, System.StringComparer.Ordinal).OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            // In the order they are declared, which is the order the columns take.
            var references = entity.OrderBy(static r => r.Location?.FilePath, System.StringComparer.Ordinal).ThenBy(static r => r.Location?.Start).ToList();
            foreach (var reference in references)
            {
                foreach (var problem in reference.Problems)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        reference.IsComputed ? Rask295 : Rask194, reference.Location?.ToLocation(), reference.EntityName, reference.Property, problem));
                }
            }

            var mapped = references.Where(static r => r.Problems.Count == 0).ToList();
            if (mapped.Count > 0)
            {
                context.AddSource(
                    PartialPropertySource.HintName(entity.Key, BelongsToShape.GeneratedFileSuffix),
                    SourceText.From(RenderRegistration(mapped), Encoding.UTF8));
            }
        }

        // What every aggregate a reference names gets in its own compilation: the typed Id, and its id's conversion.
        foreach (var target in all.Where(static r => r.Problems.Count == 0 && r.Target is not null)
                     .Select(static r => r.Target!)
                     .Distinct()
                     .OrderBy(static t => t.TypeName, System.StringComparer.Ordinal))
        {
            context.AddSource(
                PartialPropertySource.HintName(target.TypeName, ".References.g.cs"),
                SourceText.From(RenderTarget(target), Encoding.UTF8));
        }
    }

    // Each reference declared once the assembly loads: its column's type, and its id read off it and written back.
    private static string RenderRegistration(List<Reference> references)
    {
        var first = references[0];
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        s.Append("file static class __").Append(first.EntityName).AppendLine("BelongsTo");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var reference in references)
        {
            if (reference.IsComputed)
            {
                AppendComputed(s, reference);
                continue;
            }

            if (reference.IsMany)
            {
                s.Append("        global::Rask.Data.ConventionRegistry.DeclareBelongsToMany<").Append(reference.EntityTypeName).Append(", ")
                    .Append(reference.TargetTypeName).Append(", ").Append(reference.KeyTypeName).Append(">(\"").Append(reference.Property)
                    .Append("\", ").Append(reference.AtLeastOne ? "true" : "false").AppendLine(");");
                continue;
            }

            var set = "__Set" + reference.Property;
            s.Append("        global::Rask.Data.ConventionRegistry.").Append("DeclareBelongsTo<")
                .Append(reference.EntityTypeName).Append(", ")
                .Append(reference.TargetTypeName).Append(", ").Append(reference.ColumnTypeName).AppendLine(">(");
            s.Append("            \"").Append(reference.Property).Append('"')
                .Append(reference.Optional ? ", true" : ", false").AppendLine(",");
            s.Append("            static entity => entity.").Append(reference.Property).AppendLine(",");
            s.Append("            static (entity, reference) => ").Append(set).Append("(entity, reference")
                .Append(reference.Optional ? "" : ".GetValueOrDefault()").AppendLine("));");
        }

        s.AppendLine("    }");
        foreach (var reference in references.Where(static r => !r.IsComputed && !r.IsMany))
        {
            var type = "global::Rask.Data." + "BelongsTo<" + reference.TargetTypeName + ">" +
                       (reference.Optional ? "?" : "");
            s.AppendLine();
            if (reference.GetOnly)
            {
                // `{ get; }`: its constructors set it, and the id is written back into the compiler's backing field.
                s.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = \"<")
                    .Append(reference.Property).AppendLine(">k__BackingField\")]");
                s.Append("    private static extern ref ").Append(type).Append(" __Field").Append(reference.Property).Append('(')
                    .Append(reference.EntityTypeName).AppendLine(" entity);");
                s.AppendLine();
                s.Append("    private static void __Set").Append(reference.Property).Append('(').Append(reference.EntityTypeName)
                    .Append(" entity, ").Append(type).Append(" value) => __Field").Append(reference.Property).AppendLine("(entity) = value;");
                continue;
            }

            s.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"set_")
                .Append(reference.Property).AppendLine("\")]");
            s.Append("    private static extern void __Set").Append(reference.Property).Append('(').Append(reference.EntityTypeName)
                .Append(" entity, ").Append(type).AppendLine(" value);");
        }

        s.AppendLine("}");
        return s.ToString();
    }

    // A computed reference: its column, read off the getter, and the getter's body the database computes it from.
    private static void AppendComputed(StringBuilder s, Reference reference)
    {
        s.Append("        global::Rask.Data.ConventionRegistry.DeclareComputed<")
            .Append(reference.EntityTypeName).Append(", ")
            .Append(reference.TargetTypeName).Append(", ").Append(reference.ColumnTypeName).AppendLine(">(");
        s.Append("            \"").Append(reference.Property).Append('"')
            .Append(reference.Optional ? ", true" : ", false").AppendLine(",");
        s.Append("            static entity => entity.").Append(reference.Property).AppendLine(",");
        s.Append("            static ").Append(ComputedReferenceBody.Row).Append(" => ").Append(reference.Value).AppendLine(");");
    }

    private static string RenderTarget(Target target)
    {
        var kinds = new List<string> { "global::Rask.Data.BelongsTo<" + target.TypeName + ">" };

        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");

        // The typed `.Id` sits beside BelongsTo itself, so a call site needs no using for the target's namespace.
        var referencesIndent = OpenNamespace(s, ReferencesNamespace);
        AppendReferences(s, target, kinds, referencesIndent);
        CloseNamespace(s, ReferencesNamespace);

        if (target.TypedId is { } id && string.Equals(target.KeyNamespace, target.Namespace, System.StringComparison.Ordinal))
        {
            var indent = OpenNamespace(s, target.Namespace);
            AppendConversions(s, target, id, kinds, indent);
            CloseNamespace(s, target.Namespace);
        }

        if (target.TypedId is { } other && !string.Equals(target.KeyNamespace, target.Namespace, System.StringComparison.Ordinal))
        {
            var keyIndent = OpenNamespace(s, target.KeyNamespace);
            AppendConversions(s, target, other, kinds, keyIndent);
            CloseNamespace(s, target.KeyNamespace);
        }

        return s.ToString();
    }

    // One partial of the typed id, holding the conversion and the comparisons of each kind of reference that names it.
    private static void AppendConversions(StringBuilder s, Target target, string id, List<string> kinds, string indent)
    {
        s.AppendLine();
        s.Append(indent).Append("readonly partial record struct ").AppendLine(id);
        s.Append(indent).AppendLine("{");
        for (var i = 0; i < kinds.Count; i++)
        {
            if (i > 0)
            {
                s.AppendLine();
            }

            AppendConversion(s, target, id, kinds[i], indent);
        }

        s.Append(indent).AppendLine("}");
    }

    private static string OpenNamespace(StringBuilder s, string ns)
    {
        s.AppendLine();
        if (ns.Length == 0)
        {
            return "";
        }

        s.Append("namespace ").AppendLine(ns);
        s.AppendLine("{");
        return "    ";
    }

    private static void CloseNamespace(StringBuilder s, string ns)
    {
        if (ns.Length > 0)
        {
            s.AppendLine("}");
        }
    }

    private const string ReferencesNamespace = "Rask.Data";

    // `vehicle.Owner.Id` and `fueling.Vehicle?.Id`: the id, typed, with no query.
    private static void AppendReferences(StringBuilder s, Target target, List<string> kinds, string indent)
    {
        s.Append(indent).Append("/// <summary>The id a reference to a <see cref=\"").Append(target.TypeName).AppendLine("\" /> holds, typed.</summary>");
        // Named after the target's full name: two targets of one name in different namespaces both land in Rask.Data.
        s.Append(indent).Append(target.Access).Append(" static class ")
            .Append(target.Namespace.Length == 0 ? "" : target.Namespace.Replace('.', '_') + "_")
            .Append(target.Name).AppendLine("References");
        s.Append(indent).AppendLine("{");
        for (var i = 0; i < kinds.Count; i++)
        {
            if (i > 0)
            {
                s.AppendLine();
            }

            AppendReferenceIds(s, target, kinds[i], indent);
        }

        AppendManyIds(s, target, indent);
        s.Append(indent).AppendLine("}");
    }

    // `tank.Pistols.Select(p => p.Id)` and `Pistols.Set(ids)`: the ids a BelongsToMany holds, typed.
    private static void AppendManyIds(StringBuilder s, Target target, string indent)
    {
        s.AppendLine();
        s.Append(indent).Append("    extension(global::Rask.Data.ReferenceTo<").Append(target.TypeName).AppendLine("> reference)");
        s.Append(indent).AppendLine("    {");
        s.Append(indent).Append("        /// <summary>The id of the <see cref=\"").Append(target.TypeName).AppendLine("\" /> referred to.</summary>");
        s.Append(indent).Append("        public ").Append(target.KeyTypeName).Append(" Id => (").Append(target.KeyTypeName).AppendLine(")reference.Key!;");
        s.Append(indent).AppendLine("    }");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Refers to <paramref name=\"ids\" /> and to no others.</summary>");
        s.Append(indent).Append("    public static void Set(this global::Rask.Data.BelongsToMany<").Append(target.TypeName)
            .Append("> references, global::System.Collections.Generic.IEnumerable<").Append(target.KeyTypeName).AppendLine("> ids) =>");
        s.Append(indent).Append("        references.Set(global::System.Linq.Enumerable.Select(ids, static id => global::Rask.Data.BelongsTo.Of<")
            .Append(target.TypeName).Append(", ").Append(target.KeyTypeName).AppendLine(">(id)));");
    }

    private static void AppendReferenceIds(StringBuilder s, Target target, string reference, string indent)
    {
        var key = target.KeyTypeName;
        s.Append(indent).Append("    extension(").Append(reference).AppendLine(" reference)");
        s.Append(indent).AppendLine("    {");
        s.Append(indent).Append("        /// <summary>The id of the <see cref=\"").Append(target.TypeName).AppendLine("\" /> referred to.</summary>");
        s.Append(indent).Append("        public ").Append(key).Append(" Id => (").Append(key).AppendLine(")reference.Key!;");
        s.Append(indent).AppendLine("    }");
        s.AppendLine();
        s.Append(indent).Append("    extension(").Append(reference).AppendLine("? reference)");
        s.Append(indent).AppendLine("    {");
        s.Append(indent).Append("        /// <summary>The id of the <see cref=\"").Append(target.TypeName)
            .AppendLine("\" /> referred to, once the reference is known to be set (`Corrects!.Id`, or in an `is not null` branch); `Corrects?.Id` is null for none.</summary>");
        s.Append(indent).Append("        public ").Append(key).Append(" Id => (").Append(key).AppendLine(")reference!.Value.Key!;");
        s.Append(indent).AppendLine("    }");

        // `filed.Contains(r.Corrects)`: ids hold the one referred to; in a query, the reference's column.
        foreach (var (ids, linq) in new[] { ("global::System.Linq.IQueryable<", "global::System.Linq.Queryable"), ("global::System.Collections.Generic.IEnumerable<", "global::System.Linq.Enumerable") })
        {
            s.AppendLine();
            s.Append(indent).Append("    /// <summary>Whether <paramref name=\"ids\" /> hold the id of the <see cref=\"").Append(target.TypeName)
                .AppendLine("\" /> referred to; in a query, the reference's column.</summary>");
            s.Append(indent).Append("    public static bool Contains(this ").Append(ids).Append(key).Append("> ids, ").Append(reference)
                .Append(" reference) => ").Append(linq).Append(".Contains(ids, (").Append(key).AppendLine(")reference.Key!);");
            s.AppendLine();
            s.Append(indent).Append("    /// <summary>Whether <paramref name=\"ids\" /> hold the id of the <see cref=\"").Append(target.TypeName)
                .AppendLine("\" /> referred to; none for none. In a query, the reference's column.</summary>");
            s.Append(indent).Append("    public static bool Contains(this ").Append(ids).Append(key).Append("> ids, ").Append(reference)
                .Append("? reference) => reference is { } held && ").Append(linq).Append(".Contains(ids, (").Append(key).AppendLine(")held.Key!);");
        }
    }

    // `Vehicle = vehicleId`, and `Where(f => f.Vehicle == vehicleId)`, which a query reads as the column compared with the id.
    private static void AppendConversion(StringBuilder s, Target target, string id, string reference, string indent)
    {
        var maker = reference.Substring(0, reference.IndexOf('<'));
        s.Append(indent).Append("    /// <summary>The reference to the <see cref=\"").Append(target.TypeName).AppendLine("\" /> this id names.</summary>");
        s.Append(indent).Append("    public static implicit operator ").Append(reference).Append('(').Append(id).Append(" id) => ").Append(maker).Append(".Of<")
            .Append(target.TypeName).Append(", ").Append(target.KeyTypeName).AppendLine(">(id);");
        s.AppendLine();
        // `(VehicleId?)t.Vehicle`: the id, where an expression tree cannot read the `Id` extension property — a query's
        // projection, Contains or join key, which reads it as the column.
        s.Append(indent).AppendLine("    /// <summary>The id <paramref name=\"reference\" /> holds: in a query, its column — <c>Select(t =&gt; (VehicleId?)t.Vehicle)</c>.</summary>");
        s.Append(indent).Append("    public static explicit operator ").Append(id).Append('(').Append(reference).Append(" reference) => (").Append(id).AppendLine(")reference.Key!;");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names the row <paramref name=\"id\" /> is: in a query, its column compared with the id.</summary>");
        s.Append(indent).Append("    public static bool operator ==(").Append(reference).Append("? reference, ").Append(id).AppendLine("? id) =>");
        s.Append(indent).Append("        reference?.Key is ").Append(target.KeyTypeName).AppendLine(" held ? id is { } given && held.Equals(given) : id is null;");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names another row than <paramref name=\"id\" /> is.</summary>");
        s.Append(indent).Append("    public static bool operator !=(").Append(reference).Append("? reference, ").Append(id).AppendLine("? id) => !(reference == id);");
        s.AppendLine();

        // A required reference and an id: a better match than the reference's own ==, which would convert the id first.
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names the row <paramref name=\"id\" /> is: in a query, its column compared with the id.</summary>");
        s.Append(indent).Append("    public static bool operator ==(").Append(reference).Append(" reference, ").Append(id).AppendLine(" id) => (" + reference + "?)reference == (" + id + "?)id;");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names another row than <paramref name=\"id\" /> is.</summary>");
        s.Append(indent).Append("    public static bool operator !=(").Append(reference).Append(" reference, ").Append(id).AppendLine(" id) => !(reference == id);");
        s.AppendLine();

        // The same with the id first — `p.Id == t.Product` — which would otherwise convert the id and compare two references.
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names the row <paramref name=\"id\" /> is: in a query, its column compared with the id.</summary>");
        s.Append(indent).Append("    public static bool operator ==(").Append(id).Append("? id, ").Append(reference).AppendLine("? reference) => reference == id;");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names another row than <paramref name=\"id\" /> is.</summary>");
        s.Append(indent).Append("    public static bool operator !=(").Append(id).Append("? id, ").Append(reference).AppendLine("? reference) => !(reference == id);");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names the row <paramref name=\"id\" /> is: in a query, its column compared with the id.</summary>");
        s.Append(indent).Append("    public static bool operator ==(").Append(id).Append(" id, ").Append(reference).AppendLine(" reference) => reference == id;");
        s.AppendLine();
        s.Append(indent).AppendLine("    /// <summary>Whether <paramref name=\"reference\" /> names another row than <paramref name=\"id\" /> is.</summary>");
        s.Append(indent).Append("    public static bool operator !=(").Append(id).Append(" id, ").Append(reference).AppendLine(" reference) => !(reference == id);");
    }

    private sealed record Reference(
        string EntityTypeName,
        string EntityName,
        string Property,
        string TargetTypeName,
        string KeyTypeName,
        string ColumnTypeName,
        bool Optional,
        bool GetOnly,
        EquatableArray<string> Problems,
        Target? Target,
        SymbolLocation? Location)
    {
        /// <summary>A computed reference's body, as a lambda of the row; null for one the row holds.</summary>
        public string? Value { get; init; }

        /// <summary>Whether the reference is an expression-bodied getter the database computes.</summary>
        public bool IsComputed { get; init; }

        /// <summary>Whether it holds any number of references: a <c>BelongsToMany</c>.</summary>
        public bool IsMany { get; init; }

        /// <summary>Whether it may not be empty: a <c>BelongsToOneOrMany</c>.</summary>
        public bool AtLeastOne { get; init; }
    }

    /// <summary>An aggregate a reference names, declared in this compilation: what its references and its typed id get.</summary>
    private sealed record Target(
        string TypeName,
        string Name,
        string Namespace,
        string Access,
        string KeyTypeName,
        string KeyNamespace,
        string? TypedId)
    {
        public static Target? Of(INamedTypeSymbol target, ITypeSymbol? key, Compilation compilation)
        {
            if (key is null ||
                !SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, compilation.Assembly) ||
                target.ContainingType is not null ||
                target.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
            {
                return null;
            }

            // A typed id of this compilation, declared at its namespace's level, takes the conversion into its own partial.
            var typed = key is INamedTypeSymbol { IsRecord: true, IsValueType: true, ContainingType: null } named &&
                        SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, compilation.Assembly) &&
                        TypedIdShape.Of(named) != TypedIdValue.None &&
                        named.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is RecordDeclarationSyntax record &&
                                                                         record.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword)))
                ? key.Name
                : null;

            // An id nobody declared is generated into its aggregate's namespace: unresolved here, but as much a partial of
            // this compilation as a declared one.
            if (TypedIdShape.IsImplied(key))
            {
                return new Target(
                    target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    target.Name,
                    PartialPropertySource.NamespaceOf(target),
                    target.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
                    ImpliedTypedId.FqnOf(key, compilation) ?? key.Name,
                    PartialPropertySource.NamespaceOf(target),
                    key.Name);
            }

            return new Target(
                target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                target.Name,
                PartialPropertySource.NamespaceOf(target),
                target.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
                key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                key is INamedTypeSymbol k ? PartialPropertySource.NamespaceOf(k) : "",
                typed);
        }
    }
}
