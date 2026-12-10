using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A list of children an aggregate changes through verbs of its own — `AddLine`, `ChangeLine`, `RemoveLine` over
// `HasMany<OrderLine> Lines` — is an editable list on the form of each of its other operations: `f.Lines`, a row per line
// as it is stored, each row's fields the add verb's parameters. On submit the rows are told apart from the lines as the
// form read them: a row with no id is the add verb, a row whose fields the change verb takes moved is the change verb,
// a line no row names any more is the remove verb, and a row nothing moved in calls nothing. Every call runs on the
// aggregate the operation's entry loads, after its own step and before its one save (GeneratedRowVerbs), and what a
// verb refuses is told under its row.
public sealed partial class OperationGenerator
{
    private const string RowVerbsFqn = "global::Rask.Data.GeneratedRowVerbs";

    /// <summary>The rows of one list a form writes through the aggregate's verbs.</summary>
    /// <param name="Field">The list as the form's field: <c>Lines</c>, a row per child, its <c>Id</c> among its members.</param>
    /// <param name="Spec">The record a row is made into, nested in the forms class: <c>LinesVerbRow</c>.</param>
    /// <param name="Declared">The record's members, declared: <c>global::Shop.Quantity Quantity</c>.</param>
    /// <param name="Add">The verb a new row calls.</param>
    /// <param name="Change">The verb a changed row calls, or null when the aggregate writes none.</param>
    /// <param name="Remove">The verb a row taken away calls, or null when the aggregate writes none.</param>
    /// <param name="Changed">The row's members the change verb takes: a row is changed when one of them moved.</param>
    /// <param name="Fixed">The row's members no verb changes: one moved on a stored row is refused under it.</param>
    private sealed record RowVerbs(
        FormField Field,
        string Spec,
        EquatableArray<string> Declared,
        VerbCall Add,
        VerbCall? Change,
        VerbCall? Remove,
        EquatableArray<string> Changed,
        EquatableArray<string> Fixed);

    /// <summary>One verb as a row calls it.</summary>
    /// <param name="Name">The verb: <c>AddLine</c>.</param>
    /// <param name="Arguments">What it is handed, read off the made row (<c>__r.Quantity</c>), the child's id (<c>__id</c>).</param>
    /// <param name="Awaited">Whether it returns a task to await.</param>
    private sealed record VerbCall(string Name, EquatableArray<string> Arguments, bool Awaited);

    /// <summary>A list of children with the verbs that write it, found by their names.</summary>
    private sealed record VerbList(
        IPropertySymbol Property, INamedTypeSymbol Child, IPropertySymbol Id, IMethodSymbol Add, IMethodSymbol? Change, IMethodSymbol? Remove);

    // Each operation that a form is made for gets the rows of every list the aggregate writes through verbs — except the
    // verbs themselves, a factory, an operation that takes a list of that name, and the update a create shares its model with.
    private static void AttachRowVerbs(INamedTypeSymbol aggregate, List<Operation> operations, EditorShape editor, Compilation compilation)
    {
        var lists = VerbListsOf(aggregate);
        if (lists.Count == 0)
        {
            return;
        }

        var verbs = new HashSet<string>(
            lists.SelectMany(static l => new[] { l.Add.Name, l.Change?.Name, l.Remove?.Name }).OfType<string>(), StringComparer.Ordinal);
        for (var i = 0; i < operations.Count; i++)
        {
            var operation = operations[i];
            if (operation.Factory || verbs.Contains(operation.Name) || operation.Parameters.Any(static p => p.Field is null) ||
                (editor.Shared && string.Equals(operation.Name, editor.Update, StringComparison.Ordinal)))
            {
                continue;
            }

            var rows = lists
                .Where(l => !operation.Parameters.Any(p => string.Equals(p.Field!.Property, l.Property.Name, StringComparison.Ordinal)))
                .Select(l => RowVerbsOf(l, aggregate, operation, compilation))
                .OfType<RowVerbs>()
                .ToList();
            if (rows.Count > 0)
            {
                operations[i] = operation with { Verbs = new EquatableArray<RowVerbs>(rows) };
            }
        }
    }

    // `HasMany<OrderLine> Lines` with `AddLine(…)` — and, if written, `ChangeLine(OrderLineId line, …)` and
    // `RemoveLine(OrderLineId line)` — on the aggregate: the verbs named for one of the list, the child's id first.
    private static List<VerbList> VerbListsOf(INamedTypeSymbol aggregate)
    {
        var lists = new List<VerbList>();
        foreach (var property in aggregate.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsStatic ||
                property.Type is not INamedTypeSymbol { Name: "HasMany", TypeArguments.Length: 1 } hasMany ||
                !string.Equals(hasMany.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal) ||
                hasMany.TypeArguments[0] is not INamedTypeSymbol child ||
                !AggregateShape.IsEntity(child) || AggregateShape.IsAggregate(child) ||
                PropertyNamed(child, "Id") is not { } id)
            {
                continue;
            }

            var one = FormListName.Singular(property.Name);
            if (string.Equals(one, property.Name, StringComparison.Ordinal) || VerbNamed(aggregate, "Add" + one) is not { } add)
            {
                continue;
            }

            var change = VerbNamed(aggregate, "Change" + one) is { Parameters.Length: >= 2 } changes && SameType(changes.Parameters[0].Type, id.Type)
                ? changes
                : null;
            var remove = VerbNamed(aggregate, "Remove" + one) is { Parameters.Length: 1 } removes && SameType(removes.Parameters[0].Type, id.Type)
                ? removes
                : null;
            lists.Add(new VerbList(property, child, id, add, change, remove));
        }

        return lists;
    }

    // The one operation of that name; overloads name no verb.
    private static IMethodSymbol? VerbNamed(INamedTypeSymbol aggregate, string name) =>
        aggregate.GetMembers(name).OfType<IMethodSymbol>().Where(m => IsOperation(m, aggregate)).ToList() is { Count: 1 } one ? one[0] : null;

    // An implied id is an error type to this generator: two are the same when they are named alike.
    private static bool SameType(ITypeSymbol left, ITypeSymbol right) =>
        string.Equals(Bare(left).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), Bare(right).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), StringComparison.Ordinal);

    // The rows of one list on one operation's form: the add verb's parameters, each filled off the child's member of its
    // name, and the child's id. Null where the verbs do not fit — a parameter the child holds nothing for, a value object of
    // several values, a change verb's value the add verb does not take — so the form is the one it was.
    private static RowVerbs? RowVerbsOf(VerbList list, INamedTypeSymbol aggregate, Operation operation, Compilation compilation)
    {
        var members = list.Add.Parameters
            .Select(p => new EntryValue(Capitalised(p.Name), p.Type,
                p.NullableAnnotation == NullableAnnotation.Annotated || p.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T, p, operation.Name))
            .ToList();
        if (members.Count == 0 || members.Exists(static m => string.Equals(m.Name, "Id", StringComparison.Ordinal)))
        {
            return null;
        }

        var idType = list.Id.Type.IsValueType
            ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(list.Id.Type)
            : list.Id.Type.WithNullableAnnotation(NullableAnnotation.Annotated);
        var all = members.Append(new EntryValue("Id", idType, true, list.Id, operation.Name)).ToList();
        var spec = list.Property.Name + "VerbRow";
        var value = new EntryValue(char.ToLowerInvariant(list.Property.Name[0]) + list.Property.Name.Substring(1), compilation.ObjectType, false, list.Property, operation.Name)
        {
            Rows = new GeneratedRows(spec, all),
        };
        var input = InputName(aggregate.Name, operation.Name);
        var field = RowsFieldOf(value, aggregate, input, RequestName(aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), operation.Name));
        if (field?.Rows is not { } rows || rows.Members.Any(static m => m.Group is not null || m.Fill is null))
        {
            return null;
        }

        var changed = new List<string>();
        foreach (var parameter in list.Change?.Parameters.Skip(1) ?? Enumerable.Empty<IParameterSymbol>())
        {
            if (members.Find(m => string.Equals(m.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)) is not { } taken ||
                !SameType(taken.Type, parameter.Type))
            {
                return null;
            }

            changed.Add(taken.Name);
        }

        var change = list.Change is { } changing
            ? new VerbCall(changing.Name, new EquatableArray<string>(changing.Parameters.Skip(1).Select(static p => "__r." + Capitalised(p.Name)).Prepend("__id").ToList()), Awaits(changing))
            : null;
        var remove = list.Remove is { } removing
            ? new VerbCall(removing.Name, new EquatableArray<string>(["__child.Id"]), Awaits(removing))
            : null;
        var held = members.Select(static m => m.Name).ToList();
        return new RowVerbs(
            field,
            spec,
            new EquatableArray<string>(all.Select(SpecMember).ToList()),
            new VerbCall(list.Add.Name, new EquatableArray<string>(held.ConvertAll(static m => "__r." + m)), Awaits(list.Add)),
            change,
            remove,
            new EquatableArray<string>(changed),
            new EquatableArray<string>(held.Where(m => !changed.Contains(m, StringComparer.Ordinal)).ToList()));
    }

    // `global::Shop.Quantity Quantity`; an implied id by its bare name, which the whole project reaches.
    private static string SpecMember(EntryValue member)
    {
        var bare = Bare(member.Type);
        if (!TypedIdShape.IsImplied(bare))
        {
            return member.Declared + " " + member.Name;
        }

        return bare.Name + (member.Optional ? "? " : " ") + member.Name;
    }

    private static bool Awaits(IMethodSymbol verb) =>
        !verb.ReturnsVoid &&
        verb.ReturnType.OriginalDefinition.ToDisplayString() is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask"
            or "System.Threading.Tasks.Task<TResult>" or "System.Threading.Tasks.ValueTask<TResult>";

    // The form's fields: one per parameter, then one per list it writes through verbs.
    private static IEnumerable<FormField> FormFieldsOf(Operation operation) =>
        operation.Parameters.Select(static p => p.Field!).Concat(operation.Verbs.Select(static v => v.Field));

    // `public sealed record LinesVerbRow(ProductId Product, Quantity Quantity, OrderLineId? Id);`: what a row is made into.
    private static void AppendVerbRowTypes(StringBuilder s, List<(Operation Operation, bool Marked)> formed)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var verbs in formed.SelectMany(static f => f.Operation.Verbs))
        {
            if (!written.Add(verbs.Spec))
            {
                continue;
            }

            s.AppendLine();
            s.Append("    /// <summary>One row of <c>").Append(verbs.Field.Property).Append("</c>, made: what <c>").Append(verbs.Add.Name)
                .AppendLine("</c> is handed, and the child's id — null for a row to add.</summary>");
            s.Append("    public sealed record ").Append(verbs.Spec).Append('(').Append(string.Join(", ", verbs.Declared)).AppendLine(");");
        }
    }

    // Each list's rows made, a refusal under its place (`Lines[1].Quantity`), and the verbs that write them.
    private static void AppendVerbRows(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (operation.Verbs.Count == 0)
        {
            return;
        }

        var input = InputName(aggregate, operation);
        foreach (var verbs in operation.Verbs)
        {
            AppendRowsMade(s, input, operation, verbs.Field, request: false);
        }

        AppendVerbsApply(s, aggregate, operation);
    }

    // The submit's read when the form writes lists through verbs: the parameters and every list's rows read together,
    // every refusal told at once, then the entry called with the verbs waiting for the aggregate it loads.
    private static void AppendVerbsRead(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("                    var __read = ").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).AppendLine(");");
        foreach (var verbs in operation.Verbs)
        {
            var property = verbs.Field.Property;
            s.Append("                    var __v_").Append(property).Append(" = ").Append(operation.Name).Append(property).Append("Made(input.").Append(property)
                .Append(", ").Append(SymbolDisplay.FormatLiteral(property, quote: true)).AppendLine(", failures);");
        }

        s.AppendLine("                    if (!__read || failures.Count > 0)");
        s.AppendLine("                    {");
        s.AppendLine("                        throw global::Rask.Data.GeneratedOperations.Refused(failures);");
        s.AppendLine("                    }");
        s.AppendLine();
        s.Append("                    using var __verbs = ").Append(RowVerbsFqn).Append(".Around<").Append(aggregate.FullyQualifiedName)
            .Append(">(input.Id!, (__aggregate, __token) => ").Append(operation.Name).Append("Verbs(__aggregate, input")
            .Append(string.Concat(operation.Verbs.Select(static v => ", __v_" + v.Field.Property))).AppendLine(", __token));");
    }

    // `ChangeShipToVerbs(aggregate, input, made…)`: each list's rows told apart from the children the entry loaded, each
    // verb called, and every refusal thrown at once — after the operation's own step, before its save.
    private static void AppendVerbsApply(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        s.AppendLine();
        s.Append("    private static async ").Append(TaskFqn).Append(' ').Append(operation.Name).Append("Verbs(").Append(aggregate.FullyQualifiedName)
            .Append(" __aggregate, ").Append(input).Append(" input");
        foreach (var verbs in operation.Verbs)
        {
            s.Append(", global::System.Collections.Generic.List<").Append(verbs.Spec).Append("> __v_").Append(verbs.Field.Property);
        }

        s.Append(", ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("    {");
        s.Append("        var failures = new ").Append(FailureListFqn).AppendLine("();");
        foreach (var verbs in operation.Verbs)
        {
            AppendListVerbs(s, input, verbs);
        }

        s.AppendLine("        if (failures.Count > 0)");
        s.AppendLine("        {");
        s.AppendLine("            throw global::Rask.Data.GeneratedOperations.Refused(failures);");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }

    private static void AppendListVerbs(StringBuilder s, string input, RowVerbs verbs)
    {
        var property = verbs.Field.Property;
        var made = "__v_" + property;
        var rows = verbs.Field.Rows!;
        s.AppendLine("        {");
        AppendRemovedVerbs(s, property, made, verbs);
        s.Append("            for (var __i = 0; __i < ").Append(made).AppendLine(".Count; __i++)");
        s.AppendLine("            {");
        s.Append("                var __r = ").Append(made).AppendLine("[__i];");
        s.Append("                var __at = ").Append(SymbolDisplay.FormatLiteral(property + "[", quote: true))
            .AppendLine(" + __i.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + \"]\";");
        s.AppendLine("                if (__r.Id is not { } __id)");
        s.AppendLine("                {");
        var first = "__at + " + SymbolDisplay.FormatLiteral("." + rows.Members[0].Property, quote: true);
        AppendVerbCall(s, "                    ", verbs.Add, first);
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();
        AppendStoredRow(s, input, verbs, first);
        s.AppendLine("            }");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // The rows' ids gathered, and each child no row names any more taken away through the remove verb.
    private static void AppendRemovedVerbs(StringBuilder s, string property, string made, RowVerbs verbs)
    {
        s.AppendLine("            var __named = new global::System.Collections.Generic.HashSet<object>();");
        s.Append("            foreach (var __r in ").Append(made).AppendLine(")");
        s.AppendLine("            {");
        s.AppendLine("                if (__r.Id is { } __id)");
        s.AppendLine("                {");
        s.AppendLine("                    __named.Add(__id);");
        s.AppendLine("                }");
        s.AppendLine("            }");
        s.AppendLine();

        // A child no row names any more was taken away: its row is gone from the form, so a refusal is the whole form's.
        s.Append("            foreach (var __child in global::System.Linq.Enumerable.ToList(__aggregate.").Append(property).AppendLine("))");
        s.AppendLine("            {");
        s.AppendLine("                if (__named.Contains(__child.Id))");
        s.AppendLine("                {");
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();
        if (verbs.Remove is { } remove)
        {
            AppendVerbCall(s, "                ", remove, "null");
        }
        else
        {
            s.Append("                failures.Add(").Append(RowVerbsFqn).AppendLine(".Kept());");
        }

        s.AppendLine("            }");
        s.AppendLine();
    }

    // A stored row: found among the children, a fixed member that moved refused, and the change verb called when one of
    // its members moved.
    private static void AppendStoredRow(StringBuilder s, string input, RowVerbs verbs, string first)
    {
        var property = verbs.Field.Property;
        var given = "input." + property;
        var held = "__" + property + "Child";
        var rows = verbs.Field.Rows!;
        var row = input + "." + rows.Model;
        s.Append("                var ").Append(held).Append(" = global::System.Linq.Enumerable.FirstOrDefault(__aggregate.").Append(property)
            .AppendLine(", __c => global::System.Object.Equals(__c.Id, __id));");
        s.Append("                if (").Append(held).AppendLine(" is null)");
        s.AppendLine("                {");
        s.Append("                    failures.Add(").Append(RowVerbsFqn).Append(".Gone(").Append(first).AppendLine("));");
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();

        // The row as the form read it, filled off the child as it is stored at the version the form read; its own fields
        // as the reader left them.
        var fills = rows.Members.Where(static m => !string.Equals(m.Property, "Id", StringComparison.Ordinal))
            .Select(static m => m.Property + " = " + m.Fill).ToList();
        s.Append("                var __was = new ").Append(row).Append(" { ").Append(string.Join(", ", fills)).AppendLine(" };");
        s.Append("                var __given = ").Append(given).AppendLine("[__i];");
        foreach (var member in verbs.Fixed)
        {
            s.Append("                if (!global::System.Object.Equals(__was.").Append(member).Append(", __given.").Append(member).AppendLine("))");
            s.AppendLine("                {");
            s.Append("                    failures.Add(").Append(RowVerbsFqn).Append(".Unchangeable(__at + ")
                .Append(SymbolDisplay.FormatLiteral("." + member, quote: true)).AppendLine("));");
            s.AppendLine("                }");
        }

        if (verbs.Change is { } change && verbs.Changed.Count > 0)
        {
            s.Append("                if (").Append(string.Join(" || ", verbs.Changed.Select(static m => "!global::System.Object.Equals(__was." + m + ", __given." + m + ")")))
                .AppendLine(")");
            s.AppendLine("                {");
            AppendVerbCall(s, "                    ", change, "__at + " + SymbolDisplay.FormatLiteral("." + verbs.Changed[0], quote: true));
            s.AppendLine("                }");
        }

    }

    // The verb's own rule asked, the verb called on the aggregate, and a Conflict it throws told under `at`.
    private static void AppendVerbCall(StringBuilder s, string indent, VerbCall verb, string at)
    {
        s.Append(indent).Append("await ").Append(RowVerbsFqn).Append(".Demand(__aggregate, ").Append(SymbolDisplay.FormatLiteral(verb.Name, quote: true))
            .AppendLine(", cancellationToken).ConfigureAwait(false);");
        s.Append(indent).AppendLine("try");
        s.Append(indent).AppendLine("{");
        s.Append(indent).Append("    ").Append(verb.Awaited ? "await " : "").Append("__aggregate.").Append(verb.Name).Append('(')
            .Append(string.Join(", ", verb.Arguments)).Append(')').Append(verb.Awaited ? ".ConfigureAwait(false)" : "").AppendLine(";");
        s.Append(indent).AppendLine("}");
        s.Append(indent).AppendLine("catch (global::Rask.Conflict __refused)");
        s.Append(indent).AppendLine("{");
        s.Append(indent).Append("    ").Append(RowVerbsFqn).Append(".Refuse(__refused, ").Append(at).AppendLine(", failures);");
        s.Append(indent).AppendLine("}");
    }
}
