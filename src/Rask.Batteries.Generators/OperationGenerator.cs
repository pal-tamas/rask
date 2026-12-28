using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Gives every aggregate, for each public method it declares — an operation — a static extension entry of the same name
/// that runs it as one write: <c>await Supply.Distribute(id, version, plan)</c> loads the aggregate at the version the
/// caller read, asks what its <c>[Authorize]</c> says, calls <c>Distribute(plan)</c> and saves, in one transaction
/// (<c>Rask.Data.GeneratedOperations</c>).
/// </summary>
/// <remarks>
/// <para>
/// The names are the CRUD ones Rails and Laravel use: the create is opened by a public one-liner that goes through the
/// base <c>Create</c> — <c>public static Task&lt;Supply&gt; Create(CreateRequest r) =&gt; Create&lt;Supply&gt;(r);</c> — and
/// that opener IS the entry <c>Supply.Create(…)</c>, which builds, checks and saves it, handing it back; the main edit is
/// the aggregate's own public <c>Update(…)</c>, whose entry is <c>Supply.Update(id, version, …)</c>; and
/// <c>Supply.Delete(id, version)</c> only for one that declares a public <c>Delete()</c>. Every other public step keeps its
/// own name. What the aggregate does not open has no entry, so a call to it does not compile.
/// </para>
/// <para>
/// An operation, by convention: a public instance method declared on the aggregate itself, not generic, taking no
/// <c>ref</c>/<c>out</c>/<c>in</c>, that returns <c>void</c>, <c>Task</c>, <c>ValueTask</c> or the aggregate (a
/// fluent <c>Driver Update(…)</c>). A method that returns anything else is a question, not a change, and gets none;
/// so do the conventions (<c>Validate</c>, <c>ValidateDelete</c>, <c>On</c>) and the names the writes already take.
/// </para>
/// <para>
/// An opener, by convention: a public static method declared on the aggregate whose body calls the base <c>Create</c>
/// (a draft, a draft and a <c>before</c>, or a build). A static method that returns the aggregate any other way is no
/// entry (RASK173, RASK351).
/// </para>
/// <para>
/// Who may run a write is its <c>[Authorize]</c> — the method's, else the aggregate's — asked by the entry, and told at
/// start-up for the writes that are no entry and for <c>Authorize(supply, nameof(Supply.Update))[…]</c> and
/// <c>Current.IsAuthorized(…)</c>.
/// </para>
/// <para>
/// The entries are C# 14 extension members in <c>SupplyOperations</c>, beside the aggregate, so it needs no
/// <c>partial</c>. Said by the type's name the entry is reached; on an instance — <c>supply.Update(…)</c> — the
/// aggregate's own method is, and from inside the aggregate a bare call never reaches an entry.
/// </para>
/// </remarks>
[Generator]
public sealed partial class OperationGenerator : IIncrementalGenerator
{
    /// <summary>The tool name every entry's <c>[GeneratedCode]</c> carries, which the analyzers recognise it by.</summary>
    internal const string Tool = "Rask.Operations";

    private const string OperationCall = "Operation";

    // What the entry's lambda names the aggregate it loaded: no operation's parameter, as `__` starts none a person
    // writes — a parameter named `aggregate` would otherwise be shadowed and handed the aggregate itself.
    private const string Self = "__aggregate";
    private const string DeleteName = "Delete";
    private const string ArchiveName = "Archive";
    private const string RestoreName = "Restore";
    private const string UpdateName = "Update";
    private const string CreateName = "Create";
    private const string EditorType = "Rask.UiAggregateEditors";
    private const string ManyAggregatesParameter = "manyAggregates";
    private const string ForUpdateParameter = "forUpdate";
    private const string RequestSuffix = "Request";
    private const string TaskFqn = "global::System.Threading.Tasks.Task";

    private const string FailuresTask =
        "global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<global::Rask.Wire.FieldFailure>>";

    // The names the writes and the conventions already take: an entry by one of them would hide a generated write. An
    // instance method is no Create (the factory is) and a factory no Update; Delete is the entry of a public Delete().
    private static readonly HashSet<string> ReservedOperations = new(StringComparer.Ordinal)
    {
        "Create", "Find", "FindOrDefault", "Delete", "Save", "Model", "Validate", "ValidateDelete", "On", "Configure",
    };

    private static readonly HashSet<string> ReservedFactories = new(StringComparer.Ordinal)
    {
        "Update", "Find", "FindOrDefault", "Delete", "Save", "Model", "Validate", "ValidateDelete", "On", "Configure",
    };

    // The entry's own parameters, which an operation's may not shadow; a factory's entry adds only the token.
    private static readonly string[] EntryParameters = ["id", "version", "cancellationToken"];
    private static readonly string[] FactoryEntryParameters = ["cancellationToken"];

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    internal static readonly DiagnosticDescriptor Rask171 = new(
        "RASK171",
        "Operation parameter takes a name its generated entry needs",
        "'{0}.{1}' has a parameter named '{2}', which its generated entry '{0}.{1}(id, version, …)' takes for itself, so "
        + "no entry is generated — rename the parameter",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Every public method of an aggregate gets a static entry of the same name that loads the "
                     + "aggregate by 'id' at 'version', runs the method and saves, cancelled by 'cancellationToken'. An "
                     + "operation whose own parameter has one of those names would make the entry ambiguous.",
        helpLinkUri: DiagnosticHelp.Link("RASK171"));

    internal static readonly DiagnosticDescriptor Rask173 = new(
        "RASK173",
        "A static method hands back an aggregate it has not saved",
        "'{0}.{1}' is a {2} static method that returns a {0} without going through the base Create, so its caller gets one "
        + "nothing saved — make it the opener, 'Create<{0}>(() => …)', and '{0}.{1}(…)' builds, checks and saves it in one write",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "An aggregate is created through a public opener: a static method whose body goes through the base "
                     + "Create overloads — 'public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply "
                     + "{ Note = note });' — which asks its roles and rules, saves it in one transaction and hands it back. A "
                     + "static method the caller can see that returns the aggregate any other way hands back one that is not "
                     + "saved. The quick-fix makes it the opener, keeping its name and parameters.",
        helpLinkUri: DiagnosticHelp.Link("RASK173"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var aggregates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => GetAggregate(ctx, ct))
            .Where(static aggregate => aggregate is not null)
            .Select(static (aggregate, _) => aggregate!);

        context.RegisterSourceOutput(aggregates.Collect(), static (spc, all) => Emit(spc, all));
        RegisterUntoldBoxes(context, aggregates);
    }

    // The aggregate the class declares, with its id type — or null for a class that gets no entries.
    private static (INamedTypeSymbol Symbol, ITypeSymbol IdType)? OperatedOf(GeneratorSyntaxContext ctx, CancellationToken cancellationToken) =>
        ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node, cancellationToken) is INamedTypeSymbol symbol &&
        symbol.ContainingType is null &&
        AggregateShape.IsWritableAggregate(symbol) &&
        !AggregateShape.IsInfrastructure(symbol) &&
        AggregateShape.TryGetIdType(symbol, out var idType) &&
        idType is not (null or INamedTypeSymbol { IsTupleType: true })
            ? (symbol, idType)
            : null;

    private static OperatedAggregate? GetAggregate(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        if (OperatedOf(ctx, cancellationToken) is not { } operated)
        {
            return null;
        }

        var (symbol, idType) = operated;

        var compilation = ctx.SemanticModel.Compilation;
        var roles = DeclaredRolesOf(symbol, compilation, cancellationToken);

        var problems = new List<OperationProblem>();
        var openers = OpenersOf(symbol, compilation, cancellationToken);
        var operations = WrittenOperations(symbol, roles, problems, openers);

        // The writes the aggregate opens with a draft are mapped and get their entries; the user, its account's.
        var account = AccountWritesOf(symbol, roles, operations, compilation, cancellationToken);
        var defaults = AggregateShape.IsAccount(symbol) ? null : DefaultsOf(symbol, roles, openers, operations, problems, compilation, cancellationToken);
        AddDefaults(operations, defaults);
        operations.AddRange(account?.Forms ?? new EquatableArray<Operation>([]));

        var editor = SharedEditorOf(symbol, operations);
        var delete = AggregateShape.IsAccount(symbol) ? null : DeleteOf(symbol, roles, operations);
        var archive = AggregateShape.IsAccount(symbol) ? null : ArchiveOf(symbol, roles, operations);
        problems.AddRange(UnaskedRoles(symbol, roles, operations, problems).ToList());
        // An aggregate with no entry still tells its writes' rules — a base class's — to the saves
        // that are no entry and to Authorize(…); one whose writes are all open has nothing to tell.
        var rules = WithArchive(RulesTable(symbol, roles, operations), archive);
        if (operations.Count == 0 && problems.Count == 0 && delete is null && archive is null && account is null && defaults is null &&
            rules.All(static r => r.Rule is not { Grants.Count: > 0 }))
        {
            return null;
        }

        return WithOpenerCalls(new OperatedAggregate(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.Name,
            symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString(),
            idType.ToDisplayString(TypeFormat),
            AggregateShape.HasVersion(symbol),
            new EquatableArray<Operation>(operations),
            new EquatableArray<OperationProblem>(problems),
            compilation.GetTypeByMetadataName(OperationFormType) is not null,
            delete,
            compilation.GetTypeByMetadataName(EditorType) is not null,
            symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            defaults?.Members ?? account?.Members,
            defaults?.Rows ?? account?.Rows ?? new EquatableArray<RowType>([]),
            rules)
        {
            Editor = editor,
            Account = account?.Entry,
            Archive = archive,
            Partial = IsPartial(symbol),
            TakenNames = TakenRequestNames(symbol),
            Mappings = defaults?.Mappings ?? new EquatableArray<DraftMapping>([]),
            Many = new ManyShape(RequestOpenersOf(openers), OwnManyOf(symbol)),
            Reasons = new EquatableArray<NamedReason>(ManyAggregatesOf(openers, roles)),
            Requests = new EquatableArray<Operation>(new[] { defaults?.Create, defaults?.Update }.Where(static o => o is { RequestOnly: true }).OfType<Operation>().ToList()),
        });
    }

    // The names ending in Request the aggregate declares — a member's, or a nested type's (`record CreateRequest(…)`), which
    // MemberNames is not sure to list — so no generated request takes one. A nested partial class is the app's half of the
    // generated request (`public sealed partial class CreateRequest : IRules { … }`), so it takes no name.
    private static EquatableArray<string> TakenRequestNames(INamedTypeSymbol symbol)
    {
        var halves = symbol.GetTypeMembers().Where(static t => t.TypeKind == TypeKind.Class && IsPartial(t)).Select(static t => t.Name).ToList();
        return new(symbol.MemberNames.Concat(symbol.GetTypeMembers().Select(static t => t.Name))
            .Where(static n => n.EndsWith("Request", StringComparison.Ordinal))
            .Where(n => !halves.Contains(n, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList());
    }

    // The reason each create opener gives in Configure for writing more than one aggregate, by its name — the run of the
    // base Create reads it (GeneratedDrafts.Declare).
    private static List<NamedReason> ManyAggregatesOf(OpenerSet openers, DeclaredRoles roles)
    {
        var reasons = new List<NamedReason>();
        foreach (var name in openers.Creates.Select(static o => o.Method.Name).Distinct(StringComparer.Ordinal))
        {
            if (roles.Said.TryGetValue(name, out var said) && said.ManyAggregates is { } reason)
            {
                reasons.Add(new NamedReason(name, reason));
            }
        }

        return reasons;
    }

    // The Create and Update the draft openers add go first, so their forms are the ones Form.For and the editor take.
    // A request with no public opener is no write: it is kept apart (RequestsOf), its request generated alone.
    private static void AddDefaults(List<Operation> operations, DefaultWrites? defaults)
    {
        if (defaults?.Update is { RequestOnly: false } update)
        {
            operations.Insert(0, update);
        }

        if (defaults?.Create is { RequestOnly: false } create)
        {
            operations.Insert(0, create);
        }
    }

    // Declared `partial` and not generic: a type can be nested in it by another part.
    private static bool IsPartial(INamedTypeSymbol symbol) =>
        symbol.TypeParameters.Length == 0 &&
        symbol.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is ClassDeclarationSyntax c && c.Modifiers.Any(SyntaxKind.PartialKeyword));

    // The editor's shape; when Create and Update share their fields, the update is renamed to fill the shared model.
    private static EditorShape SharedEditorOf(INamedTypeSymbol symbol, List<Operation> operations)
    {
        var editor = EditorShapeOf(symbol, operations);
        if (editor is { Shared: true, Update: { } shared })
        {
            // The update's fields name the model they fill (`new DriverUpdateInput.PartsRow { … }`): it is the shared one.
            var index = operations.FindIndex(o => !o.Factory && string.Equals(o.Name, shared, StringComparison.Ordinal));
            operations[index] = Renamed(operations[index], InputName(symbol.Name, shared), symbol.Name + "Input");
        }

        return editor;
    }

    // The operations and factories the aggregate writes, each with its entry; what keeps one from it recorded in problems.
    private static List<Operation> WrittenOperations(
        INamedTypeSymbol symbol, DeclaredRoles roles, List<OperationProblem> problems, OpenerSet openers)
    {
        var operations = new List<Operation>();

        // A public Update(…) is the main edit, and gets its X.Update(id, version, …) as any step does. A static method is a
        // write only as a public opener — one that goes through the base Create — and the opener of the generated
        // CreateRequest, like the update opener of the UpdateRequest, is mapped and given its entries by DefaultsOf.
        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>().Where(m => IsOperation(m, symbol) || IsFactory(m, symbol)))
        {
            if (method.IsStatic
                    ? openers.CreateOf(method) is not { DefaultRequest: false } || method.DeclaredAccessibility != Accessibility.Public
                    : openers.UpdateOf(method) is { DefaultRequest: true })
            {
                continue;
            }

            if (OperationOf(method, symbol, roles, problems, openers) is { } operation)
            {
                operations.Add(operation);
            }
        }

        return operations;
    }

    // One operation or factory, or null with what keeps it from an entry recorded in problems.
    private static Operation? OperationOf(
        IMethodSymbol method,
        INamedTypeSymbol symbol,
        DeclaredRoles roles,
        List<OperationProblem> problems,
        OpenerSet openers)
    {
        var location = SymbolLocation.From(method);
        var factory = method.IsStatic;
        var taken = factory ? FactoryEntryParameters : EntryParameters;
        if (method.Parameters.FirstOrDefault(p => taken.Contains(p.Name, StringComparer.Ordinal)) is { } clash)
        {
            problems.Add(new OperationProblem(Rask171.Id, method.Name, clash.Name, location));
            return null;
        }

        // Roles that are no constant leave no entry rather than an open one; RASK172 says why.
        roles.TryGetValue(method.Name, out var named);
        if (named is { Constant: false })
        {
            return null;
        }

        return new Operation(
            method.Name,
            factory ? FactoryCallOf(method, symbol)! : CallOf(method, symbol)!,
            named?.Rule,
            new EquatableArray<OperationParameter>(method.Parameters.Select(p => Parameter(EntryValue.Of(p), symbol))),
            factory,
            named?.ManyAggregates,
            factory ? null : named?.ForUpdate,
            !factory && AggregateShape.HasVersion(symbol),
            location,
            factory ? method.ReturnType.ToDisplayString(TypeFormat) : null,
            ReturnsSelf: !factory && HandsBackSelf(method, symbol),
            Opener: factory ? method.Name : null,
            Row: factory ? RowOf(method, openers) : null);
    }

    // An aggregate that can be deleted is deleted through an entry of its own, its roles named by nameof(Delete) —
    // roles that are no constant leave none rather than an open one (RASK172).
    private static DeleteEntry? DeleteOf(INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations)
    {
        if (!AggregateShape.IsDeletable(symbol) || operations.Exists(static o => string.Equals(o.Name, DeleteName, StringComparison.Ordinal)))
        {
            return null;
        }

        roles.TryGetValue(DeleteName, out var named);
        return named is { Constant: false } ? null : new DeleteEntry(named?.Rule);
    }

    // An archivable aggregate — it declares `public Moment? ArchivedAt { get; }` — is archived and
    // restored through entries of its own, one for each of Archive() and Restore() it opens (`public new void Archive() =>
    // base.Archive();`), unless it writes either itself as an operation that takes something. A tenant's own aggregate
    // archives as it is updated — the rule of its Update, else of every write — and a shared one, or the tenant itself, by
    // an administrator alone: it is every tenant's.
    private static ArchiveEntry? ArchiveOf(INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations)
    {
        if (!AggregateShape.IsArchivable(symbol) || !AggregateShape.IsAggregate(symbol) ||
            operations.Exists(static o => o.Name is ArchiveName or RestoreName))
        {
            return null;
        }

        var archive = AggregateShape.Opens(symbol, ArchiveName);
        var restore = AggregateShape.Opens(symbol, RestoreName);
        if (!archive && !restore)
        {
            return null;
        }

        return new ArchiveEntry(AggregateShape.Has(symbol, AggregateShape.PerTenant) ? roles.For(UpdateName) : AdministratorsOnly, archive, restore);
    }

    // A public, parameterless Archive() or Restore() opens Entity<TId>'s own: the opener the generated entry calls, never an
    // operation of its own — and on a class that declares no ArchivedAt, no entry at all: it cannot be archived.
    private static bool IsArchiveOpener(IMethodSymbol method) =>
        method.Name is ArchiveName or RestoreName && AggregateShape.IsOpener(method);

    // `[Authorize(Roles = "admin")]`: Rask.Wire's Role.Admin, which the administrator of every tenant holds.
    private static readonly WriteRule AdministratorsOnly = new(new EquatableArray<Grant>([new Grant("admin", null)]));

    // The archive's writes join the table every Authorize(…) and Current.IsAuthorized(…) read, under their names.
    private static EquatableArray<NamedRule> WithArchive(EquatableArray<NamedRule> rules, ArchiveEntry? archive)
    {
        if (archive is null)
        {
            return rules;
        }

        var named = rules.Where(static r => r.Name is not (ArchiveName or RestoreName)).ToList();
        if (archive.Archive)
        {
            named.Add(new NamedRule(ArchiveName, archive.Rule));
        }

        if (archive.Restore)
        {
            named.Add(new NamedRule(RestoreName, archive.Rule));
        }

        return new EquatableArray<NamedRule>(named.OrderBy(static r => r.Name, StringComparer.Ordinal).ToArray());
    }

    internal static bool IsOperation(IMethodSymbol method, INamedTypeSymbol aggregate) =>
        method is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, IsStatic: false }
        && !method.IsGenericMethod
        && !method.IsOverride
        && !method.IsImplicitlyDeclared
        && !ReservedOperations.Contains(method.Name)
        && method.Parameters.All(static p => p.RefKind == RefKind.None)
        && !IsArchiveOpener(method)
        && CallOf(method, aggregate) is not null;

    // A static method that returns the aggregate it is declared on: how it is born.
    internal static bool IsFactory(IMethodSymbol method, INamedTypeSymbol aggregate) =>
        method is { MethodKind: MethodKind.Ordinary, IsStatic: true }
        && !method.IsGenericMethod
        && !method.IsImplicitlyDeclared
        && !ReservedFactories.Contains(method.Name)
        && method.Parameters.All(static p => p.RefKind == RefKind.None)
        && !method.GetAttributes().Any(static a => a.AttributeClass is { Name: "GeneratedCodeAttribute" })
        && FactoryCallOf(method, aggregate) is not null;

    // How the factory's entry hands the build to the run, by what it returns; null for a method that builds no aggregate.
    private static string? FactoryCallOf(IMethodSymbol method, INamedTypeSymbol aggregate)
    {
        if (SymbolEqualityComparer.Default.Equals(method.ReturnType, aggregate))
        {
            return TaskFqn + ".FromResult({0})";
        }

        var argument = method.ReturnType is INamedTypeSymbol { TypeArguments.Length: 1 } generic ? generic.TypeArguments[0] : null;
        if (argument is null || !SymbolEqualityComparer.Default.Equals(argument, aggregate))
        {
            return null;
        }

        return method.ReturnType.OriginalDefinition.ToDisplayString() switch
        {
            "System.Threading.Tasks.Task<TResult>" => "{0}",
            "System.Threading.Tasks.ValueTask<TResult>" => "{0}.AsTask()",
            _ => null,
        };
    }

    // Whether the method hands back its own aggregate — `Supply`, `Task<Supply>` — so its entry hands back the saved one.
    private static bool HandsBackSelf(IMethodSymbol method, INamedTypeSymbol aggregate)
    {
        if (SymbolEqualityComparer.Default.Equals(method.ReturnType, aggregate))
        {
            return true;
        }

        return method.ReturnType is INamedTypeSymbol { TypeArguments.Length: 1 } generic
               && SymbolEqualityComparer.Default.Equals(generic.TypeArguments[0], aggregate);
    }

    // How the entry hands the method to the run, by what it returns; null for a method that returns an answer.
    private static string? CallOf(IMethodSymbol method, INamedTypeSymbol aggregate)
    {
        if (method.ReturnsVoid)
        {
            return "{ " + Self + ".{0}; return " + TaskFqn + ".CompletedTask; }";
        }

        if (SymbolEqualityComparer.Default.Equals(method.ReturnType, aggregate))
        {
            return TaskFqn + ".FromResult(" + Self + ".{0})";
        }

        var returned = method.ReturnType.OriginalDefinition.ToDisplayString();
        var argument = method.ReturnType is INamedTypeSymbol { TypeArguments.Length: 1 } generic ? generic.TypeArguments[0] : null;
        var ofSelf = argument is not null && SymbolEqualityComparer.Default.Equals(argument, aggregate);

        return returned switch
        {
            "System.Threading.Tasks.Task" => Self + ".{0}",
            "System.Threading.Tasks.ValueTask" => Self + ".{0}.AsTask()",
            "System.Threading.Tasks.Task<TResult>" when ofSelf => Self + ".{0}",
            "System.Threading.Tasks.ValueTask<TResult>" when ofSelf => Self + ".{0}.AsTask()",
            _ => null,
        };
    }

    private static OperationParameter Parameter(EntryValue value, INamedTypeSymbol aggregate)
    {
        var field = FieldOf(value, aggregate);
        return new(value.Declared, Identifier(value.Name), value.EntryDefault, field, GivenOf(value, aggregate), field is null ? PlainFieldOf(value, aggregate) : null);
    }

    private static string Identifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    // A default the method's parameter has, restated so the entry can be called the same way.
    private static string? DefaultOf(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return null;
        }

        var value = parameter.ExplicitDefaultValue;
        if (value is null)
        {
            return "default";
        }

        var type = parameter.Type.ToDisplayString(TypeFormat);
        return value switch
        {
            string text => SymbolDisplay.FormatLiteral(text, quote: true),
            char single => SymbolDisplay.FormatLiteral(single, quote: true),
            bool flag => flag ? "true" : "false",
            _ => "(" + type + ")" + SymbolDisplay.FormatPrimitive(value, quoteStrings: true, useHexadecimalNumbers: false),
        };
    }

    // `b.Operation(x => x.M, manyAggregates: …, forUpdate: …)` in the aggregate's own static Configure, read as KeepEmpty and
    // IsUnique are.
    private static Dictionary<string, NamedRoles> RolesOf(
        INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var named = new Dictionary<string, NamedRoles>(StringComparer.Ordinal);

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
                        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: OperationCall },
                        ArgumentList.Arguments: { Count: > 0 } arguments,
                    })
                {
                    continue;
                }

                // `b.Operation<X.UpdateRequest>(forUpdate: true)`: the entry named by its request — the one form that binds when the
                // aggregate's own Update(…) and the base's Update(object) make `x => x.Update` a group of two.
                var requested = RequestOperation(call, symbol, model, cancellationToken);
                var operation = requested ?? NamedOperation(arguments[0].Expression, model, cancellationToken);
                if (operation is null)
                {
                    continue;
                }

                var (many, forUpdate) = requested is null ? LambdaArguments(arguments) : RequestArguments(arguments);
                if (many is null && forUpdate is null)
                {
                    continue;
                }

                var reason = many is null ? default : model.GetConstantValue(many.Expression, cancellationToken);
                named[operation] = new NamedRoles(
                    many is null || reason is { HasValue: true, Value: string or null },
                    null,
                    reason.HasValue ? reason.Value as string : null,
                    forUpdate is null ? null : LockOf(forUpdate.Expression, symbol, model, cancellationToken),
                    SymbolLocation.From(call.GetLocation()));
            }
        }

        return named;
    }

    // The manyAggregates argument: named, or the second one given in place — unless that is the lambda of `forUpdate: x =>
    // x.Parts` (RASK227 asks for it named, as it once was the roles).
    internal static ArgumentSyntax? ManyAggregatesArgument(SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        Named(arguments, ManyAggregatesParameter) ??
        (arguments.Count > 1 && arguments[1] is { NameColon: null } second && second.Expression is not LambdaExpressionSyntax ? second : null);

    private static ArgumentSyntax? Named(SeparatedSyntaxList<ArgumentSyntax> arguments, string name) =>
        arguments.Skip(1).FirstOrDefault(a => string.Equals(a.NameColon?.Name.Identifier.ValueText, name, StringComparison.Ordinal));

    // `forUpdate: true` locks the aggregate's row; `forUpdate: x => x.Parts` the rows of that child collection.
    private static RowLock? LockOf(ExpressionSyntax argument, INamedTypeSymbol symbol, SemanticModel model, CancellationToken cancellationToken)
    {
        if (argument is LambdaExpressionSyntax { Body: MemberAccessExpressionSyntax member })
        {
            var name = member.Name.Identifier.ValueText;
            return symbol.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault()?.Type is INamedTypeSymbol collection &&
                   ElementOf(collection) is { } child
                ? new RowLock(name, child.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                : null;
        }

        return model.GetConstantValue(argument, cancellationToken) is { HasValue: true, Value: true } ? new RowLock(null, null) : null;
    }

    private static ITypeSymbol? ElementOf(INamedTypeSymbol collection) =>
        (collection is { IsGenericType: true, TypeArguments.Length: 1 } ? collection : null)?.TypeArguments[0] ??
        collection.AllInterfaces.FirstOrDefault(static i => i is { Name: "IEnumerable", TypeArguments.Length: 1 })?.TypeArguments[0];

    // `x => x.Distribute`, or `nameof(Register)` for a factory, whose method group has no single delegate type.
    internal static string? NamedOperation(ExpressionSyntax argument, SemanticModel model, CancellationToken cancellationToken) =>
        argument switch
        {
            LambdaExpressionSyntax { Body: MemberAccessExpressionSyntax member } => member.Name.Identifier.ValueText,
            _ => model.GetConstantValue(argument, cancellationToken) is { HasValue: true, Value: string name } ? name : null,
        };

    // `b.Operation<X.UpdateRequest>(…)`: the operation the request names — the one public method of the aggregate that takes a
    // request the app wrote, else the generated `{Operation}Request`'s operation, read from its name (this generator writes
    // that type, so it is not in the compilation it reads). Null for any other call, `b.Operation<X>(x => x.M)` among them.
    internal static string? RequestOperation(
        InvocationExpressionSyntax call, INamedTypeSymbol? aggregate, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax { TypeArgumentList.Arguments: { Count: 1 } types } })
        {
            return null;
        }

        if (model.GetTypeInfo(types[0], cancellationToken).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } written)
        {
            // `b.Operation<Tag>(t => t.Bump)`: the aggregate given by hand, the lambda form.
            if (SymbolEqualityComparer.Default.Equals(written, aggregate))
            {
                return null;
            }

            var takers = aggregate?.GetMembers().OfType<IMethodSymbol>()
                .Where(m => m is { MethodKind: MethodKind.Ordinary, IsStatic: false, DeclaredAccessibility: Accessibility.Public } &&
                            m.Parameters.Any(p => SymbolEqualityComparer.Default.Equals(p.Type, written)))
                .Select(static m => m.Name)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (takers is { Count: 1 })
            {
                return takers[0];
            }
        }

        var name = types[0] switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => "",
        };
        return name.Length > RequestSuffix.Length && name.EndsWith(RequestSuffix, StringComparison.Ordinal)
            ? name.Substring(0, name.Length - RequestSuffix.Length)
            : null;
    }

    // The arguments of the lambda form: `(x => x.M, manyAggregates, forUpdate)`, the child lock given in place second.
    private static (ArgumentSyntax? Many, ArgumentSyntax? ForUpdate) LambdaArguments(SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        var childLock = arguments.Count > 1 && arguments[1] is { NameColon: null, Expression: LambdaExpressionSyntax } ? arguments[1] : null;
        return (ManyAggregatesArgument(arguments), Named(arguments, ForUpdateParameter) ?? childLock);
    }

    // The arguments of the request form: `(manyAggregates, forUpdate: bool)` or `(forUpdate: x => x.Parts, manyAggregates)`,
    // named or in place.
    internal static (ArgumentSyntax? Many, ArgumentSyntax? ForUpdate) RequestArguments(SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        ArgumentSyntax? NamedAnywhere(string name) =>
            arguments.FirstOrDefault(a => string.Equals(a.NameColon?.Name.Identifier.ValueText, name, StringComparison.Ordinal));
        ArgumentSyntax? At(int index) => index < arguments.Count && arguments[index].NameColon is null ? arguments[index] : null;

        var childLock = At(0) is { Expression: LambdaExpressionSyntax } first ? first : null;
        var forUpdate = NamedAnywhere(ForUpdateParameter) ?? childLock ?? (At(0) is not null ? At(1) : null);
        var many = NamedAnywhere(ManyAggregatesParameter) ?? (childLock is null ? At(0) : At(1));
        return (many, forUpdate);
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<OperatedAggregate> all)
    {
        var signatures = SignatureCounts(all.Distinct());
        var rows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var aggregate in all.Distinct())
        {
            // A child two aggregates hold is one row type, written once.
            foreach (var row in aggregate.Rows.Where(row => rows.Add(row.FullName)))
            {
                context.AddSource(row.FullName.Replace("global::", "") + ".g.cs", SourceText.From(row.Source, Encoding.UTF8));
            }

            foreach (var problem in aggregate.Problems.Where(static p => !IsUntoldBox(p)))
            {
                context.ReportDiagnostic(Diagnostic.Create(ProblemDescriptor(problem.Id), problem.Location?.ToLocation(), aggregate.Name, problem.Method, problem.Clash));
            }

            var hint = aggregate.FullyQualifiedName.Replace("global::", "") + ".Operations.g.cs";
            context.AddSource(hint, SourceText.From(Render(aggregate), Encoding.UTF8));

            var unformed = new List<Unformed>();
            if (aggregate.Forms && (aggregate.Operations.Count > 0 || aggregate.Delete is not null || aggregate.Requests.Count > 0) &&
                RenderForms(aggregate, signatures, unformed) is { } forms)
            {
                context.AddSource(aggregate.FullyQualifiedName.Replace("global::", "") + ".OperationForms.g.cs", SourceText.From(forms, Encoding.UTF8));
            }

            foreach (var skipped in unformed)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask188, skipped.Location?.ToLocation(), skipped.Aggregate, skipped.Operation, skipped.Why));
            }
        }
    }

    private static string Render(OperatedAggregate aggregate)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        if (aggregate.Namespace is { } ns)
        {
            s.Append("namespace ").Append(ns).AppendLine(";");
        }

        s.AppendLine();
        s.Append("/// <summary>The operations of <see cref=\"").Append(aggregate.FullyQualifiedName)
            .Append("\" />, each one write: <c>").Append(aggregate.Name).AppendLine(".X(…)</c>.</summary>");
        s.AppendLine("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
        s.Append(aggregate.Accessibility).Append(" static class ").AppendLine(OperationsClass(aggregate));
        s.AppendLine("{");
        if (aggregate.Operations.Count > 0 || aggregate.Delete is not null || aggregate.Archive is not null || aggregate.Account is not null)
        {
            s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
            s.AppendLine("    {");
            s.AppendLine(Indented(EntryMembers(aggregate)));
            s.AppendLine("    }");
        }

        AppendFactoryAccessors(s, aggregate);
        AppendRules(s, aggregate);
        AppendDraftDeclaration(s, aggregate);
        if (aggregate.Defaults is { } defaults)
        {
            s.Append(defaults);
        }

        s.AppendLine("}");
        return s.ToString();
    }

    /// <summary>The static class that holds an aggregate's entries: <c>SupplyOperations</c>, beside it.</summary>
    private static string OperationsClass(OperatedAggregate aggregate) => aggregate.Name + "Operations";

    // The extension block's members, written at one level and moved in one more.
    private static string EntryMembers(OperatedAggregate aggregate)
    {
        var s = new StringBuilder();
        var factories = 0;
        foreach (var operation in aggregate.Operations)
        {
            // The account's Create and Update are written by AppendAccountEntries; here only what their forms ask.
            if (operation.Account)
            {
                AppendAccountDryRun(s, aggregate, operation);
                continue;
            }

            if (operation.Factory)
            {
                AppendFactoryEntries(s, aggregate, operation, factories++);
            }
            else
            {
                AppendStepEntries(s, aggregate, operation);
            }
        }

        if (aggregate.Delete is { } delete)
        {
            AppendDelete(s, aggregate, delete);
            AppendAggregateDelete(s, aggregate, delete);
        }

        if (aggregate.Archive is { Archive: true } archive)
        {
            AppendArchive(s, aggregate, archive, ArchiveName, "Archives", "archived: read-only, left out of lists and pickers");
        }

        if (aggregate.Archive is { Restore: true } restore)
        {
            AppendArchive(s, aggregate, restore, RestoreName, "Restores", "back in use, as it was before it was archived");
        }

        if (aggregate.Account is { } account)
        {
            AppendAccountEntries(s, aggregate, account);
        }

        return s.ToString().TrimEnd();
    }

    // A factory's entries: a public opener is its own entry, so beside it only what Form.For and a form's rules ask, and the
    // same over many rows; a synthesized Create gets the flattened entry, its dry run, and many for each opener of its request.
    private static void AppendFactoryEntries(StringBuilder s, OperatedAggregate aggregate, Operation operation, int index)
    {
        if (operation is { Synthesized: false, Opener: not null })
        {
            AppendOpenerEntry(s, aggregate, operation);
            AppendOpenerDryRun(s, aggregate, operation);
            if (operation.Row is { } row)
            {
                AppendMany(s, "    ", aggregate, operation.Name, row);
            }

            return;
        }

        var accessor = AccessorName(operation, index);
        if (operation.Opener is not null && RequestReady(aggregate, operation))
        {
            AppendRequestedCreate(s, aggregate, operation, accessor);
        }
        else
        {
            AppendFactoryEntry(s, aggregate, operation, accessor);
        }

        AppendFactoryDryRun(s, aggregate, operation, accessor);
        if (operation is { Synthesized: true, Account: false } && RequestReady(aggregate, operation))
        {
            foreach (var opener in aggregate.Many.RequestOpeners)
            {
                AppendMany(s, "    ", aggregate, opener, RequestName(aggregate, operation));
            }
        }
    }

    // A step's entries: by id and version, on the aggregate in hand, without a version for a system actor, and its dry run.
    private static void AppendStepEntries(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        AppendEntry(s, aggregate, operation);
        AppendAggregateEntry(s, aggregate, operation);
        if (operation.Unversioned)
        {
            AppendUnversionedEntry(s, aggregate, operation);
        }

        AppendDryRun(s, aggregate, operation);
        if (operation.Unversioned)
        {
            AppendDryRun(s, aggregate, operation, versioned: false);
        }

        AppendKeptEntries(s, aggregate, operation);
    }

    private static string Indented(string members)
    {
        var s = new StringBuilder();
        foreach (var line in members.Split('\n'))
        {
            var text = line.TrimEnd('\r');
            if (text.Length > 0)
            {
                s.Append("    ").Append(text);
            }

            s.AppendLine();
        }

        return s.ToString().TrimEnd();
    }

    // `__Create0`: what reaches the private factory, one per factory, so overloads stay apart.
    private static string AccessorName(Operation operation, int index) =>
        "__" + operation.Name + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // `[UnsafeAccessor(StaticMethod, Name = "Create")] static extern Supply __Create0(Supply? _, …)`: the private factory,
    // reached without reflection and without the aggregate being partial.
    private static void AppendFactoryAccessors(StringBuilder s, OperatedAggregate aggregate)
    {
        var index = 0;
        foreach (var operation in aggregate.Operations.Where(static o => o.Factory))
        {
            // A synthesized Create is written in full beside the accessors, under the same name; an opener is public.
            if (operation.Synthesized || operation.Opener is not null)
            {
                index++;
                continue;
            }

            s.AppendLine();
            s.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"")
                .Append(operation.Name).AppendLine("\")]");
            s.Append("    private static extern ").Append(operation.ReturnType).Append(' ').Append(AccessorName(operation, index++))
                .Append('(').Append(aggregate.FullyQualifiedName).Append("? __type");
            foreach (var parameter in operation.Parameters)
            {
                s.Append(", ").Append(parameter.Type).Append(' ').Append(parameter.Name);
            }

            s.AppendLine(");");
        }
    }

    // The aggregate's own public Delete(), called on the concrete type — never through the base — so an app's
    // `public new void Delete()` that checks or records something first runs on every path that deletes.
    internal const string OwnDelete = "static __x => __x.Delete()";

    // `await Supply.Delete(id, version)`: the roles of nameof(Delete) asked, then loaded, its own Delete() called and
    // deleted in one transaction, its Deleting() asked by the delete. Called with no version (or a db:), the generated write's Delete is meant,
    // which this one does not take, so the call still reaches it.
    private static void AppendDelete(StringBuilder s, OperatedAggregate aggregate, DeleteEntry delete)
    {
        var version = aggregate.Versioned ? "global::Rask.Values.RowVersion version, " : "";
        var given = aggregate.Versioned ? "version" : "null";
        var rule = RuleReference(aggregate, delete.Rule);

        if (aggregate.Versioned)
        {
            s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
                .AppendLine("</c> as one write at the version the caller read: its roles asked, loaded and deleted — its Deleting() asked — in one transaction; a save since is refused.</summary>");
            s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
            s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
            s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
            s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType)
                .AppendLine(" id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken = default) =>");
            s.Append("        global::Rask.Data.GeneratedOperations.Remove<").Append(aggregate.FullyQualifiedName).Append(">(\"Delete\", ")
                .Append(rule).Append(", id!, version, ").Append(OwnDelete).AppendLine(", cancellationToken);");
            s.AppendLine();
        }

        // Without a version: the aggregate deleted as it now stands — unchecked, for a job or an event handler, which read
        // none. The token takes no default: the generated write's Delete(id, db = null, token = default) is as near a call
        // of the id alone, which the overload below takes instead.
        s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
            .AppendLine("</c> as it now stands, as one write: its roles asked, loaded and deleted — its Deleting() asked — in one transaction. Pressed on a page, a save since that changed what is shown is told once, and the next press deletes; in a job or an event handler no version is compared.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
        s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType)
            .AppendLine(" id, global::System.Threading.CancellationToken cancellationToken) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Remove<").Append(aggregate.FullyQualifiedName).Append(">(\"Delete\", ")
            .Append(rule).Append(", id!, null, ").Append(OwnDelete).AppendLine(", cancellationToken);");
        s.AppendLine();
        s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
            .AppendLine("</c> as it now stands, as one write. Pressed on a page, a save since that changed what is shown is told once, and the next press deletes; in a job or an event handler no version is compared.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType).AppendLine(" id) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).AppendLine(".Delete(id, global::System.Threading.CancellationToken.None);");
        s.AppendLine();

        AppendDeleteTries(s, aggregate, version, given);
    }

    // `DryRunDelete(id, version)`, and the unchecked `DryRunDelete(id)` beside the unchecked delete.
    private static void AppendDeleteTries(StringBuilder s, OperatedAggregate aggregate, string version, string given)
    {
        s.AppendLine("    /// <summary>Tries the delete without doing it: what its Deleting() and a stale version would refuse.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read.</param>");
        }

        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure the delete would be refused for; empty when it would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRunDelete(").Append(aggregate.IdType).Append(" id, ").Append(version)
            .AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.TryRemove<").Append(aggregate.FullyQualifiedName).Append(">(id!, ")
            .Append(given).Append(", ").Append(OwnDelete).AppendLine(", cancellationToken);");
        s.AppendLine();
        if (!aggregate.Versioned)
        {
            return;
        }

        // The unchecked try beside the unchecked delete: as the aggregate now stands.
        s.AppendLine("    /// <summary>Tries the delete of the aggregate as it now stands, without doing it: what its Deleting() would refuse.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure the delete would be refused for; empty when it would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRunDelete(").Append(aggregate.IdType)
            .AppendLine(" id, global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.TryRemove<").Append(aggregate.FullyQualifiedName).Append(">(id!, null, ")
            .Append(OwnDelete).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // `await Vehicle.Archive(id, version)` / `Restore`: the rule of the archive asked, then loaded at that version, its own
    // public Archive() (or Restore()) called — on the concrete type, so an opener that checks or records something first
    // runs on every path — and saved in one transaction, as any operation.
    private static void AppendArchive(StringBuilder s, OperatedAggregate aggregate, ArchiveEntry archive, string name, string verb, string what)
    {
        var rule = RuleReference(aggregate, archive.Rule);
        if (aggregate.Versioned)
        {
            s.Append("    /// <summary>").Append(verb).Append(" the <c>").Append(aggregate.Name).Append("</c> as one write at the version the caller read — ")
                .Append(what).AppendLine("; a save since is refused.</summary>");
            s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
            s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the write.</param>");
            s.AppendLine("    /// <returns>A task that completes once the write has committed.</returns>");
            s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append("    public static ").Append(TaskFqn).Append(' ').Append(name).Append('(').Append(aggregate.IdType)
                .AppendLine(" id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken = default) =>");
            AppendArchiveRun(s, aggregate, rule, name, "version");
            s.AppendLine();
        }

        // Without a version: as it now stands — for a job or an event handler, which read none. The token takes no default,
        // as Delete's does, so the id alone binds the overload below.
        s.Append("    /// <summary>").Append(verb).Append(" the <c>").Append(aggregate.Name).Append("</c> as it now stands, as one write — ")
            .Append(what).AppendLine(". No version is compared: for a job or an event handler.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the write.</param>");
        s.AppendLine("    /// <returns>A task that completes once the write has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(name).Append('(').Append(aggregate.IdType)
            .AppendLine(" id, global::System.Threading.CancellationToken cancellationToken) =>");
        AppendArchiveRun(s, aggregate, rule, name, "null");
        s.AppendLine();

        s.Append("    /// <summary>").Append(verb).Append(" the <c>").Append(aggregate.Name).Append("</c> as it now stands, as one write — no version compared: for a job or an event handler.</summary>");
        s.AppendLine();
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("    /// <returns>A task that completes once the write has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(name).Append('(').Append(aggregate.IdType).AppendLine(" id) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).Append('.').Append(name).AppendLine("(id, global::System.Threading.CancellationToken.None);");
        s.AppendLine();
    }

    // The body of an archive entry: the aggregate loaded at the version given (or as it stands), its opener called, saved.
    private static void AppendArchiveRun(StringBuilder s, OperatedAggregate aggregate, string rule, string name, string given) =>
        s.Append("        global::Rask.Data.GeneratedOperations.Run<").Append(aggregate.FullyQualifiedName).Append(">(\"").Append(name).Append("\", ")
            .Append(rule).Append(", id!, ").Append(given)
            .Append(", static ").Append(Self).Append(" => { ").Append(Self).Append('.').Append(name)
            .Append("(); return ").Append(TaskFqn).AppendLine(".CompletedTask; }, cancellationToken);");

    // What the aggregate-taking overload names the aggregate: `supply`, unless a parameter of the step already is.
    private static string AggregateParameter(OperatedAggregate aggregate, Operation? operation)
    {
        var name = char.ToLowerInvariant(aggregate.Name[0]) + aggregate.Name.Substring(1);
        name = SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
        return operation is not null && operation.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.Ordinal)) ? "__" + aggregate.Name : name;
    }

    // `Supply.Close(supply, …)`: the step on the aggregate in hand, by its id at the version it was read at — loaded,
    // run and saved in one write as `Supply.Close(supply.Id, supply.Version, …)` is; a save since is refused.
    private static void AppendAggregateEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var self = AggregateParameter(aggregate, operation);
        var arguments = string.Concat(operation.Parameters.Select(static p => p.Name + ", "));
        s.Append("    /// <summary>Runs <c>").Append(operation.Name).Append("(…)</c> as one write on the <c>").Append(aggregate.Name)
            .AppendLine("</c> given, by its id at the version it was read at: loaded, the method called, and saved.</summary>");
        s.Append("    /// <param name=\"").Append(self.TrimStart('@')).AppendLine("\">The aggregate as it was read; it is not changed — the stored one is.</param>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        AppendEntryReturns(s, operation);
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(').Append(aggregate.FullyQualifiedName)
            .Append(' ').Append(self).Append(", ");
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append("((").Append(self)
            .Append(" ?? throw new global::System.ArgumentNullException(nameof(").Append(self).Append("))).Id, ");
        if (aggregate.Versioned)
        {
            s.Append(self).Append(".Version, ");
        }

        s.Append(arguments).AppendLine("cancellationToken);");
        s.AppendLine();
    }

    // `Supply.Delete(supply)`: the aggregate in hand deleted by its id, at the version it was read at — strictly in a job, and
    // told once when a page's reader presses it over somebody else's save.
    private static void AppendAggregateDelete(StringBuilder s, OperatedAggregate aggregate, DeleteEntry delete)
    {
        var self = AggregateParameter(aggregate, null);
        s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
            .AppendLine("</c> given as one write, by its id at the version it was read at. Pressed on a page, a save since that changed what is shown is told once, and the next press deletes.</summary>");
        s.Append("    /// <param name=\"").Append(self.TrimStart('@')).AppendLine("\">The aggregate as it was read.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
        s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.FullyQualifiedName).Append(' ').Append(self)
            .AppendLine(", global::System.Threading.CancellationToken cancellationToken = default) =>");
        if (aggregate.Versioned)
        {
            s.Append("        global::Rask.Data.GeneratedOperations.RemoveHeld<").Append(aggregate.FullyQualifiedName).Append(">(\"Delete\", ")
                .Append(RuleReference(aggregate, delete.Rule)).Append(", ").Append(self).Append(".Id!, ").Append(self).Append(".Version, ")
                .Append(OwnDelete).AppendLine(", cancellationToken);");
        }
        else
        {
            s.Append("        ").Append(aggregate.FullyQualifiedName).Append(".Delete(").Append(self).AppendLine(".Id, cancellationToken);");
        }

        s.AppendLine();
    }

    private static void AppendEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("    /// <summary>Runs <c>").Append(operation.Name)
            .AppendLine("(…)</c> as one write: the aggregate loaded, the method called on it, and saved — its rules asked — in one transaction.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        }

        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        AppendEntryReturns(s, operation);
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        if (aggregate.Versioned)
        {
            s.Append("global::Rask.Values.RowVersion version, ");
        }

        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        ").Append(RunCall(aggregate, operation, aggregate.Versioned ? "version" : "null")).AppendLine(";");
        s.AppendLine();
    }

    // `GeneratedOperations.Run<Supply>("Distribute", rule, id!, version, __aggregate => …, cancellationToken)`: the entry's
    // one write, its arguments named as the operation's parameters and its version given as `version`.
    private static string RunCall(OperatedAggregate aggregate, Operation operation, string version, string? given = null) =>
        EntryRun(aggregate, operation, "Run", version, given);

    // The same for the entry of a request, checked by what the request was read as rather than by a version alone.
    private static string RequestRunCall(OperatedAggregate aggregate, Operation operation, string request, string? given = null) =>
        aggregate.Versioned
            ? EntryRun(aggregate, operation, "RunRequest", RequestVersion(aggregate, operation, request), given)
            : EntryRun(aggregate, operation, "Run", "null", given);

    private static string EntryRun(OperatedAggregate aggregate, Operation operation, string run, string version, string? given)
    {
        var arguments = given ?? string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");
        var s = new StringBuilder();
        s.Append("global::Rask.Data.GeneratedOperations.").Append(run).Append('<').Append(RunArguments(aggregate, operation)).Append(">(\"")
            .Append(operation.Name).Append("\", ")
            .Append(RuleReference(aggregate, operation.Rule));
        var longRun = AppendRunOptions(s, aggregate, operation, always: !string.Equals(run, "Run", StringComparison.Ordinal));
        s.Append(", id!, ").Append(version).Append(", ").Append(Self).Append(" => ").Append(call)
            .Append(longRun ? GivenArgument(operation) : "").Append(", cancellationToken)");
        return s.ToString();
    }

    // F-72: `await Fueling.Match(id, plan)` — what a job or an event handler, which read no version, calls: the
    // aggregate loaded as it now stands, so the system actor changes the latest, never a copy a person held.
    private static void AppendUnversionedEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var arguments = string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");

        s.Append("    /// <summary>Runs <c>").Append(operation.Name)
            .AppendLine("(…)</c> on the aggregate as it now stands — for a job or an event handler, which read no version: loaded, the method called on it, and saved, its rules asked, in one transaction.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        AppendEntryReturns(s, operation);
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Run<").Append(RunArguments(aggregate, operation)).Append(">(\"")
            .Append(operation.Name).Append("\", ")
            .Append(RuleReference(aggregate, operation.Rule));
        var longRun = AppendRunOptions(s, aggregate, operation);
        s.Append(", id!, null, ").Append(Self).Append(" => ").Append(call)
            .Append(longRun ? GivenArgument(operation) : "").AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // `Task` for a step that returns nothing, `Task<Supply>` for one that hands back its aggregate — the saved one.
    private static string EntryTask(OperatedAggregate aggregate, Operation operation) =>
        operation.ReturnsSelf ? TaskFqn + "<" + aggregate.FullyQualifiedName + ">" : TaskFqn;

    private static string RunArguments(OperatedAggregate aggregate, Operation operation) =>
        operation.ReturnsSelf ? aggregate.FullyQualifiedName + ", " + aggregate.FullyQualifiedName : aggregate.FullyQualifiedName;

    private static void AppendEntryReturns(StringBuilder s, Operation operation) =>
        s.AppendLine(operation.ReturnsSelf
            ? "    /// <returns>The saved aggregate, once committed: its new version set and its state remembered.</returns>"
            : "    /// <returns>A task that completes once the operation has committed.</returns>");

    // `, manyAggregates, forUpdate`: the long Run overload, for an operation that says either — or is handed ids, which only it takes.
    // True when it wrote them, so the ids (or null) follow the method.
    private static bool AppendRunOptions(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool always = false)
    {
        if (!always && operation.ManyAggregates is null && operation.ForUpdate is null && GivenIdsOf(operation) is null)
        {
            return false;
        }

        s.Append(", ").Append(CodeText.LiteralOrNull(operation.ManyAggregates)).Append(", ").Append(LockLambda(aggregate, operation.ForUpdate));
        return true;
    }

    // The private factory called through its accessor: `SupplyOperations.__Create0(null, a, b)`.
    private static string FactoryCall(OperatedAggregate aggregate, Operation operation, string accessor) =>
        operation.Call.Replace("{0}", OperationsClass(aggregate) + "." + accessor + "(null" +
                                      string.Concat(operation.Parameters.Select(static p => ", " + p.Name)) + ")");

    private static void AppendFactoryEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation, string accessor)
    {
        var call = FactoryCall(aggregate, operation, accessor);

        s.Append("    /// <summary>Builds a new <c>").Append(aggregate.Name).Append("</c> with <c>").Append(operation.Name)
            .AppendLine("(…)</c> and saves it — its rules asked — in one transaction.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("    /// <returns>The saved aggregate, its id and version set, once committed: <c>Save()</c> it again after a step of its own.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(operation.Name).Append('(');
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Build<").Append(aggregate.FullyQualifiedName)
            .Append(">(\"").Append(operation.Name).Append("\", ").Append(RuleReference(aggregate, operation.Rule))
            .Append(", ").Append(CodeText.LiteralOrNull(operation.ManyAggregates))
            .Append(", () => ").Append(call).Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // A parameter as the entry hands it on: a kept one is the form's Change applied over what is stored.
    private static string FinalArgument(OperationParameter p)
    {
        if (p.Field is not { Kept: { } kept } field)
        {
            return p.Name;
        }

        return p.Name + ".Applied(" + Self + "." + kept + ")" + (field.Clearable ? "" : "!");
    }

    // A form over a step that takes a secret, a password or a file it keeps unread hands its entry a Change of that value:
    // `Update(id, version, name, Change<UserPassword> password)`, hidden, which makes the final value off the aggregate it
    // loaded — the stored one kept, the new one set, null for a clear — and runs the step with it, as its dry run does.
    private static void AppendKeptEntries(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (!operation.Parameters.Any(static p => p.Field?.Kept is not null))
        {
            return;
        }

        var final = string.Join(", ", operation.Parameters.Select(FinalArgument));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + final + ")");
        var version = aggregate.Versioned ? "version" : "null";

        s.Append("    /// <summary>Runs <c>").Append(operation.Name)
            .AppendLine("(…)</c> as its form asks: a value it keeps unread is a change of the stored one, made final off the loaded aggregate.</summary>");
        AppendKeptParameterDocs(s, aggregate, operation);
        AppendEntryReturns(s, operation);
        AppendHidden(s);
        s.Append("    public static ").Append(EntryTask(aggregate, operation)).Append(' ').Append(operation.Name).Append('(');
        AppendKeptParameters(s, aggregate, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        ").Append(RunCall(aggregate, operation, version, final)).AppendLine(";");
        s.AppendLine();

        s.Append("    /// <summary>Tries <c>").Append(operation.Name)
            .AppendLine("(…)</c> as its form asks, on a copy of the aggregate: what it would be refused for.</summary>");
        AppendKeptParameterDocs(s, aggregate, operation);
        s.AppendLine("    /// <returns>Every failure under the field it names; empty when the operation would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(');
        AppendKeptParameters(s, aggregate, operation, tried: true);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Try<").Append(aggregate.FullyQualifiedName).Append(">(id!, ")
            .Append(version).Append(", ").Append(Self).Append(" => ").Append(call)
            .Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // The id, the version, then each parameter as the form holds it — a Change of a value it keeps unread — with no default.
    // A dry run takes no version too: a form tries the aggregate as it stands now.
    private static void AppendKeptParameters(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool tried = false)
    {
        s.Append(aggregate.IdType).Append(" id, ");
        if (aggregate.Versioned)
        {
            s.Append("global::Rask.Values.RowVersion").Append(tried ? "?" : "").Append(" version, ");
        }

        foreach (var parameter in operation.Parameters)
        {
            s.Append(FormType(parameter)).Append(' ').Append(parameter.Name).Append(", ");
        }
    }

    private static void AppendKeptParameterDocs(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        }

        foreach (var parameter in operation.Parameters)
        {
            var bare = parameter.Name.TrimStart('@');
            s.Append("    /// <param name=\"").Append(bare).Append("\">What the form gives as <c>").Append(bare).AppendLine("</c>.</param>");
        }

        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
    }

    // What a form asks while it is filled in: the operation run on a copy, nothing saved (GeneratedOperations.Try).
    private static void AppendDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool versioned = true)
    {
        // The unchecked try beside the unchecked entry: as the aggregate now stands, no version compared.
        var checks = aggregate.Versioned && versioned;
        var arguments = string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");

        s.Append("    /// <summary>Tries <c>").Append(operation.Name)
            .AppendLine("(…)</c> on a copy of the aggregate, its rules asked as a save asks them, and nothing written: what it would be refused for.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (checks)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read, or null to try it on the aggregate as it now stands.</param>");
        }

        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure under the field it names; empty when the operation would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        if (checks)
        {
            s.Append("global::Rask.Values.RowVersion? version, ");
        }

        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Try<").Append(aggregate.FullyQualifiedName).Append(">(id!, ")
            .Append(checks ? "version" : "null").Append(", ").Append(Self).Append(" => ").Append(call)
            .Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    private static void AppendFactoryDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation, string accessor)
    {
        var call = FactoryCall(aggregate, operation, accessor);

        s.Append("    /// <summary>Tries <c>").Append(operation.Name).Append("(…)</c>: the <c>").Append(aggregate.Name)
            .AppendLine("</c> built and its rules asked as a save asks them, and nothing written: what it would be refused for.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure under the field it names; empty when the factory would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(');
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.TryBuild<").Append(aggregate.FullyQualifiedName)
            .Append(">(() => ").Append(call).Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
        AppendToldDryRun(s, aggregate, operation, accessor);
    }

    private static void AppendHidden(StringBuilder s)
    {
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
    }

    // What locks the rows before the load: the aggregate's own, or one child collection's (GeneratedLocks).
    private static string LockLambda(OperatedAggregate aggregate, RowLock? rowLock) => rowLock switch
    {
        null => "null",
        { Navigation: null } => "static (key, token) => global::Rask.Data.GeneratedLocks.Row<" + aggregate.FullyQualifiedName + ">(key, token)",
        { Navigation: { } navigation, Child: { } child } =>
            "static (key, token) => global::Rask.Data.GeneratedLocks.Children<" + aggregate.FullyQualifiedName + ", " + child + ">(key, " +
            SymbolDisplay.FormatLiteral(navigation, quote: true) + ", token)",
        _ => "null",
    };

    private static void AppendParameterDocs(StringBuilder s, Operation operation)
    {
        foreach (var parameter in operation.Parameters)
        {
            s.Append("    /// <param name=\"").Append(parameter.Name.TrimStart('@')).Append("\">What <c>").Append(operation.Name)
                .AppendLine("</c> is given.</param>");
        }
    }

    private static void AppendParameters(StringBuilder s, Operation operation)
    {
        foreach (var parameter in operation.Parameters)
        {
            // No `params`: the token comes after it.
            s.Append(parameter.Type).Append(' ').Append(parameter.Name);
            if (parameter.Default is { } value)
            {
                s.Append(" = ").Append(value);
            }

            s.Append(", ");
        }
    }

    private sealed record OperatedAggregate(
        string FullyQualifiedName,
        string Name,
        string? Namespace,
        string IdType,
        bool Versioned,
        EquatableArray<Operation> Operations,
        EquatableArray<OperationProblem> Problems,
        bool Forms,
        DeleteEntry? Delete,
        bool Dialog,
        string Accessibility,
        string? Defaults,
        EquatableArray<RowType> Rows,
        EquatableArray<NamedRule> Rules)
    {
        /// <summary>The create and update its editor (<c>Driver.Editor(…)</c>) draws, and whether they share one model.</summary>
        public EditorShape Editor { get; init; } = new("", null, null, false);

        /// <summary>The app's user's own entries — <c>User.Create(name, password, …)</c> and the rest — or null for any other aggregate.</summary>
        public AccountEntry? Account { get; init; }

        /// <summary>Its generated <c>Archive</c> and <c>Restore</c>, when it declares an <c>ArchivedAt</c> and opens either; null otherwise.</summary>
        public ArchiveEntry? Archive { get; init; }

        /// <summary>Whether it is declared <c>partial</c>, so its entries' requests (<c>Supply.DistributeRequest</c>) nest in it.</summary>
        public bool Partial { get; init; }

        /// <summary>The names its own members take that end in <c>Request</c>: no request is nested under one of them.</summary>
        public EquatableArray<string> TakenNames { get; init; } = new([]);

        /// <summary>The mappings of the drafts of the app's own types its openers take.</summary>
        public EquatableArray<DraftMapping> Mappings { get; init; } = new([]);

        /// <summary>What decides which creates take many rows (<c>X.Create(rows)</c>).</summary>
        public ManyShape Many { get; init; } = new(new([]), new([]));

        /// <summary>The reason each create opener gives for writing more than one aggregate, by its name.</summary>
        public EquatableArray<NamedReason> Reasons { get; init; } = new([]);

        /// <summary>
        ///     The generated requests no public opener takes (D2): <c>CreateRequest</c> / <c>UpdateRequest</c>, written alone,
        ///     with their readers and rules, for a write the app opens later or a base call in a method of its own.
        /// </summary>
        public EquatableArray<Operation> Requests { get; init; } = new([]);
    }

    /// <summary>The reason a write gives for writing more than one aggregate (<c>manyAggregates:</c>), under its name.</summary>
    private sealed record NamedReason(string Name, string Reason);

    /// <summary>The delete entry an aggregate that can be deleted gets, with the rule its delete asks.</summary>
    private sealed record DeleteEntry(WriteRule? Rule);

    /// <summary>
    ///     The archive and restore entries an archivable aggregate gets — one for each of <c>Archive()</c> and
    ///     <c>Restore()</c> it opens — with the rule both ask.
    /// </summary>
    private sealed record ArchiveEntry(WriteRule? Rule, bool Archive, bool Restore);

    private sealed record Operation(
        string Name,
        string Call,
        WriteRule? Rule,
        EquatableArray<OperationParameter> Parameters,
        bool Factory,
        string? ManyAggregates = null,
        RowLock? ForUpdate = null,
        bool Unversioned = false,
        SymbolLocation? Location = null,
        string? ReturnType = null,
        bool Synthesized = false,
        bool ReturnsSelf = false,
        bool Account = false,
        string? Opener = null,
        string? Row = null,
        bool RequestOnly = false,
        bool Mapped = false);

    /// <summary>The rows <c>forUpdate:</c> locks: the aggregate's own (no navigation), or one child collection's.</summary>
    private sealed record RowLock(string? Navigation, string? Child);

    /// <summary>One parameter of an operation: <paramref name="Given" /> is what it adds to the entry's GivenIds, or null.</summary>
    private sealed record OperationParameter(string Type, string Name, string? Default, FormField? Field, string? Given = null, FormField? Plain = null);

    // What the operation's request holds for the parameter: its form field, or — for a value no form field holds, such as a
    // record of several values that derives from no Value — the value as it is (FormField.Plain), so the request is still made.
    private static FormField? HeldField(OperationParameter parameter) => parameter.Field ?? parameter.Plain;

    private sealed record OperationProblem(string Id, string Method, string Clash, SymbolLocation? Location);

    /// <summary>
    ///     What is said of one write — its <c>[Authorize]</c>, or the obsolete roles <c>b.Operation(…)</c> names, and how it
    ///     runs — and where it is said (RASK214 points there).
    /// </summary>
    private sealed record NamedRoles(
        bool Constant, WriteRule? Rule, string? ManyAggregates = null, RowLock? ForUpdate = null, SymbolLocation? Location = null);
}
