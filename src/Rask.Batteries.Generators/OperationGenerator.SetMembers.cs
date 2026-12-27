using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Rask.Batteries.Generators;

// A member whose initializer generated code cannot say again — `Clock.Now`, `Guid.NewGuid()`, a computed static, a
// reference — starts empty in the generated CreateRequest and in its rows, which then track whether anything set it
// (EntryValue.Unsaid): the create writes it when something did, null, false and an empty text included, and leaves the
// aggregate's own initializer when nothing did. Every other member needs no tracking: the request starts where it does.
public sealed partial class OperationGenerator
{
    // What a group's setters tell: that a member of it was set, though the group itself was not.
    private const string Touched = "__touched";

    // `__set_Note`: the field of a request or a row that says its Note was set.
    private static string SetName(string property) => "__set_" + property;

    // `__unset_Note`: what a create or a row type is told of a Note nothing set.
    private static string UnsetName(string name) => "__unset_" + Capitalised(name);

    // What the setter of `field` sets besides it: its group's word, its own, or nothing.
    private static string? FlagOf(FormField field, bool touched)
    {
        if (touched)
        {
            return Touched;
        }

        return field.Unsaid ? SetName(field.Property) : null;
    }

    private static void AppendSetFlag(StringBuilder s, string indent, FormField field)
    {
        if (field.Unsaid)
        {
            s.Append(indent).Append("internal bool ").Append(SetName(field.Property)).AppendLine(";");
            s.AppendLine();
        }
    }

    private static void AppendTouched(StringBuilder s, string indent, bool touched)
    {
        if (touched)
        {
            s.Append(indent).Append("internal bool ").Append(Touched).AppendLine(";");
            s.AppendLine();
        }
    }

    // `!input.__set_Note`, and for a group `!input.__set_Box && !input.Box.__touched`: whether nothing set the member.
    private static string Unset(string owner, FormField field) =>
        "!" + owner + "." + SetName(field.Property) + (field.Group is null ? "" : " && !" + owner + "." + field.Property + "." + Touched);

    // The same of a request's member. Behind a shut gate a new row stores nothing, so it is written so there: what the
    // rules and `before` see is what is stored.
    private static string Unset(OperatedAggregate aggregate, string owner, FormField field) =>
        Unset(owner, field) + (field.Gated ? " && !" + ShutCall(aggregate, field) : "");

    // The members of a create's request that track whether they were set.
    private static List<FormField> UnsaidOf(Operation operation) =>
        operation is { Factory: true, Synthesized: true, Account: false }
            ? operation.Parameters.Select(static p => HeldField(p)).OfType<FormField>().Where(static f => f.Unsaid).ToList()
            : [];

    // ` { __unset_Maker = !__row.__set_Maker }`: what a generated row type is told of the members nothing set.
    private static string RowUnset(FormRows rows)
    {
        var unsaid = rows.Members.Where(static m => m.Unsaid).Select(static m => UnsetName(m.Property) + " = " + Unset("__row", m)).ToList();
        return unsaid.Count == 0 ? "" : " { " + string.Join(", ", unsaid) + " }";
    }

    // How a generated row type ends: at its parameters, or with what it is told of the members nothing set — internal, so a
    // row the app makes itself writes every one of them.
    private static string RowFlags(IEnumerable<EntryValue> members)
    {
        var unsaid = members.Where(static m => m.Unsaid).Select(static m => "    internal bool " + UnsetName(m.Name) + " { get; init; }\n").ToList();
        return unsaid.Count == 0 ? ");" : ")\n{\n" + string.Concat(unsaid) + "}";
    }

    // `DryRunCreate(…, __unset_Note, …)`: the dry run a request's rules ask, which leaves what nothing set where it starts —
    // as the save of the request does. Only for a create that has such a member.
    private static void AppendToldDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation, string accessor)
    {
        var unsaid = UnsaidOf(operation);
        if (unsaid.Count == 0)
        {
            return;
        }

        var arguments = string.Concat(operation.Parameters.Select(static p => ", " + p.Name)) +
                        string.Concat(unsaid.Select(static f => ", " + UnsetName(f.Property) + ": " + UnsetName(f.Property)));
        s.Append("    internal static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(')
            .Append(string.Concat(operation.Parameters.Select(static p => p.Type + " " + p.Name + ", ")))
            .Append(string.Concat(unsaid.Select(static f => "bool " + UnsetName(f.Property) + ", ")))
            .Append(TokenFqn).AppendLine(" cancellationToken) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.TryBuild<").Append(aggregate.FullyQualifiedName).Append(">(() => ")
            .Append(operation.Call.Replace("{0}", OperationsClass(aggregate) + "." + accessor + "(null" + arguments + ")"))
            .Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }
}
