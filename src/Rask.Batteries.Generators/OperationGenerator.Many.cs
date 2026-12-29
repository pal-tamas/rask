using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The many form of a create — `Product.Create(IEnumerable<ProductDraft>)` beside the opener `Product.Create(ProductDraft)`,
// Rails' `create([…])`: the opener run for each row and all of them saved at once (GeneratedDrafts.OpenMany). Each create
// that is made of ONE value holding a draft has it: an opener of a draft of the app's own, every opener of the generated
// CreateRequest, and the entry over the request generated for a hand-built opener's parameters.
public sealed partial class OperationGenerator
{
    /// <summary>What decides which creates of an aggregate take many rows.</summary>
    /// <param name="RequestOpeners">The names of the public openers that take the generated <c>CreateRequest</c>.</param>
    /// <param name="Own">
    ///     What the aggregate's own static methods take a list of, as <c>Create:global::Shop.Line</c>: nothing is generated
    ///     beside them.
    /// </param>
    private sealed record ManyShape(EquatableArray<string> RequestOpeners, EquatableArray<string> Own);

    // The row type the opener's many form takes, or null when it has none: its one draft, any further parameter optional.
    private static string? RowOf(IMethodSymbol method, OpenerSet openers)
    {
        if (openers.CreateOf(method) is not { } opener || method.Parameters.Length == 0 ||
            !method.Parameters.Skip(1).All(static p => p.HasExplicitDefaultValue))
        {
            return null;
        }

        var type = method.Parameters[0].Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        var drafted = opener is { Kind: OpenerKind.Draft, Draft: { } draft } && SymbolEqualityComparer.Default.Equals(draft, type);
        return (drafted && type.TypeKind is TypeKind.Class or TypeKind.Struct && RowsIn(type) is null) || HoldsDraft(type)
            ? type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            : null;
    }

    // Whether a build's parameter is a draft of the app's own — a record or class of several values — and no value itself: a
    // name, a price, an id, another aggregate or a list is what ONE aggregate is made of.
    private static bool HoldsDraft(ITypeSymbol type) =>
        type is INamedTypeSymbol named &&
        AggregateShape.IsValueObjectType(named) &&
        !AggregateShape.HoldsOneValue(named) &&
        AggregateShape.ValueBaseOf(named) is null &&
        named.ContainingNamespace?.ToDisplayString() is not ("Rask" or "Rask.Values");

    // The names of the public openers of the generated CreateRequest, whose requests are the same.
    private static EquatableArray<string> RequestOpenersOf(OpenerSet openers) =>
        new(openers.Creates
            .Where(o => o.DefaultRequest && openers.CreateOf(o.Method) is { } first && ReferenceEquals(first, o) &&
                        o.Method.Parameters.Length > 0 && o.Method.Parameters.Skip(1).All(static p => p.HasExplicitDefaultValue) &&
                        OpenerShape.IsDefaultRequest(o.Method.Parameters[0].Type, o.Method.ContainingType, OpenerShape.CreateRequest))
            .Select(static o => o.Method.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList());

    // What the aggregate's own static methods take a list of: `Create(List<Line> lines)` — one invoice of its lines, or the
    // app's own many — is what a list of lines means there, so no other meaning is generated beside it.
    private static EquatableArray<string> OwnManyOf(INamedTypeSymbol symbol) =>
        new(symbol.GetMembers().OfType<IMethodSymbol>()
            .Where(static m => m is { IsStatic: true, MethodKind: MethodKind.Ordinary, Parameters.Length: > 0 })
            .Select(static m => (m.Name, Element: RowsIn(m.Parameters[0].Type)))
            .Where(static m => m.Element is not null)
            .Select(static m => RowKey(m.Name, m.Element!.TypeKind == TypeKind.Error
                ? m.Element.Name
                : m.Element.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
            .Distinct(StringComparer.Ordinal)
            .ToList());

    // What a collection holds — `T` of `T[]`, `IEnumerable<T>` and whatever implements it — or null for no collection, a text among them.
    private static ITypeSymbol? RowsIn(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        { SpecialType: SpecialType.System_String } => null,
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } rows => rows.TypeArguments[0],
        _ => type.AllInterfaces.FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0],
    };

    // `Fueling.MoveTo(ids, tank)`: the step run on each, all of them saved in one transaction or none (GeneratedOperations.RunMany).
    private static void AppendManySteps(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        // The aggregate's own static method over a list of its ids is what a list of them means there.
        if (aggregate.Many.Own.Contains(RowKey(operation.Name, aggregate.IdType), StringComparer.Ordinal))
        {
            return;
        }

        var arguments = string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");
        s.Append("    /// <summary>Runs <c>").Append(operation.Name)
            .AppendLine("(…)</c> on each aggregate whose id is given, as one write: every one of them, or none.</summary>");
        s.AppendLine("    /// <param name=\"ids\">The ids; one given twice is run once, and with none nothing happens.</param>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine(operation.ReturnsSelf
            ? "    /// <returns>The saved aggregates, in the order of the ids, once committed.</returns>"
            : "    /// <returns>A task that completes once all of them have committed.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Data.RowsRefused{TRow}\">Some were refused, so none was saved: which, and why each.</exception>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(operation.ReturnsSelf
                ? TaskFqn + "<global::System.Collections.Generic.IReadOnlyList<" + aggregate.FullyQualifiedName + ">>"
                : TaskFqn)
            .Append(' ').Append(operation.Name).Append("(global::System.Collections.Generic.IEnumerable<").Append(aggregate.IdType).Append("> ids, ");
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.RunMany<").Append(aggregate.FullyQualifiedName).Append(", ").Append(aggregate.IdType)
            .Append(operation.ReturnsSelf ? ", " + aggregate.FullyQualifiedName : "").Append(">(\"").Append(operation.Name).Append("\", ")
            .Append(RuleReference(aggregate, operation.Rule));
        AppendRunOptions(s, aggregate, operation, always: true);
        s.Append(", ids, ").Append(Self).Append(" => ").Append(call).Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // `Supply.Delete(ids)`, `Lorry.Archive(ids)`, `Lorry.Restore(ids)`: the aggregate's own method on each, all of them saved in
    // one transaction or none.
    private static void AppendManyVerb(StringBuilder s, OperatedAggregate aggregate, string name, string does, string run, WriteRule? rule)
    {
        if (aggregate.Many.Own.Contains(RowKey(name, aggregate.IdType), StringComparer.Ordinal))
        {
            return;
        }

        s.Append("    /// <summary>").Append(does).Append(" each <c>").Append(aggregate.Name)
            .AppendLine("</c> whose id is given, as one write: every one of them, or none.</summary>");
        s.AppendLine("    /// <param name=\"ids\">The ids; one given twice counts once, and none writes nothing.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the write.</param>");
        s.AppendLine("    /// <returns>A task that completes once all of them have committed.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Data.RowsRefused{TRow}\">Some were refused, so none was written: which, and why each.</exception>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(name).Append("(global::System.Collections.Generic.IEnumerable<")
            .Append(aggregate.IdType).AppendLine("> ids, global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.").Append(run).Append('<').Append(aggregate.FullyQualifiedName).Append(", ")
            .Append(aggregate.IdType).Append(">(\"").Append(name).Append("\", ").Append(RuleReference(aggregate, rule)).Append(", ids, static ")
            .Append(Self).Append(" => ").Append(Self).Append('.').Append(name).AppendLine("(), cancellationToken);");
        s.AppendLine();
    }

    private static string RowKey(string name, string row) => name + ":" + row;

    // `Product.Create(rows)`: the opener of its name run for each row, and all of them saved in one save.
    private static void AppendMany(StringBuilder s, string indent, OperatedAggregate aggregate, string name, string row)
    {
        // A generated request is still missing where the app's own method names it, so it is known there by its name alone.
        if (aggregate.Many.Own.Contains(RowKey(name, row), StringComparer.Ordinal) ||
            aggregate.Many.Own.Contains(RowKey(name, row.Substring(row.LastIndexOf('.') + 1)), StringComparer.Ordinal))
        {
            return;
        }

        var made = TaskFqn + "<global::System.Collections.Generic.IReadOnlyList<" + aggregate.FullyQualifiedName + ">>";
        s.Append(indent).Append("/// <summary>Creates a <c>").Append(aggregate.Name).Append("</c> of each row through <c>").Append(name)
            .AppendLine("(row)</c>, and saves them all in one save and one transaction: every row, or none.</summary>");
        s.Append(indent).AppendLine("/// <param name=\"rows\">What each is made of; none saves nothing.</param>");
        s.Append(indent).AppendLine("/// <param name=\"cancellationToken\">Cancels the write.</param>");
        s.Append(indent).AppendLine("/// <returns>The saved aggregates, in the order of the rows, once committed.</returns>");
        s.Append(indent).Append("/// <exception cref=\"global::Rask.Data.RowsRefused{TRow}\">A row was refused, so none was saved: which, and why.</exception>").AppendLine();
        s.Append(indent).Append("[global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        // Below the one row's: a target-typed `new() { … }` converts to a list's interface as well as to the request beside it.
        s.Append(indent).AppendLine("[global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]");
        s.Append(indent).Append("public static ").Append(made).Append(' ').Append(name).Append("(global::System.Collections.Generic.IEnumerable<").Append(row)
            .Append("> rows, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append(indent).Append("    global::Rask.Data.GeneratedDrafts.OpenMany<").Append(aggregate.FullyQualifiedName).Append(", ").Append(row).Append(">(\"")
            .Append(name).Append("\", rows, static __row => ").Append(aggregate.FullyQualifiedName).Append('.').Append(name)
            .AppendLine("(__row), cancellationToken);");
        s.AppendLine();
    }
}
