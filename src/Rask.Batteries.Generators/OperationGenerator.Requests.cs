using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Every entry of a partial aggregate gets a request: a type nested in the aggregate, a member per parameter of the entry —
// `Company.CreateRequest`, `Company.UpdateRequest`, `Supply.DistributeRequest` — and an overload of the entry that takes it:
// `Company.Create(request)`, `Company.Update(id, request)`. A plain form binds the request's members and submits it through
// that overload, so its submit is a typed call in the page's own code: `Ui.Form.Model(Model).OnSubmit(r => Company.Create(r))`.
//
// A number, a day, an enum or an id the entry may not be without is a plain member (`decimal CreditLimit`), held empty
// behind it until it is set: a control bound to it shows nothing (IUnsetMembers), and the overload refuses it as required
// under its name. A value object of one value is its value, made through its rules by the overload, every refusal under its
// member; a value object of several values is a group, a list of rows a list of the request's own row type.
public sealed partial class OperationGenerator
{
    /// <summary>The request's const that names what its entry may not be called without, which RASK382 reads.</summary>
    internal const string NeededName = "__Needed";

    private const string UnsetFqn = "global::Rask.Core.Forms.IUnsetMembers";

    // `global::Fleet.Supply.DistributeRequest`: the request of an operation, nested in its aggregate.
    private static string RequestName(string aggregate, string operation) => aggregate + "." + operation + "Request";

    private static string RequestName(OperatedAggregate aggregate, Operation operation) =>
        RequestName(aggregate.FullyQualifiedName, operation.Name);

    // What a reader reads a field off: its member, or for a number or an id held empty its nullable store (`input.__Guns`).
    private static string Held(string owner, FormField field) =>
        owner + "." + (field.Lifted ? "__" : "") + field.Property;

    // A request's members as an object initializer fills them from what the aggregate holds.
    private static IEnumerable<string> RequestAssignments(IEnumerable<FormField> fields) =>
        fields.Where(static f => !Unfilled(f)).SelectMany(static f =>
        {
            // A plain member's setter says it was set; the store behind a lifted one says nothing.
            var filled = (f.Lifted ? "__" : "") + f.Property + " = " + f.Fill;
            return f is { Lifted: true, Unsaid: true } ? new[] { filled, SetName(f.Property) + " = true" } : [filled];
        });

    // The operations a request is made for, on an aggregate declared partial that names no member alike: the first of each name
    // whose every parameter a form field holds, and a generated Create's or Update's — an account's too — which carries any value.
    private static List<Operation> Requested(OperatedAggregate aggregate)
    {
        var requested = new List<Operation>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in aggregate.Operations)
        {
            if (TakesRequest(operation) ? RequestReady(aggregate, operation) : HeldByFields(aggregate, operation, named))
            {
                named.Add(operation.Name);
                requested.Add(operation);
            }
        }

        requested.AddRange(aggregate.Requests.Where(o => RequestReady(aggregate, o)).Distinct());
        return requested;
    }

    // Whether a written operation gets a request: what it takes a form's fields hold, and nothing else is named as it.
    private static bool HeldByFields(OperatedAggregate aggregate, Operation operation, HashSet<string> named) =>
        aggregate.Partial && !named.Contains(operation.Name) && operation.Parameters.All(static p => p.Field is not null) &&
        !aggregate.TakenNames.Contains(operation.Name + "Request", StringComparer.Ordinal);

    // `partial class Supply { public sealed class DistributeRequest { … } }`: the requests, nested in the aggregate.
    private static void AppendRequests(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        if (requested.Count == 0)
        {
            return;
        }

        s.Append("partial class ").AppendLine(aggregate.Name);
        s.AppendLine("{");
        var shared = SharedOf(aggregate, requested);
        if (shared is not null)
        {
            AppendShared(s, aggregate, shared);
        }

        foreach (var operation in requested)
        {
            AppendRequest(s, aggregate, operation, IsShared(operation) ? shared : null);
            if (operation is { Account: true, Factory: true, RequestOnly: false })
            {
                AppendAccountCreate(s, aggregate, operation);
            }
        }

        s.AppendLine("}");
        s.AppendLine();
    }

    // The two an aggregate's fields are shared by, whichever others it has: `Supply.DistributeRequest` is no form of the whole.
    private static bool IsShared(Operation operation) =>
        string.Equals(operation.Name, operation.Factory ? CreateName : UpdateName, StringComparison.Ordinal);

    private static void AppendRequest(StringBuilder s, OperatedAggregate aggregate, Operation operation, SharedRequest? shared)
    {
        var name = operation.Name + "Request";
        var fields = RequestFields(operation);
        s.Append("    /// <summary>What <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .Append("(…)</c> is given, a member per parameter: bind a form's fields to them and submit it with <c>")
            .Append(aggregate.Name).Append('.').Append(operation.Name).Append(operation.Factory ? "(request)" : "(id, request)").AppendLine("</c>.</summary>");
        s.AppendLine("    /// <remarks>A number, a day, an enum or an id it may not be without starts empty, unless the aggregate starts it at a value, and is refused as required while it is empty.</remarks>");
        s.Append("    [global::Rask.Core.Forms.FormOver(typeof(").Append(aggregate.FullyQualifiedName).AppendLine("))]");
        // Partial, so the app can give it rules of its own across its members beside the aggregate:
        // `public sealed partial class CreateRequest : IRules { … }`.
        s.Append("    public sealed partial class ").Append(name).Append(" : ").Append(UnsetFqn)
            .Append(IsReadRequest(aggregate, operation) ? ", " + StoredFieldsFqn : "").AppendLine(SharedBase(shared, null));
        s.AppendLine("    {");
        if (!operation.Factory)
        {
            // The aggregate Of read it off: what the form's rules try the entry on as each field is left.
            s.AppendLine("        internal bool __Read;");
            s.AppendLine();
            s.Append("        internal ").Append(aggregate.IdType).AppendLine(" __Id = default!;");
            s.AppendLine();
        }

        if (!operation.Factory && aggregate.Versioned)
        {
            s.AppendLine("        /// <summary>The version the aggregate was read at — <c>Of(id)</c> sets it — so a save made since of anything the request holds is refused; null runs it on the aggregate as it now stands.</summary>");
            s.AppendLine("        public global::Rask.Values.RowVersion? Version { get; set; }");
            s.AppendLine();
        }

        for (var i = 0; i < fields.Count; i++)
        {
            AppendRequestParameter(s, operation, operation.Parameters[i], fields[i]);
        }

        AppendSharedFaces(s, "        ", shared, null);
        AppendUnset(s, "        ", fields);
        AppendNeeded(s, "        ", operation, fields);
        AppendRequestStoredFields(s, aggregate, operation);
        AppendCopy(s, "        ", operation, name);
        AppendRequestOf(s, aggregate, operation, name);
        foreach (var field in fields)
        {
            if (field.Group is { } group)
            {
                AppendRequestNested(s, operation, group.Model, "The members of <c>" + field.Property + "</c>: one per member of the value object.", group.Members, shared, field);
            }
            else if (field.Rows is { } rows)
            {
                AppendRequestNested(s, operation, rows.Model, "One row of <c>" + field.Property + "</c>: add one with <c>" + field.Property + ".Add()</c>.", rows.Members, shared);
                foreach (var (_, member) in RowGroups(operation.Name, field))
                {
                    AppendRequestNested(s, operation, member.Group!.Model, "The members of a row's <c>" + member.Property + "</c>: one per member of the value object.",
                        member.Group.Members, shared, member);
                }
            }
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    private static void AppendRequestParameter(StringBuilder s, Operation operation, OperationParameter parameter, FormField field)
    {
        AppendRequestProperty(s, "        ", field, "What <c>" + operation.Name + "</c> is given as <c>" + parameter.Name.TrimStart('@') + "</c>.");
        if (field.Clearable)
        {
            s.Append("        /// <summary>Whether <c>").Append(field.Property).AppendLine("</c> is to be cleared rather than kept.</summary>");
            s.Append("        public bool ").Append(field.Property).AppendLine("Cleared { get; set; }");
            s.AppendLine();
        }

        if (field.StoredFrom is not null)
        {
            s.Append("        /// <summary>Whether a value is stored for <c>").Append(field.Property).AppendLine("</c>, which its × clears.</summary>");
            s.Append("        public bool ").Append(field.Property).AppendLine("Stored { get; set; }");
            s.AppendLine();
        }
    }

    // A member; a number or an id that may not be empty is a plain member over a nullable store, which says whether it is set.
    private static void AppendRequestProperty(StringBuilder s, string indent, FormField field, string summary, bool touched = false)
    {
        var flag = FlagOf(field, touched);
        if (!field.Lifted)
        {
            AppendProperty(s, indent, field, summary, flag);
            AppendSetFlag(s, indent, field);
            return;
        }

        var type = field.PropertyType.Substring(0, field.PropertyType.Length - 1);
        var start = field.Default;
        s.Append(indent).Append("/// <summary>").Append(summary)
            .AppendLine(start is null ? " Empty until it is set, and refused as required while it is.</summary>" : "</summary>");
        if (field.Naming is { } naming)
        {
            s.Append(indent).AppendLine(naming);
        }

        s.Append(indent).Append("public ").Append(type).Append(' ').Append(field.Property).Append(" { get => __").Append(field.Property)
            .Append(" ?? default; ").Append(flag is null ? "set => __" + field.Property + " = value;" : "set { __" + field.Property + " = value; " + flag + " = true; }")
            .AppendLine(" }");
        s.AppendLine();
        s.Append(indent).Append("internal ").Append(field.PropertyType).Append(" __").Append(field.Property);
        if (start is not null)
        {
            s.Append(" = ").Append(start);
        }

        s.AppendLine(";");
        s.AppendLine();
        AppendSetFlag(s, indent, field);
    }

    // `bool IUnsetMembers.IsUnset(string member)`: which of its plain numbers and ids nothing has set yet.
    private static void AppendUnset(StringBuilder s, string indent, IEnumerable<FormField> fields)
    {
        var lifted = fields.Where(static f => f.Lifted).ToList();
        s.Append(indent).Append("bool ").Append(UnsetFqn).Append(".IsUnset(string member) =>");
        if (lifted.Count == 0)
        {
            s.AppendLine(" false;");
            s.AppendLine();
            return;
        }

        s.AppendLine();
        s.Append(indent).AppendLine("    member switch");
        s.Append(indent).AppendLine("    {");
        foreach (var property in lifted.Select(static f => f.Property))
        {
            s.Append(indent).Append("        ").Append(SymbolDisplay.FormatLiteral(property, quote: true)).Append(" => __")
                .Append(property).AppendLine(" is null,");
        }

        s.Append(indent).AppendLine("        _ => false,");
        s.Append(indent).AppendLine("    };");
        s.AppendLine();
    }

    // `public const string __Needed = "Name,Price";`: the members the entry may not be called without — those a create starts at
    // nothing, and the parameters of a written step or opener that have no default — which RASK382 reads, from another assembly too.
    private static void AppendNeeded(StringBuilder s, string indent, Operation operation, IEnumerable<FormField> fields)
    {
        var needed = KeepsUnset(operation) ? [] : fields.Where(static f => f.Needed).Select(static f => f.Property).ToList();
        if (needed.Count > 0)
        {
            s.Append(indent).AppendLine(HiddenFqn);
            s.Append(indent).Append("public const string ").Append(NeededName).Append(" = ").Append(Literal(string.Join(",", needed))).AppendLine(";");
            s.AppendLine();
        }
    }

    // What a request that keeps what is stored reads it into, so the caller's is left as it is.
    private static void AppendCopy(StringBuilder s, string indent, Operation operation, string type)
    {
        if (KeepsUnset(operation))
        {
            s.Append(indent).Append("internal ").Append(type).Append(" __Copy() => (").Append(type).AppendLine(")MemberwiseClone();");
            s.AppendLine();
        }
    }

    // `Address = address`: a value object of several values as its group, none as an empty one.
    private static void AppendFromValue(StringBuilder s, string model, FormField field)
    {
        var value = "__" + field.Property;
        s.Append("            /// <summary>The members of a <c>").Append(field.Property).AppendLine("</c> in hand; none of them for a null one.</summary>");
        s.AppendLine("            /// <param name=\"value\">The value object.</param>");
        s.Append("            public static implicit operator ").Append(model).Append('(').Append(field.Group!.Type).Append("? value) => value is { } ").Append(value)
            .Append(" ? new ").Append(model).Append(" { ").Append(string.Join(", ", RequestAssignments(field.Group.Members))).AppendLine(" } : new();");
        s.AppendLine();
    }

    private static void AppendRequestNested(
        StringBuilder s, Operation operation, string model, string summary, EquatableArray<FormField> members, SharedRequest? shared, FormField? group = null)
    {
        var touched = group is { Unsaid: true };
        s.Append("        /// <summary>").Append(summary).AppendLine("</summary>");
        s.Append("        public sealed class ").Append(model).Append(" : ").Append(UnsetFqn).AppendLine(SharedBase(shared, model));
        s.AppendLine("        {");
        foreach (var member in members)
        {
            AppendRequestProperty(s, "            ", member, "Its <c>" + member.Property + "</c>.", touched);
        }

        AppendSharedFaces(s, "            ", shared, model);
        AppendTouched(s, "            ", touched);
        AppendUnset(s, "            ", members);
        if (group is not null)
        {
            AppendFromValue(s, model, group);
        }
        else
        {
            AppendNeeded(s, "            ", operation, members);
            AppendCopy(s, "            ", operation, model);
        }

        s.AppendLine("        }");
        s.AppendLine();
    }

    // `await Supply.UpdateRequest.Of(id)`: the request filled from the stored aggregate, a member from its property of the
    // same name, at the version it is at. Left out for a factory's, and when a member is itself named `Of`.
    private static void AppendRequestOf(StringBuilder s, OperatedAggregate aggregate, Operation operation, string name)
    {
        if (operation.Factory || operation.Parameters.Any(static p => string.Equals(HeldField(p)!.Property, "Of", StringComparison.Ordinal)))
        {
            return;
        }

        s.Append("        /// <summary>The request filled from the stored <c>").Append(aggregate.Name)
            .AppendLine("</c>: each member from its property of the same name, at the version it is at; a member it holds nothing alike for stays empty.</summary>");
        s.AppendLine("        /// <param name=\"id\">The aggregate to read.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the read.</param>");
        s.AppendLine("        /// <returns>The request, filled from what is stored.</returns>");
        s.AppendLine("        /// <exception cref=\"global::Rask.NotFound\">Nothing is stored under <paramref name=\"id\" />.</exception>");
        s.Append("        public static async ").Append(TaskFqn).Append('<').Append(name).Append("> Of(").Append(aggregate.IdType)
            .Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            await ").Append(aggregate.Name).Append("OperationForms.").Append(operation.Name).Append("RequestLoad(id, cancellationToken) ?? ")
            .Append("throw global::Rask.Data.GeneratedOperations.Missing<").Append(aggregate.FullyQualifiedName).AppendLine(">(id!);");
        s.AppendLine();
    }

    // In the forms class: each request's loader and reader, and the overload of its entry that takes it.
    private static void AppendRequestMembers(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        if (requested.Count == 0)
        {
            return;
        }

        foreach (var operation in requested)
        {
            AppendRequestLoader(s, aggregate, operation);
            AppendReader(s, aggregate, operation, RequestName(aggregate, operation));
            AppendKept(s, aggregate, operation);
            AppendRequestRules(s, aggregate, operation);
            AppendAccountMade(s, aggregate, operation);
        }

        AppendRequestMappings(s, aggregate, requested);

        // The opener of the CreateRequest is `X.Create(request)` itself: no entry of the request is generated over it.
        var entries = requested.Where(static o => o is not ({ Factory: true, Synthesized: true, Opener: not null } or { RequestOnly: true })).ToList();
        if (entries.Count == 0)
        {
            return;
        }

        s.AppendLine();
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        foreach (var operation in entries)
        {
            if (operation is { Factory: false, Synthesized: true } and ({ Opener: not null } or { Account: true }))
            {
                // The one that takes the version first: what RASK261's fix writes a call of.
                if (aggregate.Versioned)
                {
                    AppendVersionedRequestEntry(s, aggregate, operation);
                }

                AppendAggregateRequestEntry(s, aggregate, operation);
            }

            AppendRequestEntry(s, aggregate, operation);
            if (operation is { Factory: true, Account: false })
            {
                AppendMany(s, "        ", aggregate, operation.Name, RequestName(aggregate, operation));
            }
        }

        s.AppendLine("    }");
    }

    // `Product.Update(id, version, request)`: the request run at the version the caller read, whatever the request says.
    private static void AppendVersionedRequestEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        s.Append("        /// <summary>Runs <c>").Append(operation.Opener ?? operation.Name).AppendLine("(request)</c> on the aggregate at the version the caller read.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("        /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        s.AppendLine("        /// <param name=\"request\">What the update is given.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("        /// <returns>The saved aggregate, once committed.</returns>");
        s.Append("        [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("        public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(').Append(aggregate.IdType).Append(" id, global::Rask.Values.RowVersion version, ")
            .Append(request).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken = default)");
        s.AppendLine("        {");
        s.AppendLine("            global::System.ArgumentNullException.ThrowIfNull(request);");
        // A copy: nobody read it off the store, so the version is the caller's word, whatever the request was read as.
        s.AppendLine("            var __at = request.__Copy();");
        s.AppendLine("            __at.Version = version;");
        s.Append("            return ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).AppendLine("(id, __at, cancellationToken);");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // The entry's dry run over its request, asked as each field is left and once more on submit — every
    // value object made through its rules, each parameter's attributes, the aggregate's rules and its validators. An update
    // not read with Of has no aggregate to try it on: its members are still made.
    private static void AppendRequestRules(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        var arguments = string.Join(", ", operation.Parameters.Select(static p => Argument(p)));
        s.AppendLine();
        s.Append("    private sealed class ").Append(operation.Name).AppendLine("RequestRules : global::Rask.Core.Forms.IStoreRules");
        s.AppendLine("    {");
        s.Append("        public async global::System.Threading.Tasks.ValueTask<global::System.Collections.Generic.IReadOnlyList<").Append(FailureFqn)
            .Append(">> Check(object model, string? field, ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("        {");
        s.Append("            var input = (").Append(request).AppendLine(")model;");
        s.Append("            var failures = new ").Append(FailureListFqn).AppendLine("();");
        AppendUnreadRules(s, operation);
        if (operation.Account)
        {
            AppendAccountCheck(s, aggregate, operation);
            return;
        }

        s.Append("            if (!").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).AppendLine("))");
        s.AppendLine("            {");
        s.AppendLine("                return failures;");
        s.AppendLine("            }");
        s.AppendLine();
        if (operation.RequestOnly)
        {
            // A request no opener takes has no write to try: what its members are made into is all it is told.
            s.Append("            return await global::System.Threading.Tasks.Task.FromResult<global::System.Collections.Generic.IReadOnlyList<").Append(FailureFqn)
                .AppendLine(">>(failures).ConfigureAwait(false);");
            s.AppendLine("        }");
            s.AppendLine("    }");
            return;
        }

        if (!operation.Factory && !KeepsUnset(operation))
        {
            s.AppendLine("            if (!input.__Read)");
            s.AppendLine("            {");
            s.AppendLine("                return failures;");
            s.AppendLine("            }");
            s.AppendLine();
        }

        s.Append("            return await ").Append(aggregate.FullyQualifiedName).Append(".DryRun").Append(operation.Name).Append('(');
        if (!operation.Factory)
        {
            s.Append("input.__Id, ");
            if (aggregate.Versioned)
            {
                // As it stands now: the save tells what changed since the request was read.
                s.Append("default(global::Rask.Values.RowVersion?), ");
            }
        }

        // A create's is tried as it is made: a member nothing set left where its initializer put it.
        s.Append(arguments.Length > 0 ? arguments + ", " : "").Append(ToldUnset(aggregate, operation)).AppendLine("cancellationToken).ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }

    private static void AppendRequestLoader(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (operation.Factory)
        {
            return;
        }

        var request = RequestName(aggregate, operation);
        var assignments = RequestAssignments(RequestFields(operation)).ToList();
        assignments.AddRange(operation.Parameters.Where(static p => HeldField(p)!.StoredFrom is not null)
            .Select(static p => HeldField(p)!.Property + "Stored = aggregate." + HeldField(p)!.StoredFrom + " is not null"));
        if (aggregate.Versioned)
        {
            assignments.Insert(0, "Version = aggregate.Version");
        }

        assignments.InsertRange(0, ["__Read = true", "__Id = id"]);

        s.AppendLine();
        s.Append("    private static ").Append(request).Append(' ').Append(operation.Name).Append("Filled(").Append(aggregate.IdType).Append(" id, ")
            .Append(aggregate.FullyQualifiedName).AppendLine(" aggregate) =>");
        s.Append("        new ").Append(request).Append("() { ").Append(string.Join(", ", assignments)).AppendLine(" };");

        var filled = operation.Name + "Filled(id, aggregate)";
        s.AppendLine();
        s.Append("    internal static async ").Append(TaskFqn).Append('<').Append(request).Append("?> ").Append(operation.Name).Append("RequestLoad(")
            .Append(aggregate.IdType).Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken) =>");
        s.Append("        await global::Rask.Data.GeneratedModelWrites.FindOrDefault<").Append(aggregate.FullyQualifiedName)
            .Append(">(id!, cancellationToken) is { } aggregate ? ")
            .Append(IsReadRequest(aggregate, operation) ? "global::Rask.Data.GeneratedRequests.Read(id!, " + filled + ")" : filled).AppendLine(" : null;");
    }

    private static void AppendRequestEntryDocs(StringBuilder s, Operation operation, string parameter)
    {
        s.Append("        /// <summary>Runs <c>").Append(operation.Name).Append("(…)</c> with what <paramref name=\"").Append(parameter)
            .AppendLine("\" /> holds: each member made into what the entry takes, every refusal under the member it names.</summary>");
        if (!operation.Factory)
        {
            s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        }

        s.Append("        /// <param name=\"").Append(parameter).AppendLine("\">What the entry is given.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine(operation.Factory || operation.ReturnsSelf
            ? "        /// <returns>The saved aggregate, once committed.</returns>"
            : "        /// <returns>A task that completes once the operation has committed.</returns>");
        s.Append("        [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
    }

    // `Supply.Distribute(id, request)`: the request made into the entry's arguments — every refusal under its member at
    // once — then the entry run with them, checked by what the request was read as.
    private static void AppendRequestEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        var parameter = operation.Parameters.Any(static p => string.Equals(p.Name, "request", StringComparison.Ordinal)) ? "__request" : "request";
        var returns = operation.Factory ? TaskFqn + "<" + aggregate.FullyQualifiedName + ">" : EntryTask(aggregate, operation);
        AppendRequestEntryDocs(s, operation, parameter);
        var modelled = IsModelEntry(operation);
        s.Append(modelled ? "        internal static async " : "        public static async ").Append(returns).Append(' ')
            .Append(modelled ? RequestedName(operation) : operation.Name).Append('(');
        if (!operation.Factory)
        {
            s.Append(aggregate.IdType).Append(" id, ");
        }

        s.Append(request).Append(' ').Append(parameter).Append(", ").Append(TokenFqn).AppendLine(" cancellationToken = default)");
        s.AppendLine("        {");
        s.Append("            global::System.ArgumentNullException.ThrowIfNull(").Append(parameter).AppendLine(");");
        if (operation.Account)
        {
            AppendAccountRun(s, aggregate, operation, parameter);
            return;
        }

        AppendPartEntry(s, aggregate, operation, parameter);
        s.Append("            var __failures = new ").Append(FailureListFqn).Append("(await global::Rask.Core.Forms.RequestRules.Check(")
            .Append(parameter).AppendLine(", cancellationToken).ConfigureAwait(false));");
        s.Append("            if (!").Append(operation.Name).Append("Read(").Append(parameter).Append(", __failures")
            .Append(string.Concat(operation.Parameters.Select(static p => ", out var " + p.Name))).AppendLine(") || __failures.Count > 0)");
        s.AppendLine("            {");
        s.AppendLine("                throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
        s.AppendLine("            }");
        s.AppendLine();
        var hands = operation.Factory || operation.ReturnsSelf ? "return " : "";
        s.Append("            ").Append(hands).Append("await ");
        if (operation.Factory)
        {
            s.Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append('(')
                .Append(string.Concat(operation.Parameters.Select(static p => p.Name + ", "))).Append("cancellationToken)");
        }
        else if (operation is { Synthesized: true, Opener: { } opener })
        {
            // The update opener is handed the request itself, which its mapping reads again on the loaded aggregate.
            var run = operation with { Call = "{ " + Self + "." + opener + "(" + parameter + "); return " + TaskFqn + ".FromResult(" + Self + "); }" };
            s.Append(RequestRunCall(aggregate, run, parameter));
        }
        else
        {
            s.Append(RequestRunCall(aggregate, operation, parameter, string.Join(", ", operation.Parameters.Select(FinalArgument))));
        }

        s.AppendLine(".ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // Each request type, registered as a form's model: what its members' controls are told, which must be filled.
    private static void AppendRequestRegistrations(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        s.Append("        ").Append(ValidationFqn).Append(".RegisterFieldShapes(typeof(").Append(request).Append("), ").Append(operation.Name).AppendLine("ShapeOf);");
        s.Append("        ").Append(ValidationFqn).Append(".RegisterRequiredFields(typeof(").Append(request).Append("), ").Append(operation.Name).AppendLine("Required);");
        foreach (var (key, model) in NestedModelNames(operation))
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterFieldShapes(typeof(").Append(request).Append('.').Append(model).Append("), ").Append(key).AppendLine("ShapeOf);");
            s.Append("        ").Append(ValidationFqn).Append(".RegisterRequiredFields(typeof(").Append(request).Append('.').Append(model).Append("), ").Append(key).AppendLine("Required);");
        }

        AppendOptionalRegistrations(s, request, operation);
        var gated = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Gated).ToList();
        if (gated.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterHiddenFields(typeof(").Append(request).Append("), static property => property switch { ")
                .Append(string.Join(", ", gated.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + ShutCall(aggregate, f))))
                .AppendLine(", _ => false });");
        }

        AppendReadOnlyRegistration(s, aggregate, operation, request);
        if (operation is { RequestOnly: false, Rule.Grants.Count: > 0 })
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterAdmission(typeof(").Append(request).Append("), static () => global::Rask.Data.GeneratedOperations.Admits(")
                .Append(RuleReference(aggregate, operation.Rule)).AppendLine("));");
        }

        s.Append("        ").Append(ValidationFqn).Append(".RegisterStoreRules(typeof(").Append(request).Append("), static _ => new ")
            .Append(operation.Name).AppendLine("RequestRules());");
        var clearable = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Clearable).ToList();
        if (clearable.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterClearing(typeof(").Append(request).Append("), static property => property switch { ")
                .Append(string.Join(", ", clearable.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + SymbolDisplay.FormatLiteral(f.Property + "Cleared", quote: true))))
                .AppendLine(", _ => null });");
        }
    }

    // Each nested model's name, beside the key its shapes and required fields are written under (`ChangeParts` → `PartsRow`).
    private static IEnumerable<(string Key, string Model)> NestedModelNames(Operation operation)
    {
        foreach (var field in operation.Parameters.Select(static p => HeldField(p)!))
        {
            if ((field.Group?.Model ?? field.Rows?.Model) is { } model)
            {
                yield return (operation.Name + field.Property, model);
            }

            foreach (var (key, member) in RowGroups(operation.Name, field))
            {
                yield return (key, member.Group!.Model);
            }
        }
    }
}
