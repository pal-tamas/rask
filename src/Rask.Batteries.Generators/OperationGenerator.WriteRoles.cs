using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Who may write an aggregate: each write's own roles (`b.Operation(x => x.M, roles: …)`, `b.Operation("Create", …)`),
// falling back to the roles every write asks — `b.Writes(roles: …)` in its Configure, or `[WrittenBy(…)]` on a type it
// inherits. Every entry is generated asking them; the writes that are no entry (Save(), X.Create(x), X.Update(id, x =>
// …), X.Delete(id)) are told them at start-up (GeneratedOperations.WrittenBy). A name Configure gives roles that no write
// takes is RASK214, as roles nobody asks are a door left open.
public sealed partial class OperationGenerator
{
    private const string WritesCall = "Writes";
    private const string BuilderExtensions = "Rask.Data.OperationBuilderExtensions";
    private const string WrittenByAttribute = "Rask.Data.WrittenByAttribute";

    internal static readonly DiagnosticDescriptor Rask214 = new(
        "RASK214",
        "Roles are named for a write the aggregate does not have, so nothing asks them",
        "'{0}' names roles for '{1}', which no write of it takes, so nothing asks them: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "b.Operation(name, roles: …) is asked by the write of that name: a step's entry, a factory's, Create (every "
                     + "insert), Update (X.Update(id, …)) or Delete (an IDeletable or ISoftDeletes aggregate's). Named for anything "
                     + "else — a convention such as Find or Save, a method that gets no entry, a Delete the aggregate cannot have, "
                     + "a name it does not declare — the roles are asked by nothing, and what they meant to close stays open. "
                     + "b.Writes(roles: …) names the roles of every write.",
        helpLinkUri: DiagnosticHelp.Link("RASK214"));

    /// <summary>The roles the writes that are no entry ask, told to Rask at start-up; null fields ask none.</summary>
    // Own: each write's own roles, `name\u001froles` a line, told only for an aggregate holding a BelongsToTenant — a save
    // that changes nothing but its tenant's values asks those, and no shared row's.
    private sealed record WrittenBy(string? Create, string? Update, string? Delete, string? Writes, string? Own = null);

    /// <summary>
    ///     What an aggregate's Configure says of its writes' roles: <c>b.Operation(…)</c> by name, and the roles every write
    ///     that names none asks.
    /// </summary>
    private sealed class DeclaredRoles(Dictionary<string, NamedRoles> named, string? writes)
    {
        public Dictionary<string, NamedRoles> Said { get; } = named;

        /// <summary>
        ///     What <c>b.Operation(name, …)</c> says, its roles the ones every write asks where it names none; false when it
        ///     says nothing and no write asks any.
        /// </summary>
        public bool TryGetValue(string name, out NamedRoles? roles)
        {
            if (Said.TryGetValue(name, out var said))
            {
                roles = said is { Constant: true, Roles: null } && writes is not null ? said with { Roles = writes } : said;
                return true;
            }

            roles = writes is null ? null : new NamedRoles(Constant: true, writes);
            return roles is not null;
        }

        /// <summary>The roles the write <paramref name="name" /> asks, or null for none.</summary>
        public string? For(string name) => TryGetValue(name, out var roles) ? roles?.Roles : null;

        /// <summary>What the writes that are no entry ask, or null when none asks anything.</summary>
        public WrittenBy? Told(bool own = false)
        {
            var told = new WrittenBy(For(CreateName), For(UpdateName), For(DeleteName), writes, own ? Own() : null);
            return told is { Create: null, Update: null, Delete: null, Writes: null, Own: null } ? null : told;
        }

        // The roles each write names itself, b.Writes(roles: …)'s left out: `Classify\u001fclerk`, a line each.
        private string? Own()
        {
            var own = Said.Where(static s => s.Value is { Constant: true, Roles: not null })
                .OrderBy(static s => s.Key, StringComparer.Ordinal)
                .Select(static s => s.Key + "\u001f" + s.Value.Roles)
                .ToList();
            return own.Count == 0 ? null : string.Join("\n", own);
        }
    }

    // The roles the aggregate's writes ask, or null when its Writes(roles: …) is no constant — no entry then, rather
    // than one open to everyone (RASK172 says why).
    private static DeclaredRoles? DeclaredRolesOf(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var configured = ConfiguredWrites(symbol, compilation, cancellationToken);
        if (configured is { Constant: false })
        {
            return null;
        }

        return new DeclaredRoles(RolesOf(symbol, compilation, cancellationToken), configured?.Roles ?? InheritedWrites(symbol));
    }

    // `b.Writes(roles: …)` in the aggregate's own static Configure, the last one written; null when there is none.
    private static NamedRoles? ConfiguredWrites(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        NamedRoles? configured = null;
        foreach (var reference in symbol.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences))
        {
            var syntax = reference.GetSyntax(cancellationToken);
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            foreach (var call in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call is not
                    {
                        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: WritesCall },
                        ArgumentList.Arguments: { Count: > 0 } arguments,
                    } ||
                    model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol method ||
                    !string.Equals((method.ReducedFrom ?? method).ContainingType.ToDisplayString(), BuilderExtensions, StringComparison.Ordinal))
                {
                    continue;
                }

                var roles = model.GetConstantValue(WritesRoles(arguments).Expression, cancellationToken);
                configured = roles is { HasValue: true, Value: string named } ? new NamedRoles(Constant: true, named) : new NamedRoles(Constant: false, null);
            }
        }

        return configured;
    }

    /// <summary>The roles argument of <c>b.Writes(…)</c>: named, or the first given.</summary>
    internal static ArgumentSyntax WritesRoles(SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        arguments.FirstOrDefault(static a => string.Equals(a.NameColon?.Name.Identifier.ValueText, RolesParameter, StringComparison.Ordinal)) ??
        arguments[0];

    // `[WrittenBy("admin")]` on the aggregate, a class it derives from, or an interface it implements — the nearest first.
    private static string? InheritedWrites(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is not null; type = type.BaseType)
        {
            if (WrittenByOn(type) is { } roles)
            {
                return roles;
            }
        }

        return symbol.AllInterfaces.Select(WrittenByOn).FirstOrDefault(static roles => roles is not null);
    }

    private static string? WrittenByOn(INamedTypeSymbol type) =>
        type.OriginalDefinition.GetAttributes()
            .FirstOrDefault(static a => string.Equals(a.AttributeClass?.ToDisplayString(), WrittenByAttribute, StringComparison.Ordinal))
            is { ConstructorArguments.Length: 1 } attribute && attribute.ConstructorArguments[0].Value is string roles
            ? roles
            : null;

    // RASK214: each name Configure gives roles that no write of the aggregate takes, and why.
    private static IEnumerable<OperationProblem> UnaskedRoles(
        INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations, List<OperationProblem> problems)
    {
        foreach (var said in roles.Said)
        {
            var name = said.Key;
            // Roles that are no constant leave the write with no entry, and RASK172 says so.
            if (!said.Value.Constant ||
                string.Equals(name, CreateName, StringComparison.Ordinal) ||
                string.Equals(name, UpdateName, StringComparison.Ordinal) ||
                (string.Equals(name, DeleteName, StringComparison.Ordinal) && AggregateShape.IsDeletable(symbol)) ||
                operations.Exists(o => string.Equals(o.Name, name, StringComparison.Ordinal)) ||
                problems.Exists(p => string.Equals(p.Method, name, StringComparison.Ordinal)) ||
                symbol.GetMembers(name).OfType<IMethodSymbol>().Any(m => m.IsStatic && FactoryCallOf(m, symbol) is not null))
            {
                continue;
            }

            yield return new OperationProblem(Rask214.Id, name, WhyUnasked(symbol, name), said.Value.Location);
        }
    }

    private static string WhyUnasked(INamedTypeSymbol symbol, string name)
    {
        if (string.Equals(name, DeleteName, StringComparison.Ordinal))
        {
            return "it is neither IDeletable nor ISoftDeletes, so it has no delete — say one of them, or take the roles off";
        }

        if (ReservedOperations.Contains(name) || ReservedFactories.Contains(name))
        {
            return "'" + name + "' is a name Rask's own writes and conventions take, never a write of its own — name a step, "
                   + "Create, Update or Delete, or every write with b.Writes(roles: …)";
        }

        return symbol.GetMembers(name).OfType<IMethodSymbol>().Any()
            ? "'" + name + "' gets no entry: it answers a question, is generic, or takes a ref, out or in"
            : "it declares no method named '" + name + "'";
    }

    // `GeneratedOperations.WrittenBy<Supply>(…)` at start-up: what the writes that are no entry ask.
    private static void AppendWrittenBy(StringBuilder s, OperatedAggregate aggregate)
    {
        if (aggregate.Told is not { } told)
        {
            return;
        }

        s.AppendLine();
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        var call = "global::Rask.Data.GeneratedOperations.WrittenBy<" + aggregate.FullyQualifiedName + ">(" + CodeText.LiteralOrNull(told.Create) +
                   ", " + CodeText.LiteralOrNull(told.Update) + ", " + CodeText.LiteralOrNull(told.Delete) + ", " +
                   CodeText.LiteralOrNull(told.Writes) + ");";
        if (told.Own is null)
        {
            s.Append("    internal static void __WrittenBy() => ").AppendLine(call);
            return;
        }

        s.AppendLine("    internal static void __WrittenBy()");
        s.AppendLine("    {");
        s.Append("        ").AppendLine(call);

        // A save that changes nothing but the tenant's own values asks the roles its write names itself, if any.
        foreach (var line in told.Own.Split('\n'))
        {
            var parts = line.Split('\u001f');
            s.Append("        global::Rask.Data.GeneratedOperations.OwnRoles<").Append(aggregate.FullyQualifiedName).Append(">(")
                .Append(CodeText.Literal(parts[0])).Append(", ").Append(CodeText.Literal(parts[1])).AppendLine(");");
        }

        s.AppendLine("    }");
    }
}
