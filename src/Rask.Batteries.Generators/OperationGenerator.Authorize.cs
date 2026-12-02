using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Who may write an aggregate is its [Authorize] — ASP.NET's own attribute, read here where the entries are generated: on
// a step or a factory for that write, on Creating()/Updating()/Deleting() (or DeletionRules()) for Create/Update/Delete,
// and on the aggregate — or a class it derives from, or an interface carrying an attribute of the app's own that is one —
// for every write that names none. [AllowAnonymous] opens a write. An ISharedBy<T> row's writes ask `admin` unless the
// aggregate says otherwise. Every entry is generated asking its rule; the writes that are no entry (Save(), X.Create(x),
// X.Update(id, x => …), X.Delete(id)) and Authorize(…)/IsAuthorized(…) read the table told at start-up
// (GeneratedOperations.Authorized). The roles Configure still names (b.Operation(…, roles:), b.Writes) and [WrittenBy] are
// obsolete (RASK216) and asked where no [Authorize] says otherwise. A name given a rule that no write takes is RASK214.
public sealed partial class OperationGenerator
{
    private const string WritesCall = "Writes";
    private const string BuilderExtensions = "Rask.Data.OperationBuilderExtensions";
    private const string WrittenByAttribute = "Rask.Data.WrittenByAttribute";
    private const string AuthorizeData = "Microsoft.AspNetCore.Authorization.IAuthorizeData";
    private const string AllowAnonymous = "Microsoft.AspNetCore.Authorization.IAllowAnonymous";
    private const string AuthorizeDataFqn = "global::Microsoft.AspNetCore.Authorization.IAuthorizeData";
    private const string AuthorizeAttributeFqn = "global::Microsoft.AspNetCore.Authorization.AuthorizeAttribute";
    private const string SaveName = "Save";

    // The role every ISharedBy<T> row's writes ask unless the aggregate's own [Authorize] says otherwise: an interface
    // cannot carry [Authorize], so it is said here.
    private const string SharedRowsRole = "admin";

    // The hooks whose [Authorize] is the rule of the write they belong to, where there is no method of the write's own.
    private static readonly Dictionary<string, string> HookWrites = new(StringComparer.Ordinal)
    {
        ["Creating"] = CreateName,
        ["Updating"] = UpdateName,
        ["Deleting"] = DeleteName,
        ["DeletionRules"] = DeleteName,
    };

    internal static readonly DiagnosticDescriptor Rask214 = new(
        "RASK214",
        "A rule is given to a write the aggregate does not have, so nothing asks it",
        "'{0}' gives a rule to '{1}', which no write of it takes, so nothing asks it: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "[Authorize] on a method of an aggregate is asked by the write of that name: a step's entry, a "
                     + "factory's, Create (every insert, [Authorize] on Creating()), Update (X.Update(id, …), on Updating()) or "
                     + "Delete (an IDeletable or ISoftDeletes aggregate's, on Deleting()). On anything else — a question, a "
                     + "convention such as Save, a Delete the aggregate cannot have — the rule is asked by nothing, and what it "
                     + "meant to close stays open. [Authorize] on the aggregate is the rule of every write.",
        helpLinkUri: DiagnosticHelp.Link("RASK214"));

    /// <summary>One <c>[Authorize]</c>: its roles, comma-separated, and its policy.</summary>
    private sealed record Grant(string? Roles, string? Policy);

    /// <summary>What a write asks: every grant met. No grant at all opens it to anyone (<c>[AllowAnonymous]</c>).</summary>
    private sealed record WriteRule(EquatableArray<Grant> Grants)
    {
        public static readonly WriteRule Open = new(new EquatableArray<Grant>([]));

        public static WriteRule OfRoles(string? roles) =>
            string.IsNullOrWhiteSpace(roles) ? Open : new WriteRule(new EquatableArray<Grant>([new Grant(roles, null)]));
    }

    /// <summary>One write's rule under its name, for the table told at start-up.</summary>
    private sealed record NamedRule(string Name, WriteRule? Rule);

    /// <summary>
    ///     What an aggregate says of its writes' rules: each write's own by name, and the rule every write that names none
    ///     asks.
    /// </summary>
    private sealed class DeclaredRoles(Dictionary<string, NamedRoles> named, WriteRule? writes)
    {
        public Dictionary<string, NamedRoles> Said { get; } = named;

        /// <summary>The rule every write that names none asks, or null for none.</summary>
        public WriteRule? Writes { get; } = writes;

        /// <summary>
        ///     What the write <paramref name="name" /> is said to ask, the rule of every write where it names none; false
        ///     when nothing is said of it and no write asks anything.
        /// </summary>
        public bool TryGetValue(string name, out NamedRoles? roles)
        {
            if (Said.TryGetValue(name, out var said))
            {
                roles = said is { Constant: true, Rule: null } && Writes is not null ? said with { Rule = Writes } : said;
                return true;
            }

            roles = Writes is null ? null : new NamedRoles(Constant: true, Writes);
            return roles is not null;
        }

        /// <summary>The rule the write <paramref name="name" /> asks, or null for none.</summary>
        public WriteRule? For(string name) => TryGetValue(name, out var roles) ? roles?.Rule : null;
    }

    // The rules the aggregate's writes ask, or null when its obsolete Writes(roles: …) is no constant — no entry then,
    // rather than one open to everyone (RASK172 says why).
    private static DeclaredRoles? DeclaredRolesOf(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var writes = ConfiguredWrites(symbol, compilation, cancellationToken);
        if (writes is { Constant: false })
        {
            return null;
        }

        var said = RolesOf(symbol, compilation, cancellationToken);
        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>().Where(static m => m.MethodKind == MethodKind.Ordinary))
        {
            if (RuleOn(method) is not { } rule)
            {
                continue;
            }

            // [Authorize] on the method wins over the obsolete roles Configure names, keeping how the write runs.
            var name = HookWrites.TryGetValue(method.Name, out var write) ? write : method.Name;
            var location = SymbolLocation.From(method);
            said[name] = said.TryGetValue(name, out var configured)
                ? configured with { Constant = true, Rule = rule, Location = location }
                : new NamedRoles(Constant: true, rule, Location: location);
        }

        return new DeclaredRoles(said, ClassRule(symbol) ?? writes?.Rule ?? InheritedRule(symbol));
    }

    // `[Authorize]` on the aggregate or a class it derives from, the nearest first.
    private static WriteRule? ClassRule(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is not null; type = type.BaseType)
        {
            if (RuleOn(type.OriginalDefinition) is { } rule)
            {
                return rule;
            }
        }

        return null;
    }

    // What the aggregate inherits from an interface: an attribute of the app's own that is an [Authorize] (one that allows
    // interfaces), the obsolete [WrittenBy], or ISharedBy<T>'s `admin`.
    private static WriteRule? InheritedRule(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Select(static i => RuleOn(i.OriginalDefinition)).FirstOrDefault(static rule => rule is not null)
        ?? WrittenByOf(symbol)
        ?? (AggregateShape.SharedByTypeOf(symbol) is not null ? WriteRule.OfRoles(SharedRowsRole) : null);

    // The [Authorize] attributes on one symbol, every one met, or [AllowAnonymous]'s open rule; null when it carries none.
    private static WriteRule? RuleOn(ISymbol symbol)
    {
        var attributes = symbol.GetAttributes();
        if (attributes.Any(static a => Is(a.AttributeClass, AllowAnonymous)))
        {
            return WriteRule.Open;
        }

        var grants = attributes.Where(static a => Is(a.AttributeClass, AuthorizeData)).Select(GrantOf).ToList();
        return grants.Count == 0 ? null : new WriteRule(new EquatableArray<Grant>(grants));
    }

    // `[Authorize]`, `[Authorize("Policy")]`, `[Authorize(Roles = …, Policy = …)]`.
    private static Grant GrantOf(AttributeData attribute)
    {
        var policy = attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string named ? named : null;
        string? roles = null;
        foreach (var argument in attribute.NamedArguments)
        {
            if (string.Equals(argument.Key, "Roles", StringComparison.Ordinal))
            {
                roles = argument.Value.Value as string;
            }
            else if (string.Equals(argument.Key, "Policy", StringComparison.Ordinal))
            {
                policy = argument.Value.Value as string;
            }
        }

        return new Grant(string.IsNullOrWhiteSpace(roles) ? null : roles, string.IsNullOrWhiteSpace(policy) ? null : policy);
    }

    private static bool Is(INamedTypeSymbol? attribute, string marker) =>
        attribute is not null && attribute.AllInterfaces.Any(i => string.Equals(i.ToDisplayString(), marker, StringComparison.Ordinal));

    // The obsolete `b.Writes(roles: …)` in the aggregate's own static Configure, the last one written; null when there is none.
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
                configured = roles is { HasValue: true, Value: string named }
                    ? new NamedRoles(Constant: true, WriteRule.OfRoles(named))
                    : new NamedRoles(Constant: false, null);
            }
        }

        return configured;
    }

    /// <summary>The roles argument of <c>b.Writes(…)</c>: named, or the first given.</summary>
    internal static ArgumentSyntax WritesRoles(SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        arguments.FirstOrDefault(static a => string.Equals(a.NameColon?.Name.Identifier.ValueText, RolesParameter, StringComparison.Ordinal)) ??
        arguments[0];

    // The obsolete `[WrittenBy("admin")]` on the aggregate, a class it derives from, or an interface it implements.
    private static WriteRule? WrittenByOf(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is not null; type = type.BaseType)
        {
            if (WrittenByOn(type) is { } roles)
            {
                return WriteRule.OfRoles(roles);
            }
        }

        return symbol.AllInterfaces.Select(WrittenByOn).FirstOrDefault(static roles => roles is not null) is { } inherited
            ? WriteRule.OfRoles(inherited)
            : null;
    }

    private static string? WrittenByOn(INamedTypeSymbol type) =>
        type.OriginalDefinition.GetAttributes()
            .FirstOrDefault(static a => string.Equals(a.AttributeClass?.ToDisplayString(), WrittenByAttribute, StringComparison.Ordinal))
            is { ConstructorArguments.Length: 1 } attribute && attribute.ConstructorArguments[0].Value is string roles
            ? roles
            : null;

    /// <summary>
    ///     The names of the writes of <paramref name="symbol" /> a rule can be asked by — its steps and factories,
    ///     <c>Create</c>, <c>Update</c>, <c>Save</c>, and <c>Delete</c> for one that can be deleted: what
    ///     <c>Authorize(x, nameof(X.M))</c> may name (RASK218), and what the table told at start-up holds.
    /// </summary>
    internal static IEnumerable<string> WriteNames(INamedTypeSymbol symbol)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal) { CreateName, UpdateName, SaveName };
        if (AggregateShape.IsDeletable(symbol))
        {
            names.Add(DeleteName);
        }

        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>().Where(m => IsOperation(m, symbol) || IsFactory(m, symbol)))
        {
            names.Add(method.Name);
        }

        return names;
    }

    // Every write's rule under its name, as WriteNames lists them.
    private static EquatableArray<NamedRule> RulesTable(INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations)
    {
        var table = WriteNames(symbol)
            .Select(name => new NamedRule(
                name,
                string.Equals(name, SaveName, StringComparison.Ordinal) ? roles.Writes : roles.For(name)))
            .ToDictionary(static r => r.Name, StringComparer.Ordinal);

        // An entry's own rule is what it asks, a synthesized one's among them.
        foreach (var operation in operations)
        {
            table[operation.Name] = new NamedRule(operation.Name, operation.Rule);
        }

        return new EquatableArray<NamedRule>(table.Values.OrderBy(static r => r.Name, StringComparer.Ordinal).ToArray());
    }

    // RASK214: each name given a rule that no write of the aggregate takes, and why.
    private static IEnumerable<OperationProblem> UnaskedRoles(
        INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations, List<OperationProblem> problems)
    {
        foreach (var said in roles.Said)
        {
            var name = said.Key;
            // A rule that is no constant leaves the write with no entry, and RASK172 says so; nor is a run-only line one.
            if (!said.Value.Constant ||
                said.Value.Rule is null ||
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
            return "it is neither IDeletable nor ISoftDeletes, so it has no delete — say one of them, or take the rule off";
        }

        if (ReservedOperations.Contains(name) || ReservedFactories.Contains(name))
        {
            return "'" + name + "' is a name Rask's own writes and conventions take, never a write of its own — put [Authorize] "
                   + "on a step, a factory, Creating(), Updating() or Deleting(), or on the aggregate for every write";
        }

        return symbol.GetMembers(name).OfType<IMethodSymbol>().Any()
            ? "'" + name + "' gets no entry: it answers a question, is generic, or takes a ref, out or in"
            : "it declares no method named '" + name + "'";
    }

    // The rules as fields of the operations class, one per distinct rule: `__Rule0`.
    private static List<WriteRule> RuleFields(OperatedAggregate aggregate) =>
        aggregate.Operations.Select(static o => o.Rule)
            .Concat([aggregate.Delete?.Rule])
            .Concat(aggregate.Rules.Select(static r => r.Rule))
            .OfType<WriteRule>()
            .Where(static r => r.Grants.Count > 0)
            .Distinct()
            .ToList();

    /// <summary>What generated code passes for <paramref name="rule" />: its field, or null for a write that asks nothing.</summary>
    private static string RuleReference(OperatedAggregate aggregate, WriteRule? rule)
    {
        if (rule is not { Grants.Count: > 0 })
        {
            return "null";
        }

        var index = RuleFields(aggregate).IndexOf(rule);
        return OperationsClass(aggregate) + ".__Rule" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // `internal static readonly IAuthorizeData[] __Rule0 = [new AuthorizeAttribute { Roles = "Admin" }];`, and at start-up
    // `GeneratedOperations.Authorized<Supply>(…)`: every write's rule by its name.
    private static void AppendRules(StringBuilder s, OperatedAggregate aggregate)
    {
        var fields = RuleFields(aggregate);
        for (var i = 0; i < fields.Count; i++)
        {
            s.AppendLine();
            s.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            s.Append("    internal static readonly ").Append(AuthorizeDataFqn).Append("[] __Rule").Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(" = [").Append(string.Join(", ", fields[i].Grants.Select(GrantLiteral))).AppendLine("];");
        }

        s.AppendLine();
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.Append("    internal static void __Authorized() => global::Rask.Data.GeneratedOperations.Authorized<").Append(aggregate.FullyQualifiedName)
            .Append(">(new global::System.Collections.Generic.Dictionary<string, ").Append(AuthorizeDataFqn).AppendLine("[]>(global::System.StringComparer.Ordinal)");
        s.AppendLine("    {");
        foreach (var named in aggregate.Rules)
        {
            var reference = RuleReference(aggregate, named.Rule);
            s.Append("        [").Append(CodeText.Literal(named.Name)).Append("] = ")
                .Append(string.Equals(reference, "null", StringComparison.Ordinal) ? "[]" : reference).AppendLine(",");
        }

        s.AppendLine("    });");
    }

    private static string GrantLiteral(Grant grant)
    {
        var said = new List<string>();
        if (grant.Roles is { } roles)
        {
            said.Add("Roles = " + CodeText.Literal(roles));
        }

        if (grant.Policy is { } policy)
        {
            said.Add("Policy = " + CodeText.Literal(policy));
        }

        return "new " + AuthorizeAttributeFqn + (said.Count == 0 ? "()" : " { " + string.Join(", ", said) + " }");
    }
}
