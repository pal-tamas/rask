using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The writes an aggregate opens with a draft: `public static Task<Product> Create(CreateRequest r) => Create<Product>(r);`
// and `public void Update(UpdateRequest r) => base.Update(r);`. Each is mapped here from what the aggregate stores — one
// value per stored property, a BelongsTo as the id it holds, children with fields of their own as a list of rows of a
// generated `{Child}Row`, links as the list of ids they name — and the entries beside the opener are generated: the
// flattened `X.Create(name, price)` that builds the CreateRequest and calls the opener, `X.New(…)`, the dry run, Form.For,
// and `X.Update(id, version, …)` over the update. Nothing is generated for an aggregate that opens no write: there is no
// default Create any more. The update half of each input (OnUpdate) is also the app's user's, whose account entry writes
// its own members.
public sealed partial class OperationGenerator
{
    private const string DefaultPrefix = "__Default";
    private const string DefaultUpdateMethod = DefaultPrefix + UpdateName;
    private const string FreshMethod = "__Fresh";
    private const string Fresh = "__made";
    private const string HasManyType = "HasMany";

    /// <summary>
    ///     The draft writes of one aggregate: the synthesized Create and Update over its default requests, what its operations
    ///     class holds for them, its row types, and the mappings of the drafts of its own types.
    /// </summary>
    private sealed record DefaultWrites(
        Operation? Create, Operation? Update, string Members, EquatableArray<RowType> Rows, EquatableArray<DraftMapping> Mappings);

    /// <summary>A generated row type: <c>public sealed record SupplyPartRow(…)</c>, beside the child it stands for.</summary>
    private sealed record RowType(string FullName, string Source);

    /// <summary>One value a default write takes, and what it does with it on a create and on an update.</summary>
    private sealed record DefaultInput(EntryValue Value, string OnCreate, string OnUpdate);

    /// <summary>
    ///     The mapping of one draft type of the app's own: <c>ProductDraft __d =&gt; __Draft0(__d)</c>, for a create or an
    ///     update.
    /// </summary>
    /// <param name="Draft">The draft's type, fully qualified.</param>
    /// <param name="Method">The generated method that maps it.</param>
    /// <param name="Update">Whether it writes onto a stored aggregate rather than building a new one.</param>
    private sealed record DraftMapping(string Draft, string Method, bool Update);

    /// <summary>The openers of one aggregate, found once: its create openers and its update openers.</summary>
    private sealed class OpenerSet(List<Opener> creates, List<Opener> updates)
    {
        public List<Opener> Creates { get; } = creates;

        public List<Opener> Updates { get; } = updates;

        public Opener? CreateOf(IMethodSymbol method) => Creates.Find(o => SymbolEqualityComparer.Default.Equals(o.Method, method));

        public Opener? UpdateOf(IMethodSymbol method) => Updates.Find(o => SymbolEqualityComparer.Default.Equals(o.Method, method));

        /// <summary>The public create opener of the generated CreateRequest, or null.</summary>
        public Opener? CreateRequest => Creates.Find(static o => o.DefaultRequest && o.Method.DeclaredAccessibility == Accessibility.Public);

        /// <summary>The update opener of the generated UpdateRequest, or null.</summary>
        public Opener? UpdateRequest => Updates.Find(static o => o.DefaultRequest);
    }

    private static OpenerSet OpenersOf(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var creates = new List<Opener>();
        var updates = new List<Opener>();
        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>())
        {
            if (OpenerShape.CreateOpener(method, symbol, compilation, cancellationToken) is { } create)
            {
                creates.Add(create);
            }
            else if (OpenerShape.UpdateOpener(method, symbol, compilation, cancellationToken) is { } update)
            {
                updates.Add(update);
            }
        }

        return new OpenerSet(creates, updates);
    }

    /// <summary>
    ///     The draft writes of <paramref name="symbol" />, when it opens one with a draft — or null when it opens none, or
    ///     stores what no draft can set (RASK353 then says so at each opener).
    /// </summary>
    private static DefaultWrites? DefaultsOf(
        INamedTypeSymbol symbol, DeclaredRoles roles, OpenerSet openers, List<OperationProblem> problems, Compilation compilation,
        CancellationToken cancellationToken)
    {
        var drafted = openers.Creates.Where(static o => o is { Kind: OpenerKind.Draft, DefaultRequest: false } && o.Method.DeclaredAccessibility == Accessibility.Public)
            .Concat(openers.Updates.Where(static o => o is { Kind: OpenerKind.Draft, DefaultRequest: false }))
            .ToList();
        if (openers.CreateRequest is null && openers.UpdateRequest is null && drafted.Count == 0)
        {
            return null;
        }

        if (CanDefault(symbol, compilation, cancellationToken) is not { } builder)
        {
            foreach (var opener in drafted.Concat(new[] { openers.CreateRequest, openers.UpdateRequest }.OfType<Opener>()))
            {
                problems.Add(new OperationProblem(Rask353.Id, opener.Method.Name,
                    "what " + symbol.Name + " stores — a secret, a child that holds children, a key only the caller has — which no draft sets",
                    SymbolLocation.From(opener.Method)));
            }

            return null;
        }

        var inputs = builder.Inputs;
        var location = SymbolLocation.From(symbol);
        var fqn = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var members = new StringBuilder(builder.Members.ToString());
        var given = builder.Key is { } key ? [key, .. inputs] : inputs;

        Operation? created = null;
        roles.TryGetValue(CreateName, out var createRoles);
        if (openers.CreateRequest is not null && createRoles is not { Constant: false } && !Clashes(inputs, FactoryEntryParameters))
        {
            AppendDefaultCreate(members, fqn, builder, given, "__" + CreateName + "0");
            created = new Operation(
                CreateName,
                TaskFqn + ".FromResult({0})",
                createRoles?.Rule,
                new EquatableArray<OperationParameter>(given.Select(i => Parameter(i.Value with { Operation = CreateName }, symbol))),
                Factory: true,
                createRoles?.ManyAggregates,
                Location: location,
                ReturnType: fqn,
                Synthesized: true,
                Opener: openers.CreateRequest.Method.Name);
        }

        var mappings = new List<DraftMapping>();
        var mapped = 0;
        var freshWritten = false;
        foreach (var opener in drafted)
        {
            var update = !opener.Method.IsStatic;
            var method = (update ? "__Drafted" : "__Draft") + mapped.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (AppendDraftMapping(members, symbol, opener, update ? inputs : given, method, problems) is not { } draft)
            {
                continue;
            }

            mapped++;
            mappings.Add(new DraftMapping(draft, method, update));
            if (!update && !freshWritten)
            {
                AppendDefaultCreate(members, fqn, builder, given, FreshMethod);
                freshWritten = true;
            }
        }

        Operation? updated = null;
        roles.TryGetValue(UpdateName, out var updateRoles);
        var updates = openers.UpdateRequest is not null && updateRoles is not { Constant: false } && !Clashes(inputs, EntryParameters);
        if (updates || mappings.Exists(static m => m.Update))
        {
            AppendDefaultUpdate(members, fqn, inputs);
        }

        if (updates)
        {
            updated = new Operation(
                UpdateName,
                "",
                updateRoles?.Rule,
                new EquatableArray<OperationParameter>(inputs.Select(i => Parameter(i.Value with { Operation = UpdateName }, symbol))),
                Factory: false,
                updateRoles?.ManyAggregates,
                updateRoles?.ForUpdate,
                Location: location,
                Synthesized: true,
                ReturnsSelf: true,
                Opener: openers.UpdateRequest!.Method.Name);
        }

        return new DefaultWrites(created, updated, members.ToString(), new EquatableArray<RowType>(builder.Rows), new EquatableArray<DraftMapping>(mappings));
    }

    private static bool Clashes(List<DefaultInput> inputs, string[] taken) =>
        inputs.Exists(i => taken.Contains(i.Value.Name, StringComparer.Ordinal));

    // `private static Supply __Create0(Supply? __type, …)`: what the flattened entry, New, the dry run and the request's
    // mapping build a new one with — made empty, keyed, and every value written.
    private static void AppendDefaultCreate(StringBuilder s, string fqn, DefaultBuilder builder, List<DefaultInput> inputs, string name)
    {
        s.AppendLine();
        s.Append("    internal static ").Append(fqn).Append(' ').Append(name).Append('(').Append(fqn).Append("? __type")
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

    // `internal static void __DefaultUpdate(this Supply __made, …)`: what the Update entry runs on the aggregate it loaded,
    // and what the mapping of an UpdateRequest writes it with.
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
                values.Add(new DefaultInput(value, statement, OwnGuarded(receiver, property, prefix, statement)));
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
                values.Add(new DefaultInput(PlainValue(property, name)!, statement, OwnGuarded(receiver, property, prefix, statement)));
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
                "if (" + parameter + " is not null) { foreach (var __row in " + parameter + ") { " + Fresh + "." + child.Name + ".Add(" + newChild + "(__row)); } }",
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
                "if (" + parameter + " is not null) { foreach (var __id in global::System.Linq.Enumerable.Distinct(" + parameter + ")) { " + Fresh + "." + child.Name + ".Add(" + link + "(__id)); } }",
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

        // An Update's write of a member that carries [Authorize(Roles = …)]: made only for one its rule admits, the stored
        // value kept for anyone else — `if (GeneratedOperations.Admits(__Truck_PriceRule)) { … }`.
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

            return "if (global::Rask.Data.GeneratedOperations.Admits(" + field + ")) { " + statement + " }";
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
