using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The entries over the generated CreateRequest and UpdateRequest. They take the request and nothing else — `Product.Create(new()
// { Name = "Tea" })`, `Product.Update(id, version, new() { … })` — and no overload lists its members as parameters: an optional
// parameter left out was null, and wrote null over what the member starts at or what is stored. Form.For hands them the request
// its fields are copied into.
public sealed partial class OperationGenerator
{
    // Whether the write is mapped from the generated request, which its entries then take: the Create and Update of the
    // `Create(CreateRequest r)` and `Update(UpdateRequest r)` openers, never the app's user's.
    private static bool TakesRequest(Operation operation) => operation is { Synthesized: true, Account: false };

    // The dry run of a write that takes its request lists its members, for the generated rules alone.
    private static string DryRunAccess(Operation operation) => TakesRequest(operation) ? "    internal static " : "    public static ";

    // `Product.Create(request, cancellationToken)`: the opener cancelled by the token it takes none of — and what Form.For's
    // delegate converts the method group to.
    private static void AppendCancelledCreate(StringBuilder s, OperatedAggregate aggregate, string opener, string request)
    {
        s.Append("    /// <summary>Runs the opener <c>").Append(aggregate.Name).Append('.').Append(opener)
            .AppendLine("(request)</c>, cancelled by <paramref name=\"cancellationToken\" />.</summary>");
        s.AppendLine("    /// <param name=\"request\">What the new one is made of.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the write; unset, the work it belongs to does.</param>");
        s.AppendLine("    /// <returns>The saved aggregate, its id and version set, once committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static async ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(opener).Append('(')
            .Append(request).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("    {");
        s.AppendLine("        using var __cancelled = global::Rask.Ambient.Enter(global::Rask.Ambient.Or(cancellationToken));");
        s.Append("        return await ").Append(aggregate.FullyQualifiedName).Append('.').Append(opener).AppendLine("(request).ConfigureAwait(false);");
        s.AppendLine("    }");
        s.AppendLine();
    }

    // `Product.Update(product, request)`: the aggregate in hand, by its id at the version it was read at.
    private static void AppendAggregateRequestEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var self = AggregateParameter(aggregate, null);
        self = string.Equals(self, "request", StringComparison.Ordinal) ? "__" + aggregate.Name : self;
        s.Append("        /// <summary>Runs <c>").Append(operation.Opener).Append("(request)</c> on the <c>").Append(aggregate.Name)
            .AppendLine("</c> given, by its id at the version it was read at; a save since is refused.</summary>");
        s.Append("        /// <param name=\"").Append(self.TrimStart('@')).AppendLine("\">The aggregate as it was read; it is not changed — the stored one is.</param>");
        s.AppendLine("        /// <param name=\"request\">What the update is given.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("        /// <returns>The saved aggregate, once committed.</returns>");
        s.Append("        [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("        public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(').Append(aggregate.FullyQualifiedName)
            .Append(' ').Append(self).Append(", ").Append(RequestName(aggregate, operation)).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken = default)");
        s.AppendLine("        {");
        s.Append("            global::System.ArgumentNullException.ThrowIfNull(").Append(self).AppendLine(");");
        s.Append("            return ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append('(').Append(self).Append(".Id, ")
            .Append(aggregate.Versioned ? self + ".Version, " : "").AppendLine("request, cancellationToken);");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // Whether the entry `X.Update(id, request)` is written beside `X.Update(id, x => …)`: a target-typed `new() { … }` converts
    // to the lambda's delegate as well as to the request, and only overloads of one class are told apart by their priority.
    private static bool IsModelEntry(Operation operation) =>
        !operation.Factory && string.Equals(operation.Name, UpdateName, StringComparison.Ordinal);

    // `__UpdateRequested`: what the entry beside the lambda's runs.
    private static string RequestedName(Operation operation) => "__" + operation.Name + "Requested";

    // `ProductModelExtensions`, the class of `X.Update(id, x => …)`, given `X.Update(id, request)` at a priority over it.
    private static void AppendModelEntries(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        if (requested.Find(static o => IsModelEntry(o) && !o.RequestOnly) is not { } update)
        {
            return;
        }

        s.AppendLine();
        s.Append(aggregate.Accessibility).Append(" static partial class ").Append(aggregate.Name).AppendLine(ModelInputGenerator.ExtensionsSuffix);
        s.AppendLine("{");
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        s.Append("        /// <summary>Runs <c>").Append(update.Name)
            .AppendLine("(…)</c> with what <paramref name=\"request\" /> holds: each member made into what the entry takes, every refusal under the member it names.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("        /// <param name=\"request\">What the entry is given.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine(update.ReturnsSelf
            ? "        /// <returns>The saved aggregate, once committed.</returns>"
            : "        /// <returns>A task that completes once the operation has committed.</returns>");
        s.Append("        [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.AppendLine("        [global::System.Runtime.CompilerServices.OverloadResolutionPriority(1)]");
        s.Append("        public static ").Append(EntryTask(aggregate, update)).Append(' ').Append(update.Name).Append('(').Append(aggregate.IdType).Append(" id, ")
            .Append(RequestName(aggregate, update)).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(aggregate.FullyQualifiedName).Append('.').Append(RequestedName(update)).AppendLine("(id, request, cancellationToken);");
        s.AppendLine("    }");
        s.AppendLine("}");
    }

    // The method group a form over the aggregate's create is made of: the opener's own name for the generated request.
    private static string? CreateEntry(OperatedAggregate aggregate, EditorShape editor) =>
        aggregate.Operations.FirstOrDefault(o => o.Factory && string.Equals(o.Name, editor.Create, StringComparison.Ordinal)) is { Opener: { } opener } create &&
        TakesRequest(create)
            ? opener
            : editor.Create;

    // ---- Form.For over the request ----

    // What the form's submit runs: its fields copied into the request, and the entry called with it. The entry makes the values
    // and refuses under the same member names the fields have.
    private static void AppendRequestSubmit(StringBuilder s, Operation operation) =>
        s.Append("                async (input, cancellationToken) => await operation(").Append(operation.Factory ? "" : "input.Id, ")
            .Append(operation.Name).AppendLine("Requested(input), cancellationToken),");

    // `CreateRequested(input)`: the form's fields as the request holds them, a member nothing set still unset.
    private static void AppendInputRequest(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var request = RequestName(aggregate, operation);
        var unsaid = UnsaidOf(operation).ConvertAll(static f => f.Property);
        var fields = operation.Parameters.Select(static p => HeldField(p)!).Select(f => f with { Unsaid = unsaid.Contains(f.Property) });
        var members = Copied(fields, "input", request, KeepsUnset(operation));
        if (!operation.Factory && aggregate.Versioned)
        {
            members = members.Prepend("Version = input.Version");
        }

        s.AppendLine();
        s.Append("    private static ").Append(request).Append(' ').Append(operation.Name).Append("Requested(").Append(InputName(aggregate, operation))
            .Append(" input) => new() { ").Append(string.Join(", ", members)).AppendLine(" };");
    }

    // Each field read off `owner` as an assignment of the request's member of its name, a group and a row as the request's own type.
    private static IEnumerable<string> Copied(IEnumerable<FormField> fields, string owner, string request, bool keeps)
    {
        foreach (var field in fields)
        {
            var held = owner + "." + field.Property;
            if (field.Group is { } group)
            {
                var given = "__" + owner.TrimStart('_') + "_" + field.Property;
                var members = Copied(group.Members, given, request, keeps: false);
                if (field.Unsaid)
                {
                    members = members.Append(Touched + " = " + given + "." + Touched);
                }

                yield return field.Property + " = " + held + " is { } " + given + " ? new " + request + "." + group.Model + " { " + string.Join(", ", members) + " } : new()";
            }
            else if (field.Rows is { } rows)
            {
                yield return field.Property + " = [.. global::System.Linq.Enumerable.Select(" + held + " ?? [], static __row => new " + request + "." + rows.Model +
                             " { " + string.Join(", ", Copied(rows.Members, "__row", request, keeps)) + " })]";
            }
            else
            {
                yield return (field.Lifted ? "__" : "") + field.Property + " = " + held;
            }

            // The form shows every member the update writes, so each is said; a file only once one is picked.
            if (keeps && !IsRowId(field) && !field.Unsaid && (field.Lifted || Unfilled(field)))
            {
                yield return SetName(field.Property) + " = " + (Unfilled(field) ? held + " is not null" : "true");
            }

            if (field.Unsaid)
            {
                yield return SetName(field.Property) + " = " + owner + "." + SetName(field.Property);
            }
        }
    }

    // The fields of the form's model that track whether they were set: the create's, on a model the update shares too.
    private static HashSet<string> UnsaidInputs(OperatedAggregate aggregate, Operation operation)
    {
        var create = operation.Factory || !SharesInput(aggregate, operation)
            ? operation
            : aggregate.Operations.FirstOrDefault(o => o.Factory && SharesInput(aggregate, o)) ?? operation;
        return new HashSet<string>(UnsaidOf(create).Select(static f => f.Property), StringComparer.Ordinal);
    }

    // `__unset_Note: !input.__set_Note, …, cancellationToken: `: what a create's dry run is told of the members nothing set.
    private static string ToldUnset(OperatedAggregate aggregate, Operation operation)
    {
        var unsaid = UnsaidOf(operation);
        return unsaid.Count == 0
            ? ""
            : string.Concat(unsaid.Select(f => UnsetName(f.Property) + ": " + Unset(aggregate, "input", f) + ", ")) + "cancellationToken: ";
    }
}
