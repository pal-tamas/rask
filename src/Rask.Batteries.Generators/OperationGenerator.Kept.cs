using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// An UpdateRequest says what changes. Each of its members, and each of a row's, tracks whether anything set it — null, false
// and an empty text included — and what nothing set is read off the stored aggregate before the opener is handed the request:
// a value, a reference, the whole list of children, a member of a child a row names by its Id. `UpdateRequest.Of(id)` and a
// form set every one. The caller's request is never written: what is kept is read into a copy.
public sealed partial class OperationGenerator
{
    // Whether the operation's request keeps what nothing set: the mapped Update's.
    private static bool KeepsUnset(Operation operation) => TakesRequest(operation) && !operation.Factory;

    // The members the operation's request holds; the mapped Update's each tracked.
    private static List<FormField> RequestFields(Operation operation) =>
        operation.Parameters.Select(static p => HeldField(p)!).Select(f => KeepsUnset(operation) ? Tracked(f) : f).ToList();

    private static FormField Tracked(FormField field) =>
        field with
        {
            Unsaid = true,
            Rows = field.Rows is { } rows ? rows with { Members = new EquatableArray<FormField>(TrackedRow(rows.Members)) } : null,
        };

    // A row's Id says which child it is, so it is the one member with nothing to keep.
    private static List<FormField> TrackedRow(IEnumerable<FormField> members) => members.Select(static m => IsRowId(m) ? m : m with { Unsaid = true }).ToList();

    private static bool IsRowId(FormField member) => string.Equals(member.Property, "Id", System.StringComparison.Ordinal);

    // Whether the stored value cannot be read back into the request: an attachment is picked anew, so one left out is told to
    // the write, which leaves the stored one where it is.
    private static bool Unfilled(FormField field) => (field.RequestFill ?? field.Fill) is null;

    // `, __unset_Scan: !request.__set_Scan`: the members the write is told to leave as stored.
    private static string ToldUnfilled(Operation operation, System.Func<FormField, string> unset) =>
        string.Concat(operation.Parameters.Select(static p => HeldField(p)!).Where(Unfilled).Select(f => ", " + UnsetName(f.Property) + ": " + unset(f)));

    // What the reader makes of a member the request keeps but cannot hold: nothing while it is unset, never a refusal.
    private static string UnlessUnfilled(Operation operation, FormField field, string made, bool request)
    {
        if (!KeepsUnset(operation) || !Unfilled(field))
        {
            return made;
        }

        return (request ? "!input." + SetName(field.Property) : "input." + field.Property + " is null") + " ? default! : " + made;
    }

    // `UpdateWhole(request)`, `UpdateKept(aggregate, request)` and `UpdatePartly(aggregate, request, token)`, in the forms class.
    private static void AppendKept(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (!KeepsUnset(operation))
        {
            return;
        }

        var request = RequestName(aggregate, operation);
        var fields = RequestFields(operation).Where(static f => !Unfilled(f)).ToList();
        var rows = fields.Where(static f => f.Rows is not null).ToList();
        AppendWhole(s, operation, request, fields, rows);

        s.AppendLine();
        s.Append("    private static ").Append(request).Append(' ').Append(operation.Name).Append("Kept(").Append(aggregate.FullyQualifiedName).Append(" aggregate, ")
            .Append(request).AppendLine(" request)");
        s.AppendLine("    {");
        s.Append("        if (").Append(operation.Name).AppendLine("Whole(request))");
        s.AppendLine("        {");
        s.AppendLine("            return request;");
        s.AppendLine("        }");
        s.AppendLine();
        s.AppendLine("        var __kept = request.__Copy();");
        foreach (var field in fields)
        {
            AppendKeptMember(s, "        ", "request", field);
            if (field.Rows is not null)
            {
                s.AppendLine("        else");
                s.AppendLine("        {");
                s.Append("            __kept.").Append(field.Property).Append(" = [.. global::System.Linq.Enumerable.Select(request.").Append(field.Property)
                    .Append(" ?? [], __row => ").Append(operation.Name).Append(field.Property).AppendLine("Kept(aggregate, __row))];");
                s.AppendLine("        }");
            }
        }

        s.AppendLine("        return __kept;");
        s.AppendLine("    }");
        foreach (var field in rows)
        {
            AppendRowKept(s, aggregate, operation, request, field);
        }

        if (operation.Opener is not null)
        {
            AppendPartly(s, aggregate, operation, request);
        }
    }

    // Whether everything was set, so there is nothing to read off the stored aggregate.
    private static void AppendWhole(StringBuilder s, Operation operation, string request, List<FormField> fields, List<FormField> rows)
    {
        var whole = fields.Select(static f => "!(" + Unset("request", f) + ")")
            .Concat(rows.Select(f => "(request." + f.Property + " ?? []).TrueForAll(" + operation.Name + f.Property + "Whole)"))
            .ToList();
        s.AppendLine();
        s.Append("    private static bool ").Append(operation.Name).Append("Whole(").Append(request).Append(" request) => ")
            .Append(whole.Count == 0 ? "true" : string.Join(" && ", whole)).AppendLine(";");
        foreach (var field in rows)
        {
            var members = KeptOf(field.Rows!).Select(static m => "!(" + Unset("__row", m) + ")").ToList();
            s.AppendLine();
            s.Append("    private static bool ").Append(operation.Name).Append(field.Property).Append("Whole(").Append(request).Append('.').Append(field.Rows!.Model)
                .Append(" __row) => ").Append(members.Count == 0 ? "true" : "__row?.Id is null || (" + string.Join(" && ", members) + ")")
                .AppendLine(";");
        }
    }

    private static IEnumerable<FormField> KeptOf(FormRows rows) => rows.Members.Where(static m => !IsRowId(m) && !Unfilled(m));

    // `if (!request.__set_Note) { __kept.Note = aggregate.Note; }`
    private static void AppendKeptMember(StringBuilder s, string indent, string owner, FormField field)
    {
        s.Append(indent).Append("if (").Append(Unset(owner, field)).AppendLine(")");
        s.Append(indent).AppendLine("{");
        foreach (var assignment in RequestAssignments([field]))
        {
            s.Append(indent).Append("    __kept.").Append(assignment).AppendLine(";");
        }

        s.Append(indent).AppendLine("}");
    }

    // A row that names a stored child, what it leaves unset read off that child; any other row as it is.
    private static void AppendRowKept(StringBuilder s, OperatedAggregate aggregate, Operation operation, string request, FormField field)
    {
        var row = request + "." + field.Rows!.Model;
        var child = "__" + field.Property + "Child";
        s.AppendLine();
        s.Append("    private static ").Append(row).Append(' ').Append(operation.Name).Append(field.Property).Append("Kept(").Append(aggregate.FullyQualifiedName)
            .Append(" aggregate, ").Append(row).AppendLine(" __row)");
        s.AppendLine("    {");
        s.Append("        if (").Append(operation.Name).Append(field.Property).Append("Whole(__row) || global::System.Linq.Enumerable.FirstOrDefault(aggregate.")
            .Append(field.Property).Append(", __child => __child.Id.Equals(__row.Id)) is not { } ").Append(child).AppendLine(")");
        s.AppendLine("        {");
        s.AppendLine("            return __row;");
        s.AppendLine("        }");
        s.AppendLine();
        s.AppendLine("        var __kept = __row.__Copy();");
        foreach (var member in KeptOf(field.Rows))
        {
            AppendKeptMember(s, "        ", "__row", member);
        }

        s.AppendLine("        return __kept;");
        s.AppendLine("    }");
    }

    // The opener run with a request that leaves something out: what is kept read off the loaded aggregate, then every rule of
    // the request asked, as the entry asks them before the load of one that says everything.
    private static void AppendPartly(StringBuilder s, OperatedAggregate aggregate, Operation operation, string request)
    {
        s.AppendLine();
        s.Append("    private static async ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(operation.Name).Append("Partly(")
            .Append(aggregate.FullyQualifiedName).Append(" aggregate, ").Append(request).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("    {");
        s.Append("        request = ").Append(operation.Name).AppendLine("Kept(aggregate, request);");
        s.Append("        var __failures = new ").Append(FailureListFqn).AppendLine("(await global::Rask.Core.Forms.RequestRules.Check(request, cancellationToken).ConfigureAwait(false));");
        s.Append("        if (!").Append(operation.Name).Append("Read(request, __failures").Append(string.Concat(operation.Parameters.Select(static _ => ", out _")))
            .AppendLine(") || __failures.Count > 0)");
        s.AppendLine("        {");
        s.AppendLine("            throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
        s.AppendLine("        }");
        s.AppendLine();
        s.Append("        aggregate.").Append(operation.Opener).AppendLine("(request);");
        s.AppendLine("        return aggregate;");
        s.AppendLine("    }");
    }

    // The mapped Update's entry over a request that leaves something out: loaded first, as what is kept is read off it.
    private static void AppendPartEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation, string parameter)
    {
        if (!KeepsUnset(operation))
        {
            return;
        }

        var run = operation with
        {
            Call = aggregate.Name + "OperationForms." + operation.Name + "Partly(" + Self + ", " + parameter + ", cancellationToken)",
            Parameters = new EquatableArray<OperationParameter>([]),
        };
        s.Append("            if (!").Append(operation.Name).Append("Whole(").Append(parameter).AppendLine("))");
        s.AppendLine("            {");
        s.Append("                return await ").Append(RunCall(aggregate, run, aggregate.Versioned ? parameter + ".Version" : "null")).AppendLine(".ConfigureAwait(false);");
        s.AppendLine("            }");
        s.AppendLine();
    }

    // A request nobody read with Of has no stored aggregate to try: only what was set is asked its rules.
    private static void AppendUnreadRules(StringBuilder s, Operation operation)
    {
        if (!KeepsUnset(operation))
        {
            return;
        }

        s.AppendLine("            if (!input.__Read)");
        s.AppendLine("            {");
        s.Append("                ").Append(operation.Name).Append("Read(input, failures").Append(string.Concat(operation.Parameters.Select(static _ => ", out _"))).AppendLine(");");
        s.AppendLine("                return failures.FindAll(__failure => __failure.Fields.Count == 0 || __failure.Fields[0].Split('.', '[')[0] switch");
        s.AppendLine("                {");
        foreach (var field in RequestFields(operation))
        {
            s.Append("                    ").Append(Literal(field.Property)).Append(" => !(").Append(Unset("input", field)).AppendLine("),");
        }

        s.AppendLine("                    _ => true,");
        s.AppendLine("                });");
        s.AppendLine("            }");
        s.AppendLine();
    }
}
