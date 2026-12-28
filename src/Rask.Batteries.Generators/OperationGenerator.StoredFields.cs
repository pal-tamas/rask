using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What a form over an operation tells OperationForm of its model (IStoredFields): the version it is saved at, which moves on
// with the aggregate, and its values one by one — those read off the aggregate, and those the form could not read off it (a
// secret, a file, a parameter the aggregate names nothing alike for) and so cannot tell a change of. An entry's request tells
// the entry the same (GeneratedRequest): it was read with `Of(id)`, and the entry compares it with what is stored now.
public sealed partial class OperationGenerator
{
    private const string StoredFieldsFqn = "global::Rask.Core.Forms.IStoredFields";

    private static void AppendStoredFields(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.AppendLine("    private global::Rask.Values.RowVersion __version;");
        s.AppendLine();
        s.Append("    global::Rask.Values.RowVersion ").Append(StoredFieldsFqn).AppendLine(".Version { get => __version; set => __version = value; }");
        s.AppendLine();
        AppendTell(s, "    ", aggregate, operation, request: false);
    }

    // The same of an entry's request, whose version its reader may take away or say another of.
    private static void AppendRequestStoredFields(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (!IsReadRequest(aggregate, operation))
        {
            return;
        }

        s.Append("        global::Rask.Values.RowVersion ").Append(StoredFieldsFqn).AppendLine(".Version { get => Version.GetValueOrDefault(); set => Version = value; }");
        s.AppendLine();
        AppendTell(s, "        ", aggregate, operation, request: true);
    }

    // Whether the operation's request is read off a versioned aggregate, and so remembers what it was read as.
    private static bool IsReadRequest(OperatedAggregate aggregate, Operation operation) => !operation.Factory && aggregate.Versioned;

    // `new GeneratedRequest<Supply>(request, request.Version, __stored => UpdateFilled(id, __stored))`: what a request's entry
    // is run with in place of a version, so it is checked by what the request was read as.
    private static string RequestVersion(OperatedAggregate aggregate, Operation operation, string request) =>
        "new global::Rask.Data.GeneratedRequest<" + aggregate.FullyQualifiedName + ">(" + request + ", " + request + ".Version, __stored => " +
        operation.Name + "Filled(id, __stored))";

    private static void AppendTell(StringBuilder s, string indent, OperatedAggregate aggregate, Operation operation, bool request)
    {
        const string values = "global::System.Collections.Generic.ICollection<object?>";
        s.Append(indent).Append("void ").Append(StoredFieldsFqn).Append(".Tell(").Append(values).Append(" shown, ").Append(values).AppendLine(" unread)");
        s.Append(indent).AppendLine("{");
        foreach (var parameter in operation.Parameters)
        {
            var field = HeldField(parameter)!;
            if (!field.Gated)
            {
                AppendTold(s, indent + "    ", "this.", field, read: true, request);
                continue;
            }

            // Behind a shut gate it is neither drawn nor saved, so a change of it is none the reader could see.
            s.Append(indent).Append("    if (!").Append(ShutCall(aggregate, field)).AppendLine(")");
            s.Append(indent).AppendLine("    {");
            AppendTold(s, indent + "        ", "this.", field, read: true, request);
            s.Append(indent).AppendLine("    }");
        }

        s.Append(indent).AppendLine("}");
        s.AppendLine();
    }

    // One field's values, in an order both models tell them in: a list's length first, then each row's. A request is the
    // page's to write, so a group, a list or a row of it may be null; a number it holds empty is told as held.
    private static void AppendTold(StringBuilder s, string indent, string owner, FormField field, bool read, bool request)
    {
        var filled = read && ((request ? field.RequestFill : null) ?? field.Fill) is not null;
        var named = owner + field.Property;
        var held = request && field.Lifted ? owner + "__" + field.Property : named;
        var member = request ? "?." : ".";
        var rowsOf = request ? "(" + held + " ?? [])" : held;
        if (field.Group is { } group)
        {
            foreach (var part in group.Members)
            {
                AppendTold(s, indent, held + member, part, filled, request);
            }
        }
        else if (field.Rows is { } rows)
        {
            AppendToldValue(s, indent, held + member + "Count", filled);
            s.Append(indent).Append("foreach (var __row in ").Append(rowsOf).AppendLine(")");
            s.Append(indent).AppendLine("{");
            foreach (var part in rows.Members)
            {
                AppendTold(s, indent + "    ", "__row" + member, part, filled, request);
            }

            s.Append(indent).AppendLine("}");
        }
        else if (field.Values)
        {
            AppendToldValue(s, indent, held + member + "Count", filled);
            s.Append(indent).Append("foreach (var __value in ").Append(rowsOf).AppendLine(")");
            s.Append(indent).AppendLine("{");
            AppendToldValue(s, indent + "    ", "__value", filled);
            s.Append(indent).AppendLine("}");
        }
        else
        {
            AppendToldValue(s, indent, held, filled);
        }

        if (field.Clearable)
        {
            AppendToldValue(s, indent, named + "Cleared", read: false);
        }

        if (field.StoredFrom is not null)
        {
            AppendToldValue(s, indent, named + "Stored", read: true);
        }
    }

    private static void AppendToldValue(StringBuilder s, string indent, string value, bool read) =>
        s.Append(indent).Append(read ? "shown" : "unread").Append(".Add(").Append(value).AppendLine(");");
}
