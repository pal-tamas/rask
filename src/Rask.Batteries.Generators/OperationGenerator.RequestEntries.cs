using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The entries over the generated CreateRequest and UpdateRequest. They take the request and nothing else — `Product.Create(new()
// { Name = "Tea" })`, `Product.Update(id, version, new() { … })` — and no overload lists its members as parameters: an optional
// parameter left out was null, and wrote null over what the member starts at or what is stored.
public sealed partial class OperationGenerator
{
    // Whether the write is made from the generated request, which its entries then take: the Create and Update of the
    // `Create(CreateRequest r)` and `Update(UpdateRequest r)` openers, and the app's user's (OperationGenerator.Account.cs).
    private static bool TakesRequest(Operation operation) => operation.Synthesized;

    // The dry run of a write that takes its request lists its members, for the generated rules alone.
    private static string DryRunAccess(Operation operation) => TakesRequest(operation) ? "    internal static " : "    public static ";

    // `Product.Create(request, cancellationToken)`: the opener cancelled by the token it takes none of.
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

    // `__unset_Note: !input.__set_Note, …, cancellationToken: `: what a create's dry run is told of the members nothing set.
    private static string ToldUnset(OperatedAggregate aggregate, Operation operation)
    {
        var unsaid = UnsaidOf(operation);
        return unsaid.Count == 0
            ? ""
            : string.Concat(unsaid.Select(f => UnsetName(f.Property) + ": " + Unset(aggregate, "input", f) + ", ")) + "cancellationToken: ";
    }
}
