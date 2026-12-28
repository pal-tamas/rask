using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What a form over an operation tells OperationForm of its model (IStoredFields): the version it is saved at, which moves on
// with the aggregate, and its values one by one — those read off the aggregate, and those the form could not read off it (a
// secret, a file, a parameter the aggregate names nothing alike for) and so cannot tell a change of.
public sealed partial class OperationGenerator
{
    private const string StoredFieldsFqn = "global::Rask.Core.Forms.IStoredFields";

    private static void AppendStoredFields(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        const string values = "global::System.Collections.Generic.ICollection<object?>";
        s.AppendLine("    private global::Rask.Values.RowVersion __version;");
        s.AppendLine();
        s.Append("    global::Rask.Values.RowVersion ").Append(StoredFieldsFqn).AppendLine(".Version { get => __version; set => __version = value; }");
        s.AppendLine();
        s.Append("    void ").Append(StoredFieldsFqn).Append(".Tell(").Append(values).Append(" shown, ").Append(values).AppendLine(" unread)");
        s.AppendLine("    {");
        foreach (var parameter in operation.Parameters)
        {
            var field = HeldField(parameter)!;
            if (!field.Gated)
            {
                AppendTold(s, "        ", "this", field, read: true);
                continue;
            }

            // Behind a shut gate it is neither drawn nor saved, so a change of it is none the reader could see.
            s.Append("        if (!").Append(ShutCall(aggregate, field)).AppendLine(")");
            s.AppendLine("        {");
            AppendTold(s, "            ", "this", field, read: true);
            s.AppendLine("        }");
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // One field's values, in an order both models tell them in: a list's length first, then each row's.
    private static void AppendTold(StringBuilder s, string indent, string owner, FormField field, bool read)
    {
        var filled = read && field.Fill is not null;
        var held = owner + "." + field.Property;
        if (field.Group is { } group)
        {
            foreach (var member in group.Members)
            {
                AppendTold(s, indent, held, member, filled);
            }
        }
        else if (field.Rows is { } rows)
        {
            AppendToldValue(s, indent, held + ".Count", filled);
            s.Append(indent).Append("foreach (var __row in ").Append(held).AppendLine(")");
            s.Append(indent).AppendLine("{");
            foreach (var member in rows.Members)
            {
                AppendTold(s, indent + "    ", "__row", member, filled);
            }

            s.Append(indent).AppendLine("}");
        }
        else if (field.Values)
        {
            AppendToldValue(s, indent, held + ".Count", filled);
            s.Append(indent).Append("foreach (var __value in ").Append(held).AppendLine(")");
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
            AppendToldValue(s, indent, held + "Cleared", read: false);
        }

        if (field.StoredFrom is not null)
        {
            AppendToldValue(s, indent, held + "Stored", read: true);
        }
    }

    private static void AppendToldValue(StringBuilder s, string indent, string value, bool read) =>
        s.Append(indent).Append(read ? "shown" : "unread").Append(".Add(").Append(value).AppendLine(");");
}
