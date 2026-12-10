using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A list of children an aggregate changes through verbs of its own — `AddLine`, `ChangeLine`, `RemoveLine` over
// `HasMany<OrderLine> Lines` — is a list of rows on the request of each of its other entries: `Order.ChangeShipToRequest`
// holds `Lines`, which `Of(id)` fills with a row per line as it is stored, each row's members the add verb's parameters
// and its `Id`. The page draws them by hand. `Order.ChangeShipTo(id, request)` tells the rows apart from the lines the
// aggregate holds: a line no row names any more, or a row marked removed, is the remove verb; then a row with no id is
// the add verb; then a row whose members the change verb takes moved is the change verb; a row nothing moved in calls
// nothing. Every call runs on the aggregate the entry loads, after its own step and before its one save
// (GeneratedRowVerbs), and what a verb refuses is told under its row (`Lines[1].Quantity`).
public sealed partial class OperationGenerator
{
    private const string RowVerbsFqn = "global::Rask.Data.GeneratedRowVerbs";

    internal static readonly DiagnosticDescriptor Rask328 = new(
        "RASK328",
        "A list's verbs do not fit the row convention, so no request holds the list as rows",
        "'{0}.{1}' does not fit the row convention, so no request holds the list as rows: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A HasMany<OrderLine> Lines written through verbs of its own is held as rows on the request of every "
                     + "other operation when the verbs are named for the list: AddLine(…), whose parameters are the row's "
                     + "fields, each one a member of the line holds; ChangeLine(OrderLineId line, …), the line's id first and "
                     + "then values AddLine takes; RemoveLine(OrderLineId line). A verb of one of those names that does not "
                     + "fit is reported, rather than the requests being left without the rows.",
        helpLinkUri: DiagnosticHelp.Link("RASK328"));

    /// <summary>The rows of one list a request writes through the aggregate's verbs.</summary>
    /// <param name="Field">The list as the request's member: <c>Lines</c>, a row per child, its <c>Id</c> among its members.</param>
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

    // Each operation that a request is made for gets the rows of every list the aggregate writes through verbs — except the
    // verbs themselves, a factory, an operation that takes a list of that name, and the update a create shares its model with.
    // A verb named for a list that does not fit the convention is RASK328, once per list.
    private static void AttachRowVerbs(
        INamedTypeSymbol aggregate, List<Operation> operations, EditorShape editor, Compilation compilation, List<OperationProblem> problems)
    {
        var lists = VerbListsOf(aggregate, problems);
        if (lists.Count == 0)
        {
            return;
        }

        var verbs = new HashSet<string>(
            lists.SelectMany(static l => new[] { l.Add.Name, l.Change?.Name, l.Remove?.Name }).OfType<string>(), StringComparer.Ordinal);
        var unfit = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < operations.Count; i++)
        {
            var operation = operations[i];
            if (operation.Factory || verbs.Contains(operation.Name) || operation.Parameters.Any(static p => p.Field is null) ||
                (editor.Shared && string.Equals(operation.Name, editor.Update, StringComparison.Ordinal)))
            {
                continue;
            }

            var rows = new List<RowVerbs>();
            foreach (var list in lists.Where(l => !operation.Parameters.Any(p => string.Equals(p.Field!.Property, l.Property.Name, StringComparison.Ordinal))))
            {
                if (RowVerbsOf(list, aggregate, operation, compilation, out var why) is { } fit)
                {
                    rows.Add(fit);
                }
                else if (why is not null && !unfit.ContainsKey(list.Property.Name))
                {
                    unfit[list.Property.Name] = why;
                    problems.Add(new OperationProblem(Rask328.Id, list.Add.Name, why, SymbolLocation.From(list.Add)));
                }
            }

            if (rows.Count > 0)
            {
                operations[i] = operation with { Verbs = new EquatableArray<RowVerbs>(rows) };
            }
        }
    }

    // `HasMany<OrderLine> Lines` with `AddLine(…)` — and, if written, `ChangeLine(OrderLineId line, …)` and
    // `RemoveLine(OrderLineId line)` — on the aggregate: the verbs named for one of the list, the child's id first. A verb
    // of one of those names that does not fit is RASK328.
    private static List<VerbList> VerbListsOf(INamedTypeSymbol aggregate, List<OperationProblem> problems)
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
            if (string.Equals(one, property.Name, StringComparison.Ordinal))
            {
                continue;
            }

            var idName = Bare(id.Type).Name;
            var adds = Verbs(aggregate, "Add" + one);
            var changes = Verbs(aggregate, "Change" + one);
            var removes = Verbs(aggregate, "Remove" + one);
            if (adds.Count == 0)
            {
                if ((changes.Count > 0 ? changes[0] : removes.Count > 0 ? removes[0] : null) is { } orphan)
                {
                    problems.Add(new OperationProblem(Rask328.Id, orphan.Name,
                        "there is no 'Add" + one + "(…)' to add a row with — write it, taking the row's values", SymbolLocation.From(orphan)));
                }

                continue;
            }

            if (adds.Count > 1)
            {
                problems.Add(new OperationProblem(Rask328.Id, adds[0].Name, "it is overloaded — a row verb is one method", SymbolLocation.From(adds[1])));
                continue;
            }

            var change = Fitting(changes, "Change" + one, problems, static (c, idType) => c.Parameters.Length >= 2 && SameType(c.Parameters[0].Type, idType), id.Type,
                "it takes the " + one.ToLowerInvariant() + "'s id (" + idName + ") first, then values 'Add" + one + "' takes");
            var remove = Fitting(removes, "Remove" + one, problems, static (r, idType) => r.Parameters.Length == 1 && SameType(r.Parameters[0].Type, idType), id.Type,
                "it takes the " + one.ToLowerInvariant() + "'s id (" + idName + ") alone");
            lists.Add(new VerbList(property, child, id, adds[0], change, remove));
        }

        return lists;
    }

    // The one verb of that name when it has the shape a row needs; else null, and RASK328 says why.
    private static IMethodSymbol? Fitting(
        List<IMethodSymbol> verbs, string name, List<OperationProblem> problems, Func<IMethodSymbol, ITypeSymbol, bool> fits, ITypeSymbol idType, string shape)
    {
        if (verbs.Count == 0)
        {
            return null;
        }

        if (verbs.Count > 1)
        {
            problems.Add(new OperationProblem(Rask328.Id, name, "it is overloaded — a row verb is one method", SymbolLocation.From(verbs[1])));
            return null;
        }

        if (!fits(verbs[0], idType))
        {
            problems.Add(new OperationProblem(Rask328.Id, name, shape, SymbolLocation.From(verbs[0])));
            return null;
        }

        return verbs[0];
    }

    // The operations of that name.
    private static List<IMethodSymbol> Verbs(INamedTypeSymbol aggregate, string name) =>
        aggregate.GetMembers(name).OfType<IMethodSymbol>().Where(m => IsOperation(m, aggregate)).ToList();

    // An implied id is an error type to this generator: two are the same when they are named alike.
    private static bool SameType(ITypeSymbol left, ITypeSymbol right) =>
        string.Equals(Bare(left).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), Bare(right).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), StringComparison.Ordinal);

    // The rows of one list on one operation's request: the add verb's parameters, each filled off the child's member of its
    // name, and the child's id. Null where the verbs do not fit — a parameter the child holds nothing for, a value object of
    // several values, a change verb's value the add verb does not take — and `why` says what, for RASK328.
    private static RowVerbs? RowVerbsOf(VerbList list, INamedTypeSymbol aggregate, Operation operation, Compilation compilation, out string? why)
    {
        var members = list.Add.Parameters
            .Select(p => new EntryValue(Capitalised(p.Name), p.Type,
                p.NullableAnnotation == NullableAnnotation.Annotated || p.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T, p, operation.Name))
            .ToList();
        why = members.Count == 0
            ? "'" + list.Add.Name + "' takes nothing, and its parameters are the row's fields"
            : members.Find(static m => m.Name is "Id" or "IsRemoved") is { } kept
                ? "its parameter '" + Lowered(kept.Name) + "' takes a name the row keeps for itself (Id, IsRemoved)"
                : null;
        if (why is not null)
        {
            return null;
        }

        var idType = list.Id.Type.IsValueType
            ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(list.Id.Type)
            : list.Id.Type.WithNullableAnnotation(NullableAnnotation.Annotated);
        var all = members.Append(new EntryValue("Id", idType, true, list.Id, operation.Name)).ToList();
        var spec = list.Property.Name + "VerbRow";
        var value = new EntryValue(Lowered(list.Property.Name), compilation.ObjectType, false, list.Property, operation.Name)
        {
            Rows = new GeneratedRows(spec, all),
        };
        var input = InputName(aggregate.Name, operation.Name);
        var field = RowsFieldOf(value, aggregate, input, RequestName(aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), operation.Name));
        why = WhyNoRow(list, field);
        if (why is not null)
        {
            return null;
        }

        // Held as the rows' own list, whose Add() appends a blank row and whose removal of a stored row marks it removed,
        // read with Of into it as they are, which is no change of the reader's.
        var rowList = field!.Rows!.Model + "s";
        field = field with
        {
            PropertyType = rowList,
            RequestFill = "new " + RequestName(aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), operation.Name) + "." + rowList + "(" + field.RequestFill + ")",
        };

        var changed = ChangedOf(list, members, out why);
        if (changed is null)
        {
            return null;
        }

        var held = members.Select(static m => m.Name).ToList();
        return new RowVerbs(
            field!,
            spec,
            new EquatableArray<string>(all.Select(SpecMember).ToList()),
            new VerbCall(list.Add.Name, new EquatableArray<string>(held.ConvertAll(static m => "__r." + m)), Awaits(list.Add)),
            list.Change is { } changing
                ? new VerbCall(changing.Name, new EquatableArray<string>(changing.Parameters.Skip(1).Select(static p => "__r." + Capitalised(p.Name)).Prepend("__id").ToList()), Awaits(changing))
                : null,
            list.Remove is { } removing ? new VerbCall(removing.Name, new EquatableArray<string>(["__child.Id"]), Awaits(removing)) : null,
            new EquatableArray<string>(changed),
            new EquatableArray<string>(held.Where(m => !changed.Contains(m, StringComparer.Ordinal)).ToList()));
    }

    // What keeps the add verb's parameters from a row of fields filled off the child, or null when nothing does.
    private static string? WhyNoRow(VerbList list, FormField? field)
    {
        if (field?.Rows is not { } rows)
        {
            return "one of its parameters is no value, value object of one value or id a row's field holds";
        }

        if (rows.Members.FirstOrDefault(static m => m.Group is not null) is { } group)
        {
            return "its parameter '" + Lowered(group.Property) + "' is a value object of several values, which a row's field does not hold";
        }

        return rows.Members.FirstOrDefault(static m => m.Fill is null) is { } unheld
            ? "its parameter '" + Lowered(unheld.Property) + "' names nothing " + list.Child.Name + " holds, and a row is filled from the "
              + list.Child.Name + "'s member of the parameter's name"
            : null;
    }

    // The add verb's values the change verb takes, by name and type; null when it takes one the add verb does not.
    private static List<string>? ChangedOf(VerbList list, List<EntryValue> members, out string? why)
    {
        why = null;
        var changed = new List<string>();
        foreach (var parameter in list.Change?.Parameters.Skip(1) ?? Enumerable.Empty<IParameterSymbol>())
        {
            if (members.Find(m => string.Equals(m.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)) is not { } taken ||
                !SameType(taken.Type, parameter.Type))
            {
                why = "'" + list.Change!.Name + "' takes '" + parameter.Name + "' (" + parameter.Type.ToDisplayString() + "), which '" + list.Add.Name
                      + "' does not take — a change verb takes values the add verb takes";
                return null;
            }

            changed.Add(taken.Name);
        }

        return changed;
    }

    private static string Lowered(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);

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

    // An entry's fields: one per parameter, then one per list its request writes through verbs.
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

        var input = RequestName(aggregate, operation);
        foreach (var verbs in operation.Verbs)
        {
            AppendRowsMade(s, input, operation, verbs.Field, request: true, removable: true);
        }

        AppendVerbsApply(s, aggregate, operation);
    }

    // `ChangeShipToVerbs(aggregate, input, made…)`: each list's rows told apart from the children the entry loaded, each
    // verb called, and every refusal thrown at once — after the operation's own step, before its save.
    private static void AppendVerbsApply(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = RequestName(aggregate, operation);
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

    // Removes first — rows taken out of the list, then rows marked removed — then every add, then every change, so a
    // rule the aggregate keeps over its children (a product once per order) sees a row re-picked as its old one gone.
    private static void AppendListVerbs(StringBuilder s, string input, RowVerbs verbs)
    {
        var property = verbs.Field.Property;
        var made = "__v_" + property;
        var rows = verbs.Field.Rows!;
        var first = "__at + " + SymbolDisplay.FormatLiteral("." + rows.Members[0].Property, quote: true);
        s.AppendLine("        {");
        AppendRemovedVerbs(s, property, made, verbs);
        AppendMarkedRemovals(s, property, made, verbs, first);
        AppendRowLoop(s, property, made, "__r.Id is not null");
        AppendVerbCall(s, "                ", verbs.Add, first);
        s.AppendLine("            }");
        s.AppendLine();
        AppendRowLoop(s, property, made, "__r.Id is not { } __id");
        AppendStoredRow(s, input, verbs, first);
        s.AppendLine("            }");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // `for (…) { if (row is marked removed || skip) continue; var __r = …; var __at = …;`: the body is the caller's.
    private static void AppendRowLoop(StringBuilder s, string property, string made, string skip)
    {
        s.Append("            for (var __i = 0; __i < ").Append(made).AppendLine(".Count; __i++)");
        s.AppendLine("            {");
        s.Append("                var __r = ").Append(made).AppendLine("[__i];");
        s.Append("                if (input.").Append(property).Append("[__i].IsRemoved || ").Append(skip).AppendLine(")");
        s.AppendLine("                {");
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();
        AppendAt(s, property);
    }

    // What a row of a list written through verbs holds beside its fields: whether it is marked removed, and which of its
    // fields are fixed — every one while it is marked removed, and on a saved row those no change verb takes — which a
    // control bound to one reads itself (IFixedFields), so it is drawn read-only with nothing written at the call site.
    private static void AppendVerbRowMembers(StringBuilder s, string model, RowVerbs verbs)
    {
        var remove = verbs.Remove?.Name ?? "nothing";
        s.Append("        /// <summary>Whether the row is marked removed: still in the list and drawn, its fields fixed, and taken away through <c>").Append(remove)
            .AppendLine("</c> on save; a new row marked removed is dropped.</summary>");
        s.AppendLine("        public bool IsRemoved { get; set; }");
        s.AppendLine();
        s.AppendLine("        /// <summary>Marks the row removed: it stays in the list, for the page to draw struck through, until <see cref=\"Undo\" />.</summary>");
        s.AppendLine("        public void Remove() => (IsRemoved, __Touched) = (true, true);");
        s.AppendLine();
        s.AppendLine("        /// <summary>Takes back <see cref=\"Remove\" />: the row is kept again.</summary>");
        s.AppendLine("        public void Undo() => (IsRemoved, __Touched) = (false, true);");
        s.AppendLine();
        s.AppendLine("        // Whether Remove or Undo was asked: the reader's work, which a re-read of the form's query keeps.");
        s.AppendLine("        internal bool __Touched;");
        s.AppendLine();
        s.AppendLine("        /// <summary>Whether a field is fixed now: <c>row.IsFixed(r => r.Product)</c>.</summary>");
        s.AppendLine("        /// <param name=\"member\">The field: <c>r => r.Product</c>.</param>");
        s.AppendLine("        /// <typeparam name=\"TValue\">The field's type.</typeparam>");
        s.AppendLine("        /// <returns>True when the field is shown but not changed.</returns>");
        s.Append("        public bool IsFixed<TValue>(global::System.Linq.Expressions.Expression<global::System.Func<").Append(model)
            .AppendLine(", TValue>> member) =>");
        s.AppendLine("            IsFixed(member?.Body is global::System.Linq.Expressions.MemberExpression { Member.Name: var name }");
        s.AppendLine("                ? name");
        s.AppendLine("                : throw new global::System.ArgumentException(\"Name one field of the row: row.IsFixed(r => r.Product).\", nameof(member)));");
        s.AppendLine();
        s.AppendLine("        // What the row is told apart by while it is drawn: its own, for as long as it is held, so `Div.Key(row)` keeps");
        s.AppendLine("        // a row's controls with the row as the rows before it are removed or added.");
        s.AppendLine("        private readonly string __key = global::System.Guid.NewGuid().ToString(\"N\");");
        s.AppendLine();
        s.AppendLine("        /// <summary>The row's own key while it is held: what <c>Div.Key(row)</c> draws it under.</summary>");
        s.AppendLine("        /// <returns>The key.</returns>");
        s.AppendLine("        public override string ToString() => __key;");
        s.AppendLine();
        s.AppendLine("        /// <inheritdoc />");
        s.Append("        public bool IsFixed(string member) => IsRemoved");
        if (verbs.Fixed.Count > 0)
        {
            s.Append(" || (Id is not null && member is ").Append(string.Join(" or ", verbs.Fixed.Select(static m => SymbolDisplay.FormatLiteral(m, quote: true)))).Append(')');
        }

        s.AppendLine(";");
        s.AppendLine();
    }

    // The list of a request's rows written through verbs: a List of them, and `Add()`, which appends a blank one.
    private static void AppendVerbRowList(StringBuilder s, string model, string property)
    {
        var rows = model + "s";
        s.Append("        /// <summary>The rows of <c>").Append(property).AppendLine("</c>: one per child as it is stored, in order, and those added since.</summary>");
        s.AppendLine("        /// <remarks>");
        s.AppendLine("        ///     Taking a stored row out — <c>Remove(row)</c>, <c>RemoveAt</c>, <c>Clear()</c>, a row set over it — marks it removed and keeps");
        s.AppendLine("        ///     it, as <c>row.Remove()</c> does, so the save removes its child and the page can still draw it; a new row is dropped outright.");
        s.AppendLine("        /// </remarks>");
        s.Append("        public sealed class ").Append(rows).Append(" : global::System.Collections.ObjectModel.Collection<").Append(model).AppendLine(">");
        s.AppendLine("        {");
        s.AppendLine("            /// <summary>No rows.</summary>");
        s.Append("            public ").Append(rows).AppendLine("()");
        s.AppendLine("            {");
        s.AppendLine("            }");
        s.AppendLine();
        s.AppendLine("            // The rows as they were read: held as they are, so reading them is no change of the reader's.");
        s.Append("            internal ").Append(rows).Append("(global::System.Collections.Generic.IList<").Append(model).AppendLine("> read)");
        s.AppendLine("                : base(read)");
        s.AppendLine("            {");
        s.AppendLine("            }");
        s.AppendLine();
        s.AppendLine("            /// <summary>Appends a blank row, for a new child: <c>OnClick(r." + property + ".Add)</c>.</summary>");
        s.Append("            public void Add() => Add(new ").Append(model).AppendLine("());");
        s.AppendLine();
        s.AppendLine("            // Whether a row was added, taken out, set over, or marked removed or brought back, since the rows were read.");
        s.AppendLine("            internal bool __Touched => __Changed || global::System.Linq.Enumerable.Any(this, static r => r.__Touched);");
        s.AppendLine();
        s.AppendLine("            private bool __Changed;");
        s.AppendLine();
        s.AppendLine("            /// <inheritdoc />");
        s.Append("            protected override void InsertItem(int index, ").Append(model).AppendLine(" item)");
        s.AppendLine("            {");
        s.AppendLine("                __Changed = true;");
        s.AppendLine("                base.InsertItem(index, item);");
        s.AppendLine("            }");
        s.AppendLine();
        s.AppendLine("            /// <inheritdoc />");
        s.AppendLine("            protected override void RemoveItem(int index)");
        s.AppendLine("            {");
        s.AppendLine("                __Changed = true;");
        s.AppendLine("                if (this[index].Id is not null)");
        s.AppendLine("                {");
        s.AppendLine("                    this[index].Remove();");
        s.AppendLine("                    return;");
        s.AppendLine("                }");
        s.AppendLine();
        s.AppendLine("                base.RemoveItem(index);");
        s.AppendLine("            }");
        s.AppendLine();
        s.AppendLine("            /// <inheritdoc />");
        s.Append("            protected override void SetItem(int index, ").Append(model).AppendLine(" item)");
        s.AppendLine("            {");
        s.AppendLine("                __Changed = true;");
        s.AppendLine("                var held = this[index];");
        s.AppendLine("                if (held.Id is null || ReferenceEquals(held, item))");
        s.AppendLine("                {");
        s.AppendLine("                    base.SetItem(index, item);");
        s.AppendLine("                    return;");
        s.AppendLine("                }");
        s.AppendLine();
        s.AppendLine("                // A stored row set over stays, marked removed, and the row set comes after it.");
        s.AppendLine("                held.Remove();");
        s.AppendLine("                base.InsertItem(index + 1, item);");
        s.AppendLine("            }");
        s.AppendLine();
        s.AppendLine("            /// <inheritdoc />");
        s.AppendLine("            protected override void ClearItems()");
        s.AppendLine("            {");
        s.AppendLine("                __Changed = true;");
        s.AppendLine("                for (var i = Count - 1; i >= 0; i--)");
        s.AppendLine("                {");
        s.AppendLine("                    RemoveItem(i);");
        s.AppendLine("                }");
        s.AppendLine("            }");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // `var __at = "Lines[" + __i + "]";`: the row's place, which its refusals are told under.
    private static void AppendAt(StringBuilder s, string property) =>
        s.Append("                var __at = ").Append(SymbolDisplay.FormatLiteral(property + "[", quote: true))
            .AppendLine(" + __i.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + \"]\";");

    // Each stored row marked removed — still drawn, struck through — taken away through the remove verb, its refusal under
    // the row; a new row marked removed is dropped, as nothing of it was stored.
    private static void AppendMarkedRemovals(StringBuilder s, string property, string made, RowVerbs verbs, string first)
    {
        s.Append("            for (var __i = 0; __i < ").Append(made).AppendLine(".Count; __i++)");
        s.AppendLine("            {");
        s.Append("                if (!input.").Append(property).Append("[__i].IsRemoved || ").Append(made).AppendLine("[__i].Id is not { } __id)");
        s.AppendLine("                {");
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();
        AppendAt(s, property);
        s.Append("                var __child = global::System.Linq.Enumerable.FirstOrDefault(__aggregate.").Append(property)
            .AppendLine(", __c => global::System.Object.Equals(__c.Id, __id));");
        s.AppendLine("                if (__child is null)");
        s.AppendLine("                {");
        s.Append("                    failures.Add(").Append(RowVerbsFqn).Append(".Gone(").Append(first).AppendLine("));");
        s.AppendLine("                    continue;");
        s.AppendLine("                }");
        s.AppendLine();
        if (verbs.Remove is { } remove)
        {
            AppendVerbCall(s, "                ", remove, first);
        }
        else
        {
            s.Append("                failures.Add(").Append(RowVerbsFqn).Append(".Kept(").Append(first).AppendLine("));");
        }

        s.AppendLine("            }");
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

        // A child no row names any more was taken away — the list set over whole, as taking a stored row out of it marks
        // the row removed instead: its row is gone, so a refusal is the whole request's.
        // Only a request read with Of holds every child as it was read; one made by hand names only the rows it holds.
        s.Append("            foreach (var __child in input.__Read ? global::System.Linq.Enumerable.ToList(__aggregate.").Append(property)
            .Append(") : []").AppendLine(")");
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
            s.Append("                failures.Add(").Append(RowVerbsFqn).AppendLine(".Kept(null));");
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

        // The row as it was read, filled off the child as it is stored at the version the request was read at; its own fields
        // as the reader left them.
        var fills = RequestAssignments(rows.Members.Where(static m => !string.Equals(m.Property, "Id", StringComparison.Ordinal))).ToList();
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
