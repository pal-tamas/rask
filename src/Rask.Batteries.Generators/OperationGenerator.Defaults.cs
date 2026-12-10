using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The Create and Update an aggregate that writes none gets: `await Product.Create(name, price)` and, for an IUpdatable
// one, `await Product.Update(id, version, name, price)` — one parameter per property it stores, a required one for what
// cannot be null, an optional one for what can; a BelongsTo as the id it holds; children with fields of their own as a
// list of rows of a generated `{Child}Row`, written by id on Update; links as the list of ids they name. They are
// entries like any other — New, the dry run, the roles, Form.For — and a Create or Update the aggregate writes itself
// takes their place.
public sealed partial class OperationGenerator
{
    private const string DefaultPrefix = "__Default";
    private const string DefaultUpdateMethod = DefaultPrefix + UpdateName;
    private const string Fresh = "__made";
    private const string HasManyType = "HasMany";

    /// <summary>The default writes of one aggregate: its entries, what its operations class holds for them, its row types.</summary>
    private sealed record DefaultWrites(Operation? Create, Operation? Update, string Members, EquatableArray<RowType> Rows);

    /// <summary>A generated row type: <c>public sealed record SupplyPartRow(…)</c>, beside the child it stands for.</summary>
    private sealed record RowType(string FullName, string Source);

    /// <summary>One value a default write takes, and what it does with it on a create and on an update.</summary>
    private sealed record DefaultInput(EntryValue Value, string OnCreate, string OnUpdate);

    /// <summary>Whether <paramref name="symbol" /> declares a factory: a static method that returns it, of any accessibility.</summary>
    internal static bool DeclaresFactory(INamedTypeSymbol symbol) =>
        symbol.GetMembers().OfType<IMethodSymbol>().Any(m => m.IsStatic && FactoryCallOf(m, symbol) is not null &&
                                                             !m.IsImplicitlyDeclared && m.MethodKind == MethodKind.Ordinary);

    /// <summary>Whether <paramref name="symbol" /> declares its main edit: a public <c>Update</c>.</summary>
    internal static bool DeclaresUpdate(INamedTypeSymbol symbol) =>
        symbol.GetMembers(UpdateName).OfType<IMethodSymbol>().Any(static m => !m.IsStatic && m.DeclaredAccessibility == Accessibility.Public);

    /// <summary>Whether an Update can be generated from what <paramref name="symbol" /> stores (RASK136 says when not).</summary>
    internal static bool CanGenerateUpdate(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken) =>
        CanDefault(symbol, compilation, cancellationToken) is { } builder && !Clashes(builder.Inputs, EntryParameters);

    /// <summary>
    ///     The default Create (when <paramref name="symbol" /> declares no factory) and Update (when it says IUpdatable and
    ///     declares none), or null when it needs neither or stores what no default write can set.
    /// </summary>
    private static DefaultWrites? DefaultsOf(
        INamedTypeSymbol symbol, DeclaredRoles roles, Compilation compilation, CancellationToken cancellationToken)
    {
        var create = !DeclaresFactory(symbol);
        var update = AggregateShape.IsUpdatable(symbol) && !DeclaresUpdate(symbol);
        if ((!create && !update) || CanDefault(symbol, compilation, cancellationToken) is not { } builder)
        {
            return null;
        }

        var inputs = builder.Inputs;
        var location = SymbolLocation.From(symbol);
        var fqn = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var members = new StringBuilder(builder.Members.ToString());

        Operation? created = null;
        roles.TryGetValue(CreateName, out var createRoles);
        if (create && createRoles is not { Constant: false } && !Clashes(inputs, FactoryEntryParameters))
        {
            var given = builder.Key is { } key ? [key, .. inputs] : inputs;
            AppendDefaultCreate(members, fqn, builder, given);
            created = new Operation(
                CreateName,
                TaskFqn + ".FromResult({0})",
                createRoles?.Rule,
                new EquatableArray<OperationParameter>(given.Select(i => Parameter(i.Value with { Operation = CreateName }, symbol))),
                Factory: true,
                createRoles?.ManyAggregates,
                Location: location,
                ReturnType: fqn,
                Synthesized: true);
        }

        Operation? updated = null;
        roles.TryGetValue(UpdateName, out var updateRoles);
        if (update && updateRoles is not { Constant: false } && !Clashes(inputs, EntryParameters))
        {
            AppendDefaultUpdate(members, fqn, inputs);
            updated = new Operation(
                UpdateName,
                "{ " + Self + "." + DefaultPrefix + "{0}; return " + TaskFqn + ".FromResult(" + Self + "); }",
                updateRoles?.Rule,
                new EquatableArray<OperationParameter>(inputs.Select(i => Parameter(i.Value with { Operation = UpdateName }, symbol))),
                Factory: false,
                updateRoles?.ManyAggregates,
                updateRoles?.ForUpdate,
                AggregateShape.HasVersion(symbol) && ReadsOneWay(inputs, compilation),
                location,
                Synthesized: true,
                ReturnsSelf: true);
        }

        return created is null && updated is null
            ? null
            : new DefaultWrites(created, updated, members.ToString(), new EquatableArray<RowType>(builder.Rows));
    }

    private static bool Clashes(List<DefaultInput> inputs, string[] taken) =>
        inputs.Exists(i => taken.Contains(i.Value.Name, StringComparer.Ordinal));

    // As for a written operation: a first parameter that takes a number would read `X.Update(id, 3)` both ways.
    private static bool ReadsOneWay(List<DefaultInput> inputs, Compilation compilation) =>
        inputs.Count == 0 || inputs[0].Value.Rows is not null || inputs[0].Value.Ids is not null ||
        !compilation.ClassifyConversion(compilation.GetSpecialType(SpecialType.System_Int32), inputs[0].Value.Type).IsImplicit;

    // `private static Supply __Create0(Supply? __type, …)`: the factory the entry, New and the dry run call, where a
    // written one would be reached through its accessor — made empty, keyed, and every value written.
    private static void AppendDefaultCreate(StringBuilder s, string fqn, DefaultBuilder builder, List<DefaultInput> inputs)
    {
        s.AppendLine();
        s.Append("    private static ").Append(fqn).Append(" __").Append(CreateName).Append("0(").Append(fqn).Append("? __type")
            .Append(Declarations(inputs)).AppendLine(")");
        s.AppendLine("    {");
        s.Append("        var ").Append(Fresh).Append(" = ").Append(builder.Construct).AppendLine("();");
        if (builder.NewKey is { } newKey)
        {
            s.Append("        ").AppendLine(newKey);
        }

        foreach (var input in inputs)
        {
            s.Append("        ").AppendLine(input.OnCreate);
        }

        s.Append("        return ").Append(Fresh).AppendLine(";");
        s.AppendLine("    }");
    }

    // `internal static void __DefaultUpdate(this Supply __made, …)`: what the Update entry runs on the aggregate it loaded —
    // and the entry taking an UpdateRequest, which the forms class beside it writes.
    private static void AppendDefaultUpdate(StringBuilder s, string fqn, List<DefaultInput> inputs)
    {
        s.AppendLine();
        s.Append("    internal static void ").Append(DefaultUpdateMethod).Append("(this ").Append(fqn).Append(' ').Append(Fresh)
            .Append(Declarations(inputs)).AppendLine(")");
        s.AppendLine("    {");
        foreach (var input in inputs)
        {
            s.Append("        ").AppendLine(input.OnUpdate);
        }

        s.AppendLine("    }");
    }

    // `, string name, decimal price`: the inputs as the method declares them.
    private static string Declarations(List<DefaultInput> inputs) =>
        string.Concat(inputs.Select(static i => ", " + i.Value.Declared + " " + Identifier(i.Value.Name)));

    // What a default write of the aggregate is made of, or null when it stores something none can set: a secret, a child
    // collection that is no HasMany, a grandchild, a key nobody can produce.
    private static DefaultBuilder? CanDefault(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var builder = new DefaultBuilder(symbol, compilation, cancellationToken);
        return builder.Build() ? builder : null;
    }

    /// <summary>Collects one aggregate's default inputs, the accessors they write through and the row types they take.</summary>
    private sealed class DefaultBuilder(INamedTypeSymbol aggregate, Compilation compilation, CancellationToken cancellationToken)
    {
        private readonly HashSet<string> _constructed = new(StringComparer.Ordinal);

        public StringBuilder Members { get; } = new();

        public List<DefaultInput> Inputs { get; } = [];

        public List<RowType> Rows { get; } = [];

        /// <summary>The key a create is given, for a key only the caller can produce; null otherwise.</summary>
        public DefaultInput? Key { get; private set; }

        /// <summary>The statement that keys a new aggregate, or null for a key the store or the caller gives.</summary>
        public string? NewKey { get; private set; }

        /// <summary>The accessor that makes the empty aggregate.</summary>
        public string Construct { get; private set; } = "";

        public bool Build()
        {
            var shape = GeneratedModelShape.Describe(aggregate, cancellationToken);
            if (HoldsSecret(aggregate) || ConstructorOf(aggregate) is not { } construct || !Keyed(shape))
            {
                return false;
            }

            Construct = construct;
            if (ValuesOf(shape, Fresh, "__" + aggregate.Name + "_", Identifier) is not { } values)
            {
                return false;
            }

            var children = new List<DefaultInput>();
            foreach (var child in shape.Children)
            {
                if (ChildRowsOf(child) is not { } input)
                {
                    return false;
                }

                children.Add(input);
            }

            foreach (var composite in shape.CompositeChildren)
            {
                if (LinksOf(composite) is not { } input)
                {
                    return false;
                }

                children.Add(input);
            }

            // Required first, as C# asks; the optional ones after, each its default.
            Inputs.AddRange(values.Where(static v => !v.Value.Optional));
            Inputs.AddRange(values.Where(static v => v.Value.Optional));
            Inputs.AddRange(children);
            return true;
        }

        private static bool HoldsSecret(INamedTypeSymbol entity) =>
            GeneratedModelShape.Properties(entity).Any(static p => AggregateShape.IsSecret(p.Type) || AggregateShape.IsHashedValue(p.Type));

        // `[UnsafeAccessor(Constructor)] static extern Supply __Construct_Supply();`, once per type; null with no parameterless one.
        private string? ConstructorOf(INamedTypeSymbol entity)
        {
            if (!entity.InstanceConstructors.Any(static c => c.Parameters.Length == 0) || !AggregateShape.IsNameableFromGeneratedCode(entity))
            {
                return null;
            }

            var name = "__Construct_" + entity.Name;
            if (_constructed.Add(name))
            {
                Members.AppendLine();
                Members.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Constructor)]");
                Members.Append("    private static extern ").Append(Fqn(entity)).Append(' ').Append(name).AppendLine("();");
            }

            return name;
        }

        // The aggregate's key: a new one this code makes, the store's, or the caller's — given as the create's first value.
        private bool Keyed(ModelShape shape)
        {
            var (source, factory) = KeySourceOf(shape, aggregate);
            switch (source)
            {
                case KeySource.Store:
                    return true;
                case KeySource.Guid when KeyWrite(shape, "__" + aggregate.Name + "_Key") is { } write:
                    NewKey = "if (global::System.Collections.Generic.EqualityComparer<" + shape.IdType!.ToDisplayString(TypeFormat) + ">.Default.Equals(" + Fresh +
                             ".Id, default!)) { " + PropertyWrites.Assignment(write, Fresh, "Id", factory!) + " }";
                    return true;
                case KeySource.Caller when KeyWrite(shape, "__" + aggregate.Name + "_Key") is { } write:
                    var check = shape.IdType!.IsReferenceType ? "global::System.ArgumentNullException.ThrowIfNull(id); " : "";
                    Key = new DefaultInput(new EntryValue("id", shape.IdType, false, shape.Key!, CreateName), check + PropertyWrites.Assignment(write, Fresh, "Id", "id"), "");
                    return true;
                default:
                    return false;
            }
        }

        private Write? KeyWrite(ModelShape shape, string accessor)
        {
            if (shape.Key is not { } key || GeneratedModelShape.WriteKindOf(key) is not { } kind)
            {
                return null;
            }

            var write = PropertyWrites.WriteOf(key, kind, accessor, byRef: false);
            Accessor(write, key.Name);
            return write;
        }

        // One value per stored member, written through its setter or backing field from what `source` reads for its
        // name — the parameter, or a row's member: null when one cannot be written.
        private List<DefaultInput>? ValuesOf(ModelShape shape, string receiver, string prefix, Func<string, string> source)
        {
            var values = new List<DefaultInput>();
            foreach (var member in shape.Members.Where(static m => m.Role == ModelMemberRole.Value))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var property = member.Property;
                if (member.Write is not { } kind)
                {
                    return null;
                }

                var write = PropertyWrites.WriteOf(property, kind, prefix + property.Name, byRef: false);
                Accessor(write, property.Name);
                var name = Camel(property.Name);
                var value = member.IsReference ? ReferenceValue(member, name) : PlainValue(property, name);
                if (value is null)
                {
                    return null;
                }

                var statement = PropertyWrites.Assignment(write, receiver, property.Name, ReferenceOf(member, source(name)));
                var guarded = OwnGuarded(receiver, property, prefix, statement);
                values.Add(new DefaultInput(value, guarded, guarded));
            }

            foreach (var property in shape.ValueCollections.Select(static c => c.Property))
            {
                if (GeneratedModelShape.WriteKindOf(property) is not { } kind)
                {
                    return null;
                }

                var write = PropertyWrites.WriteOf(property, kind, prefix + property.Name, byRef: false);
                Accessor(write, property.Name);
                var name = Camel(property.Name);
                var statement = PropertyWrites.Assignment(write, receiver, property.Name, source(name));
                var guarded = OwnGuarded(receiver, property, prefix, statement);
                values.Add(new DefaultInput(PlainValue(property, name)!, guarded, guarded));
            }

            return values;
        }

        private static EntryValue? PlainValue(IPropertySymbol property, string name)
        {
            var optional = property.NullableAnnotation == NullableAnnotation.Annotated ||
                           property.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            return new EntryValue(name, property.Type, optional, property, "") { EntryDefault = optional ? "default" : null };
        }

        // A BelongsTo is given as the id it holds: `VehicleId? vehicle`, an aggregate of it accepted as its id.
        private EntryValue? ReferenceValue(ModelMember member, string name)
        {
            var optional = BelongsToShape.IsOptional(member.Property);
            var type = optional ? Nullable(member.Type) : member.Type;
            if (BelongsToShape.TargetOf(member.Property.Type) is null)
            {
                return null;
            }

            return new EntryValue(name, type, optional, member.Property, "") { EntryDefault = optional ? "default" : null };
        }

        // The reference an id makes, or the value as it is.
        private static string ReferenceOf(ModelMember member, string value)
        {
            if (!member.IsReference || BelongsToShape.TargetOf(member.Property.Type) is not { } target)
            {
                return value;
            }

            const string kind = "global::Rask.Data.BelongsTo";
            var reference = kind + ".Of<" + Fqn(target) + ", " + member.Type.ToDisplayString(TypeFormat) + ">";
            if (!BelongsToShape.IsOptional(member.Property))
            {
                return reference + "(" + value + ")";
            }

            var given = "__" + member.Property.Name;
            return value + " is { } " + given + " ? (" + kind + "<" + Fqn(target) + ">?)" + reference + "(" + given + ") : null";
        }

        // `HasMany<SupplyPart> Parts` with fields of its own: `IEnumerable<SupplyPartRow>? parts`, each row made into a child
        // on a create and written by its Id on an update. Null for a collection that is no HasMany, or a child that holds
        // children, a secret, or a key only the caller has.
        private DefaultInput? ChildRowsOf(ModelChild child)
        {
            var type = child.ChildType;
            if (!IsHasMany(child.Property.Type) || ConstructorOf(type) is not { } construct || HoldsSecret(type))
            {
                return null;
            }

            var shape = GeneratedModelShape.Describe(type, cancellationToken);
            var (source, factory) = KeySourceOf(shape, type);
            var prefix = "__" + aggregate.Name + "_" + child.Name + "_";
            if (shape.Children.Count > 0 || shape.CompositeChildren.Count > 0 || source is KeySource.Caller or KeySource.None ||
                ValuesOf(shape, "__child", prefix, static name => "__row." + Capitalised(name)) is not { } values ||
                (source == KeySource.Guid && KeyWrite(shape, prefix + "Key") is null) ||
                RowTypeOf(type, values, shape) is not { } row)
            {
                return null;
            }

            var newChild = prefix + "New";
            var fill = prefix + "Fill";
            Members.AppendLine();
            Members.Append("    private static ").Append(Fqn(type)).Append(' ').Append(newChild).Append('(').Append(row.Spec).AppendLine(" __row)");
            Members.AppendLine("    {");
            Members.Append("        var __child = ").Append(construct).AppendLine("();");
            if (source == KeySource.Guid)
            {
                Members.Append("        if (global::System.Collections.Generic.EqualityComparer<").Append(shape.IdType!.ToDisplayString(TypeFormat))
                    .Append(">.Default.Equals(__child.Id, default!)) { ")
                    .Append(PropertyWrites.Assignment(PropertyWrites.WriteOf(shape.Key!, GeneratedModelShape.WriteKindOf(shape.Key!)!.Value, prefix + "Key", false), "__child", "Id", factory!))
                    .AppendLine(" }");
            }

            Members.Append("        ").Append(fill).AppendLine("(__child, __row);");
            Members.AppendLine("        return __child;");
            Members.AppendLine("    }");
            Members.AppendLine();
            Members.Append("    private static void ").Append(fill).Append('(').Append(Fqn(type)).Append(" __child, ").Append(row.Spec).AppendLine(" __row)");
            Members.AppendLine("    {");
            foreach (var value in values)
            {
                Members.Append("        ").AppendLine(value.OnCreate);
            }

            Members.AppendLine("    }");

            var name = Camel(child.Name);
            var parameter = Identifier(name);
            var rows = new EntryValue(name, compilation.ObjectType, true, child.Property, "")
            {
                DisplayType = "global::System.Collections.Generic.IEnumerable<" + row.Spec + ">?",
                EntryDefault = "default",
                Rows = row,
            };
            return new DefaultInput(
                rows,
                Guarded(child.Property, prefix + "Rows",
                    "if (" + parameter + " is not null) { foreach (var __row in " + parameter + ") { " + Fresh + "." + child.Name + ".Add(" + newChild + "(__row)); } }"),
                Guarded(child.Property, prefix + "Rows",
                    "global::Rask.Data.GeneratedModelWrites.Children(" + Fresh + "." + child.Name + ", " + parameter + ", static __row => __row.Id, " + newChild + ", " + fill + ");"));
        }

        // `HasMany<DriverActivity> Activities` of links: `IEnumerable<ActivityId>? activityIds`, written as a set.
        private DefaultInput? LinksOf(ModelCompositeChild composite)
        {
            var child = composite.Child;
            var type = child.ChildType;
            if (composite.Form is not { Kind: CompositeChildKind.Ids, Problem: null, OwnParts.Count: 1 } form || !IsHasMany(child.Property.Type) ||
                ConstructorOf(type) is not { } construct)
            {
                return null;
            }

            var part = form.OwnParts[0];
            var prefix = "__" + aggregate.Name + "_" + child.Name + "_";
            var write = new Write(ModelWriteKind.Setter, prefix + "Part", Fqn(type), part.Type.ToDisplayString(TypeFormat), null, null, "", false);
            Accessor(write, part.Name);
            var link = prefix + "Link";
            var element = part.Type.ToDisplayString(TypeFormat);
            Members.AppendLine();
            Members.Append("    private static ").Append(Fqn(type)).Append(' ').Append(link).Append('(').Append(element).AppendLine(" __id)");
            Members.AppendLine("    {");
            Members.Append("        var __child = ").Append(construct).AppendLine("();");
            Members.Append("        ").AppendLine(PropertyWrites.Assignment(write, "__child", part.Name, "__id"));
            Members.AppendLine("        return __child;");
            Members.AppendLine("    }");

            var name = Camel(FormListName.Ids(child.Name));
            var parameter = Identifier(name);
            var enumerable = compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T).Construct(part.Type);
            var value = new EntryValue(name, enumerable, true, child.Property, "")
            {
                DisplayType = "global::System.Collections.Generic.IEnumerable<" + element + ">?",
                EntryDefault = "default",
                Ids = new IdList(element, "[.. global::System.Linq.Enumerable.Select(aggregate." + child.Name + ", static __c => __c." + part.Name + ")]"),
            };
            return new DefaultInput(
                value,
                Guarded(child.Property, prefix + "Ids",
                    "if (" + parameter + " is not null) { foreach (var __id in global::System.Linq.Enumerable.Distinct(" + parameter + ")) { " + Fresh + "." + child.Name + ".Add(" + link + "(__id)); } }"),
                Guarded(child.Property, prefix + "Ids",
                    "global::Rask.Data.GeneratedModelWrites.Links(" + Fresh + "." + child.Name + ", " + parameter + ", static __c => __c." + part.Name + ", " + link + ");"));
        }

        // `public sealed record SupplyPartRow(string Name, decimal Quantity, string? Note = null, SupplyPartId? Id = null)`:
        // the child's values, the required first, and its Id last — null for a row to add.
        private GeneratedRows? RowTypeOf(INamedTypeSymbol child, List<DefaultInput> values, ModelShape shape)
        {
            var name = child.Name + "Row";
            var ns = child.ContainingNamespace.IsGlobalNamespace ? null : child.ContainingNamespace.ToDisplayString();
            if (Taken(compilation.GetTypeByMetadataName(ns is null ? name : ns + "." + name)) || shape.IdType is null || shape.Key is null ||
                values.Exists(static v => string.Equals(v.Value.Name, "id", StringComparison.Ordinal)))
            {
                return null;
            }

            var id = Nullable(shape.IdType);
            var members = values.Where(static v => !v.Value.Optional).Concat(values.Where(static v => v.Value.Optional))
                .Select(static v => v.Value with { Name = Pascal(v.Value.Name) })
                .Append(new EntryValue("Id", id, true, shape.Key, "") { EntryDefault = "default" })
                .ToList();
            var fqn = (ns is null ? "global::" : "global::" + ns + ".") + name;

            var s = new StringBuilder();
            s.AppendLine("// <auto-generated/>");
            s.AppendLine("#nullable enable");
            if (ns is not null)
            {
                s.Append("namespace ").Append(ns).AppendLine(";");
            }

            s.AppendLine();
            s.Append("/// <summary>One <see cref=\"").Append(Fqn(child)).Append("\" /> as a row the default <c>Create</c> and <c>Update</c> of <c>")
                .Append(aggregate.Name).AppendLine("</c> take: its values, and its <c>Id</c> — null for a row to add.</summary>");
            foreach (var member in members.Select(static m => m.Name))
            {
                s.Append("/// <param name=\"").Append(member).Append("\">Its <c>").Append(member).AppendLine("</c>.</param>");
            }

            s.Append("[global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append(child.DeclaredAccessibility == Accessibility.Public ? "public" : "internal").Append(" sealed record ").Append(name).Append('(')
                .Append(string.Join(", ", members.Select(static m => m.Declared + " " + m.Name + (m.EntryDefault is { } d ? " = " + d : ""))))
                .AppendLine(");");
            Rows.Add(new RowType(fqn, s.ToString()));
            return new GeneratedRows(fqn, members);
        }

        // A type of the row's name the app declares itself; one this generator wrote — which an analyzer, seeing the generated
        // sources, finds — is no clash.
        private static bool Taken(INamedTypeSymbol? existing) =>
            existing is not null && !existing.GetAttributes().Any(static a =>
                a.AttributeClass is { Name: "GeneratedCodeAttribute" } && a.ConstructorArguments.Length > 0 &&
                string.Equals(a.ConstructorArguments[0].Value as string, Tool, StringComparison.Ordinal));

        // Who keys a new row, and how: a typed id over a Guid is made through its constructor, which it always has —
        // its generated Create() comes from a generator a project may not run.
        private (KeySource Source, string? Factory) KeySourceOf(ModelShape shape, INamedTypeSymbol entity)
        {
            var (source, factory) = PropertyWrites.KeySourceOf(shape.IdType, KeyConfiguration.ConfiguresNeverGenerated(entity, cancellationToken));
            if (source != KeySource.Guid || shape.IdType is not { } id || id.SpecialType != SpecialType.None ||
                id.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) is "global::System.Guid")
            {
                return (source, factory);
            }

            return (source, "new " + id.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "(global::Rask.Uuid.Create())");
        }

        // `T?`: a value type as its Nullable, a reference type annotated.
        private ITypeSymbol Nullable(ITypeSymbol type) =>
            type.IsValueType
                ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(type)
                : type.WithNullableAnnotation(NullableAnnotation.Annotated);

        // The aggregate's own members are guarded; a child's are written by its row as they are.
        private string OwnGuarded(string receiver, IPropertySymbol property, string prefix, string statement) =>
            string.Equals(receiver, Fresh, StringComparison.Ordinal) ? Guarded(property, prefix + property.Name, statement) : statement;

        // A Create's or an Update's write of a member that carries [Authorize(Roles = …)]: made only for one its rule admits,
        // the initializer's value (Create) or the stored one (Update) kept for anyone else, and written freely by work with
        // no principal — `if (GeneratedOperations.MayWrite(__Truck_PriceRule)) { … }`.
        private string Guarded(ISymbol member, string name, string statement)
        {
            if (RuleOn(member) is not { Grants.Count: > 0 } rule)
            {
                return statement;
            }

            var field = name + "Rule";
            if (_constructed.Add(field))
            {
                Members.AppendLine();
                Members.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
                Members.Append("    internal static readonly ").Append(AuthorizeDataFqn).Append("[] ").Append(field).Append(" = [")
                    .Append(string.Join(", ", rule.Grants.Select(GrantLiteral))).AppendLine("];");
            }

            return "if (global::Rask.Data.GeneratedOperations.MayWrite(" + field + ")) { " + statement + " }";
        }

        private void Accessor(Write write, string member)
        {
            if (write.Kind != ModelWriteKind.Public && _constructed.Add(write.AccessorName))
            {
                PropertyWrites.EmitAccessor(Members, write, member);
            }
        }

        private static bool IsHasMany(ITypeSymbol type) =>
            type is INamedTypeSymbol { Name: HasManyType, TypeArguments.Length: 1, ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } };

        private static string Fqn(INamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        private static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);

        private static string Pascal(string name) => Capitalised(name);
    }
}
