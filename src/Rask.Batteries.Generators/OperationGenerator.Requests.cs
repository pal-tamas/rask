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
// member; a value object of several values is a group, a list of rows a list of the request's own row type — as the
// fields of Form.For hold them, whose readers the overload shares.
public sealed partial class OperationGenerator
{
    private const string UnsetFqn = "global::Rask.Core.Forms.IUnsetMembers";

    // `global::Fleet.Supply.DistributeRequest`: the request of an operation, nested in its aggregate.
    private static string RequestName(string aggregate, string operation) => aggregate + "." + operation + "Request";

    private static string RequestName(OperatedAggregate aggregate, Operation operation) =>
        RequestName(aggregate.FullyQualifiedName, operation.Name);

    // What a reader reads a field off: its member, or for a number or an id held empty its nullable store (`input.__Guns`).
    private static string Held(string owner, FormField field, bool request) =>
        owner + "." + (request && field.Lifted ? "__" : "") + field.Property;

    // A request's members as an object initializer fills them from what the aggregate holds.
    private static IEnumerable<string> RequestAssignments(IEnumerable<FormField> fields) =>
        fields.Where(static f => (f.RequestFill ?? f.Fill) is not null)
            .Select(static f => (f.Lifted ? "__" : "") + f.Property + " = " + (f.RequestFill ?? f.Fill));

    // The operations a request is made for: those with a form, on an aggregate declared partial that names no member alike.
    private static List<Operation> Requested(OperatedAggregate aggregate, List<(Operation Operation, bool Marked)> formed) =>
        aggregate.Partial
            ? formed.Select(static f => f.Operation)
                .Where(o => !o.Account && !aggregate.TakenNames.Contains(o.Name + "Request", StringComparer.Ordinal))
                .ToList()
            : [];

    // `partial class Supply { public sealed class DistributeRequest { … } }`: the requests, nested in the aggregate.
    private static void AppendRequests(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        if (requested.Count == 0)
        {
            return;
        }

        s.Append("partial class ").AppendLine(aggregate.Name);
        s.AppendLine("{");
        foreach (var operation in requested)
        {
            AppendRequest(s, aggregate, operation);
        }

        s.AppendLine("}");
        s.AppendLine();
    }

    private static void AppendRequest(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var name = operation.Name + "Request";
        var fields = operation.Parameters.Select(static p => p.Field!).ToList();
        s.Append("    /// <summary>What <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .Append("(…)</c> is given, a member per parameter: bind a form's fields to them and submit it with <c>")
            .Append(aggregate.Name).Append('.').Append(operation.Name).Append(operation.Factory ? "(request)" : "(id, request)").AppendLine("</c>.</summary>");
        s.AppendLine("    /// <remarks>A number, a day, an enum or an id it may not be without starts empty, and is refused as required until it is set.</remarks>");
        s.Append("    public sealed class ").Append(name).Append(" : ").Append(UnsetFqn)
            .AppendLine(operation.Verbs.Count > 0 ? ", global::Rask.Core.Forms.IRowEdits" : "");
        s.AppendLine("    {");
        if (operation.Verbs.Count > 0)
        {
            // A row added, marked removed or brought back is the reader's work, which a re-read of the form keeps.
            s.Append("        bool global::Rask.Core.Forms.IRowEdits.HasRowEdits => ")
                .Append(string.Join(" || ", operation.Verbs.Select(static v => v.Field.Property + ".__Touched"))).AppendLine(";");
            s.AppendLine();
        }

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
            s.AppendLine("        /// <summary>The version the aggregate was read at — <c>Of(id)</c> sets it — so a save made since is refused; null runs it on the aggregate as it now stands.</summary>");
            s.AppendLine("        public int? Version { get; set; }");
            s.AppendLine();
        }

        foreach (var parameter in operation.Parameters)
        {
            var field = parameter.Field!;
            AppendRequestProperty(s, "        ", field, "What <c>" + operation.Name + "</c> is given as <c>" + parameter.Name.TrimStart('@') + "</c>.");
            if (field.Clearable)
            {
                s.Append("        /// <summary>Whether <c>").Append(field.Property).AppendLine("</c> is to be cleared rather than kept.</summary>");
                s.Append("        public bool ").Append(field.Property).AppendLine("Cleared { get; set; }");
                s.AppendLine();
            }
        }

        foreach (var verbs in operation.Verbs)
        {
            AppendRequestProperty(s, "        ", verbs.Field,
                "The rows of <c>" + verbs.Field.Property + "</c> — <c>Of(id)</c> fills one per child as it is stored — written through <c>" + verbs.Add.Name + "</c>" +
                (verbs.Change is { } change ? ", <c>" + change.Name + "</c>" : "") + (verbs.Remove is { } remove ? " and <c>" + remove.Name + "</c>" : "") +
                " in the entry's own save: <c>" + verbs.Field.Property + ".Add()</c> appends a blank row, <c>row.Remove()</c> marks one removed.");
        }

        AppendUnset(s, "        ", fields);
        AppendRequestOf(s, aggregate, operation, name);
        foreach (var field in fields)
        {
            if (field.Group is { } group)
            {
                AppendRequestNested(s, group.Model, "The members of <c>" + field.Property + "</c>: one per member of the value object.", group.Members);
            }
            else if (field.Rows is { } rows)
            {
                AppendRequestNested(s, rows.Model, "One row of <c>" + field.Property + "</c>: add one with <c>" + field.Property + ".Add(new())</c>.", rows.Members);
                foreach (var (_, member) in RowGroups(operation.Name, field))
                {
                    AppendRequestNested(s, member.Group!.Model, "The members of a row's <c>" + member.Property + "</c>: one per member of the value object.", member.Group.Members);
                }
            }
        }

        foreach (var verbs in operation.Verbs)
        {
            var rows = verbs.Field.Rows!;
            AppendRequestNested(s, rows.Model, "One row of <c>" + verbs.Field.Property + "</c>: a child as it is stored, with its <c>Id</c>, or one to add.", rows.Members,
                b => AppendVerbRowMembers(b, rows.Model, verbs));
            AppendVerbRowList(s, rows.Model, verbs.Field.Property);
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // A member; a number or an id that may not be empty is a plain member over a nullable store, which says whether it is set.
    private static void AppendRequestProperty(StringBuilder s, string indent, FormField field, string summary)
    {
        if (!field.Lifted)
        {
            AppendProperty(s, indent, field, summary);
            return;
        }

        var type = field.PropertyType.Substring(0, field.PropertyType.Length - 1);
        s.Append(indent).Append("/// <summary>").Append(summary).AppendLine(" Empty until it is set, and refused as required while it is.</summary>");
        if (field.Naming is { } naming)
        {
            s.Append(indent).AppendLine(naming);
        }

        s.Append(indent).Append("public ").Append(type).Append(' ').Append(field.Property).Append(" { get => __").Append(field.Property)
            .Append(" ?? default; set => __").Append(field.Property).AppendLine(" = value; }");
        s.AppendLine();
        s.Append(indent).Append("internal ").Append(field.PropertyType).Append(" __").Append(field.Property);
        if (field.Default is { } start)
        {
            s.Append(" = ").Append(start);
        }

        s.AppendLine(";");
        s.AppendLine();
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

    private static void AppendRequestNested(
        StringBuilder s, string model, string summary, EquatableArray<FormField> members, Action<StringBuilder>? more = null)
    {
        s.Append("        /// <summary>").Append(summary).AppendLine("</summary>");
        s.Append("        public sealed class ").Append(model).Append(" : ").Append(UnsetFqn)
            .AppendLine(more is null ? "" : ", global::Rask.Core.Forms.IFixedFields");
        s.AppendLine("        {");
        foreach (var member in members)
        {
            AppendRequestProperty(s, "            ", member, "Its <c>" + member.Property + "</c>.");
        }

        AppendUnset(s, "            ", members);
        more?.Invoke(s);
        s.AppendLine("        }");
        s.AppendLine();
    }

    // `await Supply.UpdateRequest.Of(id)`: the request filled from the stored aggregate, a member from its property of the
    // same name, at the version it is at. Left out for a factory's, and when a member is itself named `Of`.
    private static void AppendRequestOf(StringBuilder s, OperatedAggregate aggregate, Operation operation, string name)
    {
        if (operation.Factory || operation.Parameters.Any(static p => string.Equals(p.Field!.Property, "Of", StringComparison.Ordinal)))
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
            AppendReader(s, aggregate, operation, RequestName(aggregate, operation), request: true);
            AppendVerbRows(s, aggregate, operation);
            AppendRequestRules(s, aggregate, operation);
        }

        s.AppendLine();
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        foreach (var operation in requested)
        {
            AppendRequestEntry(s, aggregate, operation);
        }

        s.AppendLine("    }");
    }

    // The entry's dry run over its request, asked as Form.For's is: as each field is left and once more on submit — every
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
        // A list written through verbs is made too, so a row's value is refused as it is left; the verbs run only on submit.
        var verbRows = string.Concat(operation.Verbs.Select(v =>
            " & " + operation.Name + v.Field.Property + "Made(input." + v.Field.Property + ", " + SymbolDisplay.FormatLiteral(v.Field.Property, quote: true) +
            ", failures).Count >= 0"));
        s.Append("            if (!").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).Append(')');
        if (verbRows.Length > 0)
        {
            s.Append(verbRows).Append(" || failures.Count > 0");
        }

        s.AppendLine(")");
        s.AppendLine("            {");
        s.AppendLine("                return failures;");
        s.AppendLine("            }");
        s.AppendLine();
        if (!operation.Factory)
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
                s.Append("input.Version.GetValueOrDefault(), ");
            }
        }

        s.Append(arguments.Length > 0 ? arguments + ", " : "").AppendLine("cancellationToken).ConfigureAwait(false);");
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
        var assignments = RequestAssignments(FormFieldsOf(operation)).ToList();
        if (aggregate.Versioned)
        {
            assignments.Insert(0, "Version = aggregate.Version");
        }

        assignments.InsertRange(0, ["__Read = true", "__Id = id"]);

        s.AppendLine();
        s.Append("    internal static async ").Append(TaskFqn).Append('<').Append(request).Append("?> ").Append(operation.Name).Append("RequestLoad(")
            .Append(aggregate.IdType).Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken) =>");
        s.Append("        await global::Rask.Data.GeneratedModelWrites.FindOrDefault<").Append(aggregate.FullyQualifiedName)
            .Append(">(id!, cancellationToken) is { } aggregate ? new ").Append(request).Append("()");
        if (assignments.Count > 0)
        {
            s.Append(" { ").Append(string.Join(", ", assignments)).Append(" }");
        }

        s.AppendLine(" : null;");
    }

    // `Supply.Distribute(id, request)`: the request made into the entry's arguments — every refusal under its member at
    // once — then the entry run with them, at the version the request was read at.
    private static void AppendRequestEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        var parameter = operation.Parameters.Any(static p => string.Equals(p.Name, "request", StringComparison.Ordinal)) ? "__request" : "request";
        var returns = operation.Factory ? TaskFqn + "<" + aggregate.FullyQualifiedName + ">" : EntryTask(aggregate, operation);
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
        s.Append("        public static async ").Append(returns).Append(' ').Append(operation.Name).Append('(');
        if (!operation.Factory)
        {
            s.Append(aggregate.IdType).Append(" id, ");
        }

        s.Append(request).Append(' ').Append(parameter).Append(", ").Append(TokenFqn).AppendLine(" cancellationToken = default)");
        s.AppendLine("        {");
        s.Append("            global::System.ArgumentNullException.ThrowIfNull(").Append(parameter).AppendLine(");");
        s.Append("            var __failures = new ").Append(FailureListFqn).Append("(await global::Rask.Core.Forms.RequestRules.Check(")
            .Append(parameter).AppendLine(", cancellationToken).ConfigureAwait(false));");
        s.Append("            var __read = ").Append(operation.Name).Append("Read(").Append(parameter).Append(", __failures")
            .Append(string.Concat(operation.Parameters.Select(static p => ", out var " + p.Name))).AppendLine(");");
        foreach (var verbs in operation.Verbs)
        {
            var property = verbs.Field.Property;
            s.Append("            var __v_").Append(property).Append(" = ").Append(operation.Name).Append(property).Append("Made(").Append(parameter).Append('.')
                .Append(property).Append(", ").Append(SymbolDisplay.FormatLiteral(property, quote: true)).AppendLine(", __failures);");
        }

        s.AppendLine("            if (!__read || __failures.Count > 0)");
        s.AppendLine("            {");
        s.AppendLine("                throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
        s.AppendLine("            }");
        s.AppendLine();
        if (operation.Verbs.Count > 0)
        {
            // The rows' verbs wait for the aggregate the entry loads, and run after its own step, before its one save.
            s.Append("            using var __verbs = ").Append(RowVerbsFqn).Append(".Around<").Append(aggregate.FullyQualifiedName)
                .Append(">(id!, (__aggregate, __token) => ").Append(operation.Name).Append("Verbs(__aggregate, ").Append(parameter)
                .Append(string.Concat(operation.Verbs.Select(static v => ", __v_" + v.Field.Property))).AppendLine(", __token));");
        }

        var hands = operation.Factory || operation.ReturnsSelf ? "return " : "";
        s.Append("            ").Append(hands).Append("await ");
        if (operation.Factory)
        {
            s.Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append('(')
                .Append(string.Concat(operation.Parameters.Select(static p => p.Name + ", "))).Append("cancellationToken)");
        }
        else
        {
            s.Append(RunCall(aggregate, operation, aggregate.Versioned ? parameter + ".Version" : "null"));
        }

        s.AppendLine(".ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // Each request type, registered as its form's model is: what its members' controls are told, which must be filled.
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
        var gated = operation.Parameters.Select(static p => p.Field!).Where(static f => f.Gated).ToList();
        if (gated.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterHiddenFields(typeof(").Append(request).Append("), static property => property switch { ")
                .Append(string.Join(", ", gated.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + ShutCall(aggregate, f))))
                .AppendLine(", _ => false });");
        }

        s.Append("        ").Append(ValidationFqn).Append(".RegisterStoreRules(typeof(").Append(request).Append("), static _ => new ")
            .Append(operation.Name).AppendLine("RequestRules());");
        var clearable = operation.Parameters.Select(static p => p.Field!).Where(static f => f.Clearable).ToList();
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
        foreach (var field in FormFieldsOf(operation))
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
