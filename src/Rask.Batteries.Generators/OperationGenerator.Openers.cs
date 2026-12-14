using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators;

// The entries beside a public opener. The opener IS the entry — `Product.Create(request)` runs it, and Form.For binds to
// it — so nothing of its name is generated over it; what is generated is what reaches it from elsewhere: the flattened
// `Product.Create(name, price)` that builds the CreateRequest and calls the opener, `Product.Update(id, version, …)` over
// the update opener, the token-taking overload a form's delegate converts to, the dry run a form's rules ask, and the
// start-up declaration of the draft mappings the base Create and Update run (GeneratedDrafts).
public sealed partial class OperationGenerator
{
    private const string CompletedTask = TaskFqn + ".CompletedTask";

    // Whether the operation's request (`Product.CreateRequest`) is generated: a partial aggregate with forms, a field for
    // every parameter, the first operation of its name, and the name free — as Requested picks them.
    private static bool RequestReady(OperatedAggregate aggregate, Operation operation) =>
        aggregate.Forms && aggregate.Partial && !operation.Account &&
        !aggregate.TakenNames.Contains(operation.Name + "Request", StringComparer.Ordinal) &&
        operation.Parameters.All(static p => p.Field is not null) &&
        aggregate.Operations.First(o => string.Equals(o.Name, operation.Name, StringComparison.Ordinal)).Equals(operation);

    // The synthesized Update's run on the loaded aggregate: the values written, then the opener called with the request
    // filled from what it now holds — so an opener that checks or records something runs on every path, and its mapping
    // writes the same values again. Without a request the values are written alone.
    private static OperatedAggregate WithOpenerCalls(OperatedAggregate aggregate)
    {
        var operations = aggregate.Operations.ToList();
        var index = operations.FindIndex(static o => o is { Synthesized: true, Factory: false, Account: false, Opener: not null });
        if (index < 0)
        {
            return aggregate;
        }

        var update = operations[index];
        var arguments = string.Join(", ", update.Parameters.Select(static p => p.Name));
        var written = "aggregate." + DefaultUpdateMethod + "(" + arguments + ");";
        var call = RequestReady(aggregate, update)
            ? "{ var aggregate = " + Self + "; " + written + " aggregate." + update.Opener + "(new " + RequestName(aggregate, update) +
              "() { " + string.Join(", ", RequestAssignments(update.Parameters.Select(static p => p.Field!))) + " }); return " + CompletedTask + "; }"
            : "{ var aggregate = " + Self + "; " + written + " return " + CompletedTask + "; }";
        operations[index] = update with { Call = call };
        return aggregate with { Operations = new EquatableArray<Operation>(operations) };
    }

    // `Product.Create(name, price)`: the new aggregate built from the values, the CreateRequest filled from it, and the
    // opener called with that — its `before` and its roles run as for a request from a form.
    private static void AppendRequestedCreate(StringBuilder s, OperatedAggregate aggregate, Operation operation, string accessor)
    {
        var arguments = string.Concat(operation.Parameters.Select(static p => ", " + p.Name));
        s.Append("    /// <summary>Creates a <c>").Append(aggregate.Name).Append("</c> through its opener <c>").Append(operation.Opener)
            .AppendLine("(CreateRequest)</c>, the request made of the values given.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("    /// <returns>The saved aggregate, its id and version set, once committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(operation.Name).Append('(');
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default)");
        s.AppendLine("    {");
        s.Append("        var aggregate = ").Append(OperationsClass(aggregate)).Append('.').Append(accessor).Append("(null").Append(arguments).AppendLine(");");
        s.Append("        return ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Opener).Append("(new ")
            .Append(RequestName(aggregate, operation)).Append("() { ")
            .Append(string.Join(", ", RequestAssignments(operation.Parameters.Select(static p => p.Field!)))).AppendLine(" });");
        s.AppendLine("    }");
        s.AppendLine();
    }

    // `Product.Create(title, urgent, cancellationToken)`: the opener as the delegate a form converts its method group to —
    // the token is the last parameter every entry takes. Hidden: a call names the opener itself.
    private static void AppendOpenerEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("    /// <summary>Runs the opener <c>").Append(operation.Name).AppendLine("(…)</c>: what Form.For converts it to.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Not read: the opener runs under the work in flight.</param>");
        s.AppendLine("    /// <returns>The saved aggregate, once committed.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(operation.Name).Append('(')
            .Append(string.Concat(operation.Parameters.Select(static p => p.Type + " " + p.Name + ", ")))
            .AppendLine("global::System.Threading.CancellationToken cancellationToken) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append('(')
            .Append(string.Join(", ", operation.Parameters.Select(static p => p.Name))).AppendLine(");");
        s.AppendLine();
    }

    // `Product.DryRunCreate(…)`: the opener run with nothing saved — its draft mapped or its build run, its before run —
    // and the rules a save would ask asked of what it built.
    private static void AppendOpenerDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("    /// <summary>Tries <c>").Append(operation.Name).Append("(…)</c>: the <c>").Append(aggregate.Name)
            .AppendLine("</c> built by its opener and its rules asked as a save asks them, and nothing written: what it would be refused for.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure under the field it names; empty when the opener would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(');
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.TryBuild<").Append(aggregate.FullyQualifiedName)
            .Append(">(() => global::Rask.Data.GeneratedDrafts.Unsaved(() => ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name)
            .Append('(').Append(string.Join(", ", operation.Parameters.Select(static p => p.Name))).Append("))")
            .Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // `Product.New(draft)`: the draft mapped and nothing saved — Rails' `new` beside `create`; Save() inserts it.
    private static void AppendMappedNew(StringBuilder s, OperatedAggregate aggregate, Operation operation, string mapping)
    {
        var parameter = operation.Parameters[0];
        s.Append("    /// <summary>Builds a new <c>").Append(aggregate.Name)
            .AppendLine("</c> from the draft and saves nothing: <c>Save()</c> inserts it — its roles and rules asked then.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <returns>The new aggregate, not yet stored.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(aggregate.FullyQualifiedName).Append(" New(").Append(parameter.Type).Append(' ').Append(parameter.Name).AppendLine(") =>");
        s.Append("        ").Append(OperationsClass(aggregate)).Append('.').Append(mapping).Append('(').Append(parameter.Name).AppendLine(");");
        s.AppendLine();
    }

    // At start-up, how the aggregate's drafts are mapped — `GeneratedDrafts.Declare<Product>(create, update, manyAggregates)`
    // — for the base Create<X>(draft) and Update(draft), which read no reflection.
    private static void AppendDraftDeclaration(StringBuilder s, OperatedAggregate aggregate)
    {
        var creates = new List<(string Draft, string Map)>();
        var updates = new List<(string Draft, string Map)>();
        var forms = aggregate.Name + "OperationForms";
        foreach (var operation in aggregate.Operations.Where(static o => o is { Synthesized: true, Account: false, Opener: not null }))
        {
            if (!RequestReady(aggregate, operation))
            {
                continue;
            }

            var request = RequestName(aggregate, operation);
            if (operation.Factory)
            {
                creates.Add((request, forms + "." + DraftedName(operation) + "(__r, __token)"));
            }
            else
            {
                updates.Add((request, forms + "." + DraftedName(operation) + "(__aggregate, __r);"));
            }
        }

        foreach (var mapping in aggregate.Mappings)
        {
            if (mapping.Update)
            {
                updates.Add((mapping.Draft, OperationsClass(aggregate) + "." + mapping.Method + "(__aggregate, __r);"));
            }
            else
            {
                creates.Add((mapping.Draft, TaskFqn + ".FromResult(" + OperationsClass(aggregate) + "." + mapping.Method + "(__r))"));
            }
        }

        if (creates.Count == 0 && updates.Count == 0 && aggregate.Reasons.Count == 0)
        {
            return;
        }

        var undrafted = "throw global::Rask.Data.GeneratedDrafts.Undrafted<" + aggregate.FullyQualifiedName + ">(__draft)";
        s.AppendLine();
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.Append("    internal static void __Drafted() => global::Rask.Data.GeneratedDrafts.Declare<").Append(aggregate.FullyQualifiedName).AppendLine(">(");
        if (creates.Count == 0)
        {
            s.AppendLine("        null,");
        }
        else
        {
            s.AppendLine("        static (__draft, __token) => __draft switch");
            s.AppendLine("        {");
            foreach (var (draft, map) in creates)
            {
                s.Append("            ").Append(draft).Append(" __r => ").Append(map).AppendLine(",");
            }

            s.Append("            _ => ").Append(undrafted).AppendLine(",");
            s.AppendLine("        },");
        }

        if (updates.Count == 0)
        {
            s.AppendLine("        null,");
        }
        else
        {
            s.AppendLine("        static (__aggregate, __draft) =>");
            s.AppendLine("        {");
            s.AppendLine("            switch (__draft)");
            s.AppendLine("            {");
            foreach (var (draft, map) in updates)
            {
                s.Append("                case ").Append(draft).AppendLine(" __r:");
                s.Append("                    ").AppendLine(map);
                s.AppendLine("                    break;");
            }

            s.AppendLine("                default:");
            s.Append("                    ").Append(undrafted).AppendLine(";");
            s.AppendLine("            }");
            s.AppendLine("        },");
        }

        if (aggregate.Reasons.Count == 0)
        {
            s.AppendLine("        null);");
        }
        else
        {
            s.Append("        static __operation => __operation switch { ")
                .Append(string.Concat(aggregate.Reasons.Select(static r => CodeText.Literal(r.Name) + " => " + CodeText.Literal(r.Reason) + ", ")))
                .AppendLine("_ => null });");
        }
    }

    // `__CreateDrafted`, `__UpdateDrafted`: the forms-class member that maps the operation's request.
    private static string DraftedName(Operation operation) => "__" + operation.Name + "Drafted";

    // In the forms class, the mapping of each default request an opener takes: read as the request entry reads it — every
    // refusal under its member at once — then built (`__Create0`) or written onto the aggregate (`__DefaultUpdate`).
    private static void AppendRequestMappings(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        foreach (var operation in requested.Where(static o => o is { Synthesized: true, Opener: not null }))
        {
            var request = RequestName(aggregate, operation);
            var arguments = string.Join(", ", operation.Parameters.Select(static p => Argument(p)));
            s.AppendLine();
            if (operation.Factory)
            {
                s.Append("    internal static async ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(DraftedName(operation))
                    .Append('(').Append(request).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken)");
                s.AppendLine("    {");
                s.Append("        var __failures = new ").Append(FailureListFqn)
                    .AppendLine("(await global::Rask.Core.Forms.RequestRules.Check(request, cancellationToken).ConfigureAwait(false));");
            }
            else
            {
                s.Append("    internal static void ").Append(DraftedName(operation)).Append('(').Append(aggregate.FullyQualifiedName).Append(" aggregate, ")
                    .Append(request).AppendLine(" request)");
                s.AppendLine("    {");
                s.Append("        var __failures = new ").Append(FailureListFqn).AppendLine("();");
            }

            s.Append("        if (!").Append(operation.Name).Append("Read(request, __failures").Append(Outs(operation)).AppendLine(") || __failures.Count > 0)");
            s.AppendLine("        {");
            s.AppendLine("            throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
            s.AppendLine("        }");
            s.AppendLine();
            s.AppendLine(operation.Factory
                ? "        return " + aggregate.Name + "Operations.__" + CreateName + "0(null" + (arguments.Length > 0 ? ", " + arguments : "") + ");"
                : "        aggregate." + DefaultUpdateMethod + "(" + arguments + ");");
            s.AppendLine("    }");
        }
    }
}
