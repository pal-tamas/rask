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
// generated `{Child}Row`, links as the list of ids they name — and the entries beside the opener are generated, each taking
// the request: `X.Create(request, token)`, `X.Create(rows)`, `X.Update(id, version, request)`, the dry run. Nothing is generated for an aggregate that opens no write: there is no
// default Create any more. The update half of each input (OnUpdate) is also the app's user's, whose account entry writes
// its own members.
public sealed partial class OperationGenerator
{
    private const string DefaultPrefix = "__Default";
    private const string DefaultUpdateMethod = DefaultPrefix + UpdateName;
    private const string Fresh = "__made";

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

    /// <summary>
    ///     Every call of a base write the aggregate makes, found once: its create calls and its update calls, the openers among
    ///     them — the calls in its public methods — and the draft calls the mapping is written for, whatever method makes them.
    /// </summary>
    private sealed class OpenerSet(List<Opener> creates, List<Opener> updates)
    {
        public List<Opener> Creates { get; } = creates;

        public List<Opener> Updates { get; } = updates;

        /// <summary>The create opener <paramref name="method" /> is: its first base Create, in a public static method.</summary>
        public Opener? CreateOf(IMethodSymbol method) =>
            Creates.Find(o => SymbolEqualityComparer.Default.Equals(o.Method, method) && IsPublicStatic(o.Method));

        /// <summary>The update opener <paramref name="method" /> is: its first base.Update, in a public method.</summary>
        public Opener? UpdateOf(IMethodSymbol method) =>
            Updates.Find(o => SymbolEqualityComparer.Default.Equals(o.Method, method) && o.Method is { DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary });

        /// <summary>The public create opener of the generated CreateRequest, or null.</summary>
        public Opener? CreateRequest => Creates.Find(static o => o.DefaultRequest && IsPublicStatic(o.Method));

        /// <summary>The public update opener of the generated UpdateRequest, or null.</summary>
        public Opener? UpdateRequest =>
            Updates.Find(static o => o.DefaultRequest && o.Method is { DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary });

        /// <summary>Any base Create handed the generated CreateRequest, in whatever method.</summary>
        public Opener? AnyCreateRequest => Creates.Find(static o => o.DefaultRequest);

        /// <summary>Any base.Update handed the generated UpdateRequest, in whatever method.</summary>
        public Opener? AnyUpdateRequest => Updates.Find(static o => o.DefaultRequest);

        private static bool IsPublicStatic(IMethodSymbol method) =>
            method is { IsStatic: true, DeclaredAccessibility: Accessibility.Public, MethodKind: MethodKind.Ordinary, IsGenericMethod: false };
    }

    private static OpenerSet OpenersOf(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var creates = new List<Opener>();
        var updates = new List<Opener>();
        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>())
        {
            foreach (var call in OpenerShape.Calls(method, symbol, tree => compilation.GetSemanticModel(tree), cancellationToken))
            {
                (call.Update ? updates : creates).Add(call);
            }
        }

        return new OpenerSet(creates, updates);
    }

    /// <summary>
    ///     The draft writes of <paramref name="symbol" />: the mapping of every draft its base calls hand in, the synthesized
    ///     Create and Update over the generated requests — beside a public opener, the entries; with none, the request alone,
    ///     for every partial aggregate whose name a hand-written write does not claim (D2) — or null when there is nothing to
    ///     write. A draft call that cannot be mapped is a RASK35x error at the call.
    /// </summary>
    private static DefaultWrites? DefaultsOf(
        INamedTypeSymbol symbol, DeclaredRoles roles, OpenerSet openers, List<Operation> operations, List<OperationProblem> problems,
        Compilation compilation, CancellationToken cancellationToken)
    {
        var drafted = Distinct(openers.Creates.Where(static o => o is { Kind: OpenerKind.Draft, DefaultRequest: false }))
            .Concat(Distinct(openers.Updates.Where(static o => o is { Kind: OpenerKind.Draft, DefaultRequest: false })))
            .ToList();
        var partial = IsPartial(symbol) && compilation.GetTypeByMetadataName(RequestFormsType) is not null;
        // A hand-written Create or Update whose parameters a request holds keeps its own request of that name (Requests.cs).
        var createClaimed = operations.Exists(static o => o.Factory && Claims(o, CreateName)) ||
                            symbol.MemberNames.Contains(OpenerShape.CreateRequest, StringComparer.Ordinal);
        var updateClaimed = operations.Exists(static o => !o.Factory && Claims(o, UpdateName)) ||
                            symbol.MemberNames.Contains(OpenerShape.UpdateRequest, StringComparer.Ordinal);
        RefuseClaimed(openers.AnyCreateRequest, createClaimed, "Create", problems);
        RefuseClaimed(openers.AnyUpdateRequest, updateClaimed, "Update", problems);

        // A hand-written Create or Update that takes a value no request holds has no request, and none of other members stands in
        // for it: no entry would take that one (RASK383 where it is written).
        var creates = !createClaimed && (openers.AnyCreateRequest is not null || (partial && !Unheld(operations, CreateName)));
        var updates = !updateClaimed && (openers.AnyUpdateRequest is not null || (partial && !Unheld(operations, UpdateName)));
        if (!creates && !updates && drafted.Count == 0)
        {
            return null;
        }

        if (CanDefault(symbol, compilation, cancellationToken) is not { } builder)
        {
            foreach (var opener in drafted.Concat(new[] { openers.AnyCreateRequest, openers.AnyUpdateRequest }.OfType<Opener>()))
            {
                problems.Add(new OperationProblem(Rask353.Id, opener.Method.Name,
                    "what " + symbol.Name + " stores — a secret, a child that holds children or refers to many, a key only the caller has — which no draft sets",
                    SymbolLocation.From(opener.Call.GetLocation())));
            }

            return null;
        }

        var writing = new DraftWriting(
            symbol, builder, new StringBuilder(builder.Members.ToString()), builder.Key is { } key ? [key, .. builder.Inputs] : builder.Inputs,
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), SymbolLocation.From(symbol), problems);
        roles.TryGetValue(CreateName, out var createRoles);
        roles.TryGetValue(UpdateName, out var updateRoles);
        var created = creates ? SynthesizedCreate(writing, createRoles, openers) : null;
        var mappings = MappingsOf(writing, drafted);
        var updated = SynthesizedUpdate(writing, updateRoles, openers, updates, mappings);
        return new DefaultWrites(created, updated, writing.Members.ToString(), new EquatableArray<RowType>(builder.Rows), new EquatableArray<DraftMapping>(mappings));
    }

    /// <summary>What the draft writes of one aggregate are written with, and into.</summary>
    private sealed record DraftWriting(
        INamedTypeSymbol Symbol, DefaultBuilder Builder, StringBuilder Members, List<DefaultInput> Given, string Fqn, SymbolLocation? Location,
        List<OperationProblem> Problems);

    // The synthesized Create over the CreateRequest, with `__Create0` that builds it — or null when it cannot be written.
    private static Operation? SynthesizedCreate(DraftWriting writing, NamedRoles? roles, OpenerSet openers)
    {
        if (!Writable(openers.AnyCreateRequest, roles, writing.Builder.Inputs, FactoryEntryParameters, writing.Problems))
        {
            return null;
        }

        if (openers.AnyCreateRequest is not null)
        {
            writing.Problems.AddRange(UntoldBoxes(writing.Given.Select(static i => i.Value)));
        }

        AppendDefaultCreate(writing.Members, writing.Fqn, writing.Builder, writing.Given, "__" + CreateName + "0");
        var opener = openers.CreateRequest?.Method.Name;
        return new Operation(
            CreateName,
            TaskFqn + ".FromResult({0})",
            roles?.Rule,
            new EquatableArray<OperationParameter>(writing.Given.Select(i => Parameter(i.Value with { Operation = CreateName }, writing.Symbol))),
            Factory: true,
            roles?.ManyAggregates,
            Location: openers.AnyCreateRequest is { } call ? SymbolLocation.From(call.Call.GetLocation()) : writing.Location,
            ReturnType: writing.Fqn,
            Synthesized: true,
            Opener: opener,
            RequestOnly: opener is null,
            Mapped: openers.AnyCreateRequest is not null);
    }

    // The mapping of each draft of the app's own the base calls hand in.
    private static List<DraftMapping> MappingsOf(DraftWriting writing, List<Opener> drafted)
    {
        var mappings = new List<DraftMapping>();
        foreach (var opener in drafted)
        {
            var update = opener.Update;
            var method = (update ? "__Drafted" : "__Draft") + mappings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (AppendDraftMapping(writing, opener, method) is { } draft)
            {
                mappings.Add(new DraftMapping(draft, method, update));
            }
        }

        return mappings;
    }

    // The synthesized Update over the UpdateRequest, with `__DefaultUpdate` that writes it — or null when there is none.
    private static Operation? SynthesizedUpdate(DraftWriting writing, NamedRoles? roles, OpenerSet openers, bool updates, List<DraftMapping> mappings)
    {
        var inputs = writing.Builder.Inputs;
        var writable = updates && Writable(openers.AnyUpdateRequest, roles, inputs, EntryParameters, writing.Problems);
        var parameters = inputs.ConvertAll(i => Parameter(UpdateValue(i.Value), writing.Symbol));
        if (writable || mappings.Exists(static m => m.Update))
        {
            var unfilled = parameters.Select(static p => HeldField(p)).OfType<FormField>().Where(Unfilled).Select(static f => f.Property);
            AppendDefaultUpdate(writing.Members, writing.Fqn, inputs, new HashSet<string>(unfilled, StringComparer.Ordinal));
        }

        if (!writable)
        {
            return null;
        }

        var opener = openers.UpdateRequest?.Method.Name;
        return new Operation(
            UpdateName,
            "",
            roles?.Rule,
            new EquatableArray<OperationParameter>(parameters),
            Factory: false,
            roles?.ManyAggregates,
            roles?.ForUpdate,
            Unversioned: AggregateShape.HasVersion(writing.Symbol),
            Location: openers.AnyUpdateRequest is { } call ? SymbolLocation.From(call.Call.GetLocation()) : writing.Location,
            Synthesized: true,
            ReturnsSelf: true,
            Opener: opener,
            RequestOnly: opener is null,
            Mapped: openers.AnyUpdateRequest is not null);
    }

    // The value as an update takes it: read off what is stored, or left empty — never the initializer a new one starts at.
    private static EntryValue UpdateValue(EntryValue value) => value with { Operation = UpdateName, StartsFrom = null, Stated = false };

    // Whether a written write of the name gets a request of its own: every parameter is a value a request holds.
    private static bool Claims(Operation operation, string name) =>
        string.Equals(operation.Name, name, StringComparison.Ordinal) && operation.Parameters.All(static p => p.Field is not null);

    // Whether a written write of the name takes a value no request holds.
    private static bool Unheld(List<Operation> operations, string name) =>
        operations.Exists(o => string.Equals(o.Name, name, StringComparison.Ordinal) && o.Parameters.Any(static p => p.Field is null));

    // One call per draft type: two calls handing the same type in share its mapping.
    private static IEnumerable<Opener> Distinct(IEnumerable<Opener> calls)
    {
        var all = calls.ToList();
        return all.Where(static c => c.Draft is not null)
            .GroupBy<Opener, ITypeSymbol>(static c => c.Draft!, SymbolEqualityComparer.Default)
            .Select(static g => g.First())
            .Concat(all.Where(static c => c.Draft is null));
    }

    // A call handing in the generated request where a hand-written write claims its name: that request is the written
    // write's own, which no mapping writes — RASK353 at the call.
    private static void RefuseClaimed(Opener? call, bool claimed, string write, List<OperationProblem> problems)
    {
        if (call is not null && claimed)
        {
            problems.Add(new OperationProblem(Rask353.Id, call.Method.Name,
                "the " + write + "Request it hands in is the request of the " + write + "(…) written by hand, which no mapping writes — call that "
                + write + " with its values, or hand in a draft of your own",
                SymbolLocation.From(call.Call.GetLocation())));
        }
    }

    // Whether the synthesized write can be generated: its rule is a constant and no stored member takes a name its entry
    // needs. When a draft call needs it and it cannot be, RASK353 says why at the call.
    private static bool Writable(Opener? call, NamedRoles? roles, List<DefaultInput> inputs, string[] taken, List<OperationProblem> problems)
    {
        var clash = inputs.Find(i => taken.Contains(i.Value.Name, StringComparer.Ordinal));
        if (roles is not { Constant: false } && clash is null)
        {
            return true;
        }

        if (call is not null)
        {
            problems.Add(new OperationProblem(Rask353.Id, call.Method.Name,
                clash is not null
                    ? "the generated request cannot be written, as the stored member '" + Capitalised(clash.Value.Name) + "' takes a name its entry needs — rename the member"
                    : "the generated request cannot be written, as the write's rule is no constant (RASK172)",
                SymbolLocation.From(call.Call.GetLocation())));
        }

        return false;
    }

    private static bool Clashes(List<DefaultInput> inputs, string[] taken) =>
        inputs.Exists(i => taken.Contains(i.Value.Name, StringComparer.Ordinal));

    // `private static Supply __Create0(Supply? __type, …)`: what the dry run and the request's mapping
    // build a new one with — made empty, keyed, and every value written but one a request says nothing set
    // (`__unset_Note: true`), which stays where its initializer put it.
    private static void AppendDefaultCreate(StringBuilder s, string fqn, DefaultBuilder builder, List<DefaultInput> inputs, string name)
    {
        s.AppendLine();
        s.Append("    internal static ").Append(fqn).Append(' ').Append(name).Append('(').Append(fqn).Append("? __type")
            .Append(Declarations(inputs)).Append(string.Concat(inputs.Where(static i => i.Value.Unsaid).Select(static i => ", bool " + UnsetName(i.Value.Name) + " = false")))
            .AppendLine(")");
        s.AppendLine("    {");
        AppendBuilt(s, builder, inputs, told: true);
        s.AppendLine("    }");
    }

    // The new aggregate made empty, keyed, and the inputs given written: every other member stays where its initializer put
    // it — as does one the caller is `told` nothing set.
    private static void AppendBuilt(StringBuilder s, DefaultBuilder builder, IEnumerable<DefaultInput> given, bool told)
    {
        s.Append("        var ").Append(Fresh).Append(" = ").Append(builder.Construct).AppendLine("();");
        if (builder.NewKey is { } newKey)
        {
            s.Append("        ").AppendLine(newKey);
        }

        foreach (var input in given)
        {
            s.Append("        ").Append(told && input.Value.Unsaid ? "if (!" + UnsetName(input.Value.Name) + ") { " + input.OnCreate + " }" : input.OnCreate).AppendLine();
        }

        s.Append("        return ").Append(Fresh).AppendLine(";");
    }

    // `internal static void __DefaultUpdate(this Supply __made, …)`: what the Update entry runs on the aggregate it loaded,
    // and what the mapping of an UpdateRequest writes it with.
    private static void AppendDefaultUpdate(StringBuilder s, string fqn, List<DefaultInput> inputs, HashSet<string>? unfilled = null)
    {
        s.AppendLine();
        s.Append("    internal static void ").Append(DefaultUpdateMethod).Append("(this ").Append(fqn).Append(' ').Append(Fresh)
            .Append(Declarations(inputs))
            .Append(string.Concat(inputs.Where(i => IsUnfilled(i, unfilled)).Select(static i => ", bool " + UnsetName(i.Value.Name) + " = false")))
            .AppendLine(")");
        s.AppendLine("    {");
        foreach (var input in inputs)
        {
            s.Append("        ").AppendLine(IsUnfilled(input, unfilled) ? "if (!" + UnsetName(input.Value.Name) + ") { " + input.OnUpdate + " }" : input.OnUpdate);
        }

        s.AppendLine("    }");
    }

    // Whether the write is told when the request leaves the input unset, as it cannot be read back into the request.
    private static bool IsUnfilled(DefaultInput input, HashSet<string>? unfilled) => unfilled?.Contains(Capitalised(input.Value.Name)) == true;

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

            children.AddRange(shape.References.Select(ReferencesOf));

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
                values.Add(new DefaultInput(PlainValue(property, name), statement, OwnGuarded(receiver, property, prefix, statement)));
            }

            return values;
        }

        private EntryValue PlainValue(IPropertySymbol property, string name)
        {
            var optional = property.NullableAnnotation == NullableAnnotation.Annotated ||
                           property.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            var start = MemberStart.Of(property, compilation, cancellationToken);
            return new EntryValue(name, property.Type, optional, property, "")
            {
                EntryDefault = optional ? "default" : null,
                Stated = start.Stated,
                StartsFrom = start.Code,
            };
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

            return new EntryValue(name, type, optional, member.Property, "")
            {
                EntryDefault = optional ? "default" : null,
                Stated = MemberStart.Of(member.Property, compilation, cancellationToken).Stated,
            };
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
            if (!HasManyShape.Is(child.Property.Type) || ConstructorOf(type) is not { } construct || HoldsSecret(type))
            {
                return null;
            }

            var shape = GeneratedModelShape.Describe(type, cancellationToken);
            var (source, factory) = KeySourceOf(shape, type);
            var prefix = "__" + aggregate.Name + "_" + child.Name + "_";
            if (shape.Children.Count > 0 || shape.CompositeChildren.Count > 0 || shape.References.Count > 0 || source is KeySource.Caller or KeySource.None ||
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
            AppendFill(type, row, values, fill);

            var name = Camel(child.Name);
            var parameter = Identifier(name);
            var told = ToldRows(child, row, prefix);
            var rows = new EntryValue(name, compilation.ObjectType, true, child.Property, "")
            {
                DisplayType = "global::System.Collections.Generic.IEnumerable<" + row.Spec + ">?",
                EntryDefault = "default",
                Rows = row,
            };
            return new DefaultInput(
                rows,
                "if (" + parameter + " is not null) { " + (told is null ? "" : parameter + " = " + told + "(" + parameter + ", null); ") + "foreach (var __row in " + parameter + ") { " + Fresh + "." + child.Name + ".Add(" + newChild + "(__row)); } }",
                Guarded(child.Property, prefix + "Rows",
                    (told is null ? "" : "if (" + parameter + " is not null) { " + parameter + " = " + told + "(" + parameter + ", " + Fresh + "." + child.Name + "); } ") + "global::Rask.Data.GeneratedModelWrites.Children(" + Fresh + "." + child.Name + ", " + parameter + ", static __row => __row.Id, " + newChild + ", " + fill + ");"));
        }

        // `__Truck_Wheels_Told(rows, stored)`: the rows, once each that names no stored child says what a new one may not be
        // without — refused as required under its place otherwise. Null when a row may leave everything out.
        private string? ToldRows(ModelChild child, GeneratedRows row, string prefix)
        {
            var needed = row.Members.Where(static m => m is { Optional: false, StartsFrom: null } && !TakenUnset(m.Type)).Select(static m => m.Name).ToList();
            if (needed.Count == 0)
            {
                return null;
            }

            const string enumerable = "global::System.Collections.Generic.IEnumerable<";
            var name = prefix + "Told";
            Members.AppendLine();
            Members.Append("    private static ").Append(enumerable).Append(row.Spec).Append("> ").Append(name).Append('(').Append(enumerable).Append(row.Spec).Append("> rows, ")
                .Append(enumerable).Append(Fqn(child.ChildType)).AppendLine(">? stored)");
            Members.AppendLine("    {");
            Members.AppendLine("        var __rows = global::System.Linq.Enumerable.ToList(rows);");
            Members.Append("        var __failures = new ").Append(FailureListFqn).AppendLine("();");
            Members.AppendLine("        for (var __i = 0; __i < __rows.Count; __i++)");
            Members.AppendLine("        {");
            Members.AppendLine("            var __row = __rows[__i];");
            Members.AppendLine("            if (__row.Id is not null && stored is not null && global::System.Linq.Enumerable.Any(stored, __child => __child.Id.Equals(__row.Id)))");
            Members.AppendLine("            {");
            Members.AppendLine("                continue;");
            Members.AppendLine("            }");
            Members.AppendLine();
            Members.Append("            var __at = ").Append(Literal(child.Name + "[")).AppendLine(" + __i.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + \"].\";");
            foreach (var member in needed)
            {
                Members.Append("            if (!__row.").Append(SetName(member)).Append(") { __failures.Add(new ").Append(FailureFqn).Append("(global::Rask.Rules.Required, new[] { __at + ")
                    .Append(Literal(member)).AppendLine(" })); }");
            }

            Members.AppendLine("        }");
            Members.AppendLine();
            Members.AppendLine("        return __failures.Count == 0 ? __rows : throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
            Members.AppendLine("    }");
            return name;
        }

        // `private static void __Truck_Wheels_Fill(Wheel __child, WheelRow __row)`: every value something set written onto the child; the rest
        // stays where a new child's initializer put it, or as a stored one holds it.
        private void AppendFill(INamedTypeSymbol type, GeneratedRows row, List<DefaultInput> values, string fill)
        {
            Members.AppendLine();
            Members.Append("    private static void ").Append(fill).Append('(').Append(Fqn(type)).Append(" __child, ").Append(row.Spec).AppendLine(" __row)");
            Members.AppendLine("    {");
            foreach (var value in values)
            {
                Members.Append("        if (__row.").Append(SetName(Capitalised(value.Value.Name))).Append(") { ").Append(value.OnCreate).AppendLine(" }");
            }

            Members.AppendLine("    }");
        }

        // `BelongsToMany<Lamp> Lamps`: `IEnumerable<LampId>? lamps`, written as the set it is.
        private DefaultInput ReferencesOf(ModelReferences references)
        {
            var property = references.Property;
            var name = Camel(property.Name);
            var parameter = Identifier(name);
            var element = references.Key.ToDisplayString(TypeFormat);
            const string enumerable = "global::System.Collections.Generic.IEnumerable<";
            const string select = "global::System.Linq.Enumerable.Select(";
            var value = new EntryValue(name, compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T).Construct(references.Key), true, property, "")
            {
                DisplayType = enumerable + element + ">?",
                EntryDefault = "default",
                Ids = new IdList(element, "[.. " + select + "aggregate." + property.Name + ", static __r => (" + element + ")__r.Key!)]"),
            };
            var write = "if (" + parameter + " is not null) { " + Fresh + "." + property.Name + ".Set(" + select + parameter +
                        ", static __id => global::Rask.Data.BelongsTo.Of<" + Fqn(references.Target) + ", " + element + ">(__id))); }";
            return new DefaultInput(value, write, Guarded(property, "__" + aggregate.Name + "_" + property.Name + "_Ids", write));
        }

        // `HasMany<DriverActivity> Activities` of links: `IEnumerable<ActivityId>? activityIds`, written as a set.
        private DefaultInput? LinksOf(ModelCompositeChild composite)
        {
            var child = composite.Child;
            var type = child.ChildType;
            if (composite.Form is not { Kind: CompositeChildKind.Ids, Problem: null, OwnParts.Count: 1 } form || !HasManyShape.Is(child.Property.Type) ||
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

        // `public sealed record SupplyPartRow { public string Name { get; init { … } } … }`: the child's values, each starting
        // where the child does and tracking whether it was set, the required first, and its Id last — null for a row to add.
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
            s.Append("/// <summary>One <see cref=\"").Append(Fqn(child)).Append("\" /> as a row a draft of <c>").Append(aggregate.Name)
                .AppendLine("</c> takes: a member nothing set keeps where the child starts it, or what the child its <c>Id</c> names holds.</summary>");
            s.Append("[global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append(child.DeclaredAccessibility == Accessibility.Public ? "public" : "internal").Append(" sealed record ").AppendLine(name);
            s.AppendLine("{");
            foreach (var member in members)
            {
                AppendRowMember(s, member);
            }

            s.AppendLine("}");
            Rows.Add(new RowType(fqn, s.ToString()));
            return new GeneratedRows(fqn, members);
        }

        private static void AppendRowMember(StringBuilder s, EntryValue member)
        {
            var id = string.Equals(member.Name, "Id", StringComparison.Ordinal);
            s.Append("    /// <summary>").Append(id ? "The child it is, or null for a row to add." : "Its <c>" + member.Name + "</c>.").AppendLine("</summary>");
            s.Append("    public ").Append(member.Declared).Append(' ').Append(member.Name)
                .Append(id ? " { get; init; }" : " { get; init { field = value; " + SetName(member.Name) + " = true; } }");
            if (member.StartsFrom is { } start)
            {
                s.Append(" = ").Append(start).Append(';');
            }
            else if (!member.Optional && member.Type.IsReferenceType)
            {
                s.Append(member.Type.SpecialType == SpecialType.System_String ? " = \"\";" : " = default!;");
            }

            s.AppendLine();
            s.AppendLine();
            if (!id)
            {
                s.Append("    internal bool ").Append(SetName(member.Name)).AppendLine(";");
                s.AppendLine();
            }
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

        private static string Fqn(INamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        private static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);

        private static string Pascal(string name) => Capitalised(name);
    }
}
