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
/// caller read, asks the roles its <c>Configure</c> names, calls <c>Distribute(plan)</c> and saves, in one transaction
/// (<c>Rask.Data.GeneratedOperations</c>).
/// </summary>
/// <remarks>
/// <para>
/// The names are the CRUD ones Rails and Laravel use: the factory is <c>private static Supply Create(…)</c> and its entry
/// <c>Supply.Create(…)</c> builds, checks and saves it, handing it back; the main edit is the aggregate's own public
/// <c>Update(…)</c>, whose entry <c>Supply.Update(id, version, …)</c> exists only for an <c>IUpdatable</c> aggregate; and
/// <c>Supply.Delete(id, version)</c> only for an <c>IDeletable</c> one. Every other public step keeps its own name. What
/// the aggregate does not write has no entry, so a call to it does not compile.
/// </para>
/// <para>
/// An operation, by convention: a public instance method declared on the aggregate itself, not generic, taking no
/// <c>ref</c>/<c>out</c>/<c>in</c>, that returns <c>void</c>, <c>Task</c>, <c>ValueTask</c> or the aggregate (a
/// fluent <c>Driver Update(…)</c>). A method that returns anything else is a question, not a change, and gets none;
/// so do the conventions (<c>Validate</c>, <c>ValidateDelete</c>, <c>On</c>) and the names the writes already take.
/// </para>
/// <para>
/// A factory, by convention: a static method declared on the aggregate that returns it (or a <c>Task</c> of it). It is
/// private — the entry reaches it through an <c>[UnsafeAccessor]</c> — since one the caller can see would win the call
/// over the entry (RASK173).
/// </para>
/// <para>
/// Each operation and factory also gets <c>Supply.MayUpdate</c>: whether the signed-in principal holds one of its
/// roles (always, for one that names none), for a page to hide what it may not do.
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
    private const string UpdateName = "Update";
    private const string CreateName = "Create";

    // The name an ISharedBy aggregate's ShareWith and StopSharingWith are given roles by: b.Operation("Share", roles: …).
    private const string ShareName = "Share";
    private const string EditorDialogType = "Rask.UiEditorDialog";
    private const string RolesParameter = "roles";

    // What a write to a row every tenant shares asks when its Configure names no roles: it changes every tenant's row.
    private const string SharedRowRole = "admin";
    private const string ManyAggregatesParameter = "manyAggregates";
    private const string ForUpdateParameter = "forUpdate";
    private const string TaskFqn = "global::System.Threading.Tasks.Task";

    private const string FailuresTask =
        "global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<global::Rask.Wire.FieldFailure>>";

    // The names the writes and the conventions already take: an entry by one of them would hide a generated write. An
    // instance method is no Create (the factory is) and a factory no Update; Delete is the IDeletable entry's.
    private static readonly HashSet<string> ReservedOperations = new(StringComparer.Ordinal)
    {
        "Create", "Find", "Delete", "Save", "Model", "Validate", "ValidateDelete", "On", "Configure",
    };

    private static readonly HashSet<string> ReservedFactories = new(StringComparer.Ordinal)
    {
        "Update", "Find", "Delete", "Save", "Model", "Validate", "ValidateDelete", "On", "Configure",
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
        "A factory is not private, so its generated entry cannot be called",
        "'{0}.{1}' is a {2} factory, so a call to '{0}.{1}(…)' reaches it rather than the generated entry that saves "
        + "what it builds — make it private, and '{0}.{1}(…)' builds, checks and saves the {0} in one write",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A static method of an aggregate that returns it is its factory, and gets a public static extension "
                     + "entry of the same name that builds it, asks its roles and rules, saves it in one transaction and "
                     + "hands it back. A member the caller can see wins over an extension, so a factory that is not "
                     + "private would take every call and the entry would never run; the entry reaches a private one "
                     + "through an [UnsafeAccessor].",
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
    }

    private static OperatedAggregate? GetAggregate(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node, cancellationToken) is not INamedTypeSymbol symbol ||
            symbol.ContainingType is not null ||
            !AggregateShape.IsWritableAggregate(symbol) ||
            AggregateShape.IsInfrastructure(symbol) ||
            !AggregateShape.TryGetIdType(symbol, out var idType) ||
            idType is null or INamedTypeSymbol { IsTupleType: true })
        {
            return null;
        }

        var roles = RolesOf(symbol, ctx.SemanticModel.Compilation, cancellationToken);
        var problems = new List<OperationProblem>();
        var operations = WrittenOperations(symbol, roles, problems, ctx.SemanticModel.Compilation);

        // An aggregate that writes no Create, or says IUpdatable and writes no Update, gets one of each from what it stores.
        var defaults = DefaultsOf(symbol, roles, ctx.SemanticModel.Compilation, cancellationToken);
        if (defaults?.Create is { } create)
        {
            operations.Insert(0, create);
        }

        if (defaults?.Update is { } update)
        {
            operations.Add(update);
        }

        var delete = DeleteOf(symbol, roles, operations);
        if (operations.Count == 0 && problems.Count == 0 && delete is null)
        {
            return null;
        }

        return new OperatedAggregate(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.Name,
            symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString(),
            idType.ToDisplayString(TypeFormat),
            AggregateShape.HasVersion(symbol),
            new EquatableArray<Operation>(operations),
            new EquatableArray<OperationProblem>(problems),
            ctx.SemanticModel.Compilation.GetTypeByMetadataName(OperationFormType) is not null,
            delete,
            ctx.SemanticModel.Compilation.GetTypeByMetadataName(EditorDialogType) is not null,
            symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            defaults?.Members,
            defaults?.Rows ?? new EquatableArray<RowType>([]),
            ShareRolesOf(symbol, roles));
    }

    // The roles an ISharedBy aggregate's ShareWith and StopSharingWith ask — "" for anyone — or null for any other.
    private static string? ShareRolesOf(INamedTypeSymbol symbol, Dictionary<string, NamedRoles> roles)
    {
        if (AggregateShape.SharedByTypeOf(symbol) is null)
        {
            return null;
        }

        return roles.TryGetValue(ShareName, out var share) ? share.Roles ?? "" : SharedRowRole;
    }

    // The operations and factories the aggregate writes, each with its entry; what keeps one from it recorded in problems.
    private static List<Operation> WrittenOperations(
        INamedTypeSymbol symbol, Dictionary<string, NamedRoles> roles, List<OperationProblem> problems, Compilation compilation)
    {
        var operations = new List<Operation>();

        // Update is the IUpdatable aggregate's alone: without the marker its Update has no entry (RASK137 says add it).
        var updatable = AggregateShape.IsUpdatable(symbol);
        foreach (var method in symbol.GetMembers().OfType<IMethodSymbol>().Where(m => IsOperation(m, symbol) || IsFactory(m, symbol)))
        {
            if (!method.IsStatic && !updatable && string.Equals(method.Name, UpdateName, StringComparison.Ordinal))
            {
                continue;
            }

            if (OperationOf(method, symbol, roles, problems, compilation) is { } operation)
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
        Dictionary<string, NamedRoles> roles,
        List<OperationProblem> problems,
        Compilation compilation)
    {
        var location = SymbolLocation.From(method);
        var factory = method.IsStatic;
        // A factory the caller can see would take the entry's calls: none is generated (CrudNamesAnalyzer says RASK173).
        if (factory && method.DeclaredAccessibility != Accessibility.Private)
        {
            return null;
        }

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
            named?.Roles,
            new EquatableArray<OperationParameter>(method.Parameters.Select(p => Parameter(EntryValue.Of(p), symbol))),
            factory,
            named?.ManyAggregates,
            factory ? null : named?.ForUpdate,
            !factory && AggregateShape.HasVersion(symbol) && ReadsOneWay(method, compilation),
            location,
            factory ? method.ReturnType.ToDisplayString(TypeFormat) : null);
    }

    // Whether the entry without a version reads one way: `X.Book(id, 3)` would be the versioned entry given version 3
    // AND this one given seats 3, so an operation whose first parameter takes a number gets none.
    private static bool ReadsOneWay(IMethodSymbol method, Compilation compilation) =>
        method.Parameters.FirstOrDefault() is not { } first ||
        !compilation.ClassifyConversion(compilation.GetSpecialType(SpecialType.System_Int32), first.Type).IsImplicit;

    // An aggregate that can be deleted is deleted through an entry of its own, its roles named by nameof(Delete) —
    // roles that are no constant leave none rather than an open one (RASK172).
    private static DeleteEntry? DeleteOf(INamedTypeSymbol symbol, Dictionary<string, NamedRoles> roles, List<Operation> operations)
    {
        if (!AggregateShape.IsDeletable(symbol) || operations.Exists(static o => string.Equals(o.Name, DeleteName, StringComparison.Ordinal)))
        {
            return null;
        }

        roles.TryGetValue(DeleteName, out var named);
        return named is { Constant: false } ? null : new DeleteEntry(named?.Roles);
    }

    internal static bool IsOperation(IMethodSymbol method, INamedTypeSymbol aggregate) =>
        method is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, IsStatic: false }
        && !method.IsGenericMethod
        && !method.IsOverride
        && !method.IsImplicitlyDeclared
        && !ReservedOperations.Contains(method.Name)
        && method.Parameters.All(static p => p.RefKind == RefKind.None)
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

    // How the entry hands the method to the run, by what it returns; null for a method that returns an answer.
    private static string? CallOf(IMethodSymbol method, INamedTypeSymbol aggregate)
    {
        if (method.ReturnsVoid || SymbolEqualityComparer.Default.Equals(method.ReturnType, aggregate))
        {
            return "{ " + Self + ".{0}; return " + TaskFqn + ".CompletedTask; }";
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

    private static OperationParameter Parameter(EntryValue value, INamedTypeSymbol aggregate) =>
        new(value.Declared, Identifier(value.Name), value.EntryDefault, FieldOf(value, aggregate), GivenOf(value.Name, value.Type));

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

    // `b.Operation(x => x.M, roles: …, manyAggregates: …, forUpdate: …)` in the aggregate's own static Configure, read as
    // KeepEmpty and IsUnique are.
    private static Dictionary<string, NamedRoles> RolesOf(
        INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var named = new Dictionary<string, NamedRoles>(StringComparer.Ordinal);
        var given = new HashSet<string>(StringComparer.Ordinal);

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
                    } ||
                    NamedOperation(arguments[0].Expression, model, cancellationToken) is not { } operation)
                {
                    continue;
                }

                var roles = RolesArgument(arguments);
                var many = Named(arguments, ManyAggregatesParameter);
                var forUpdate = Named(arguments, ForUpdateParameter) ??
                                (arguments.Count > 1 && arguments[1] is { NameColon: null, Expression: LambdaExpressionSyntax } ? arguments[1] : null);
                if (roles is null && many is null && forUpdate is null)
                {
                    continue;
                }

                if (roles is not null)
                {
                    given.Add(operation);
                }

                var role = roles is null ? default : model.GetConstantValue(roles.Expression, cancellationToken);
                var reason = many is null ? default : model.GetConstantValue(many.Expression, cancellationToken);
                named[operation] = new NamedRoles(
                    (roles is null || role is { HasValue: true, Value: string or null }) &&
                    (many is null || reason is { HasValue: true, Value: string or null }),
                    role.HasValue ? role.Value as string : null,
                    reason.HasValue ? reason.Value as string : null,
                    forUpdate is null ? null : LockOf(forUpdate.Expression, symbol, model, cancellationToken));
            }
        }

        if (AggregateShape.SharedByTypeOf(symbol) is not null)
        {
            AskSharedRowRole(symbol, named, given);
        }

        return named;
    }

    // An ISharedBy aggregate's writes change every tenant's row: each operation, factory, Create, Update and Delete whose
    // Configure names no roles asks SharedRowRole.
    private static void AskSharedRowRole(INamedTypeSymbol symbol, Dictionary<string, NamedRoles> named, HashSet<string> given)
    {
        var writes = symbol.GetMembers().OfType<IMethodSymbol>()
            .Where(m => IsOperation(m, symbol) || IsFactory(m, symbol))
            .Select(static m => m.Name)
            .Concat([CreateName, UpdateName, DeleteName, ShareName]);

        foreach (var write in writes.Where(w => !given.Contains(w)))
        {
            named[write] = named.TryGetValue(write, out var stated)
                ? stated with { Roles = SharedRowRole }
                : new NamedRoles(Constant: true, SharedRowRole);
        }
    }

    // The roles argument: named, or the second one given in place — unless that is the lambda of `forUpdate: x => x.Parts`.
    internal static ArgumentSyntax? RolesArgument(SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        Named(arguments, RolesParameter) ??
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

            foreach (var problem in aggregate.Problems)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask171, problem.Location?.ToLocation(), aggregate.Name, problem.Method, problem.Clash));
            }

            if (aggregate.Operations.Count == 0 && aggregate.Delete is null)
            {
                continue;
            }

            var hint = aggregate.FullyQualifiedName.Replace("global::", "") + ".Operations.g.cs";
            context.AddSource(hint, SourceText.From(Render(aggregate), Encoding.UTF8));

            var unformed = new List<Unformed>();
            if (aggregate.Forms && RenderForms(aggregate, signatures, unformed) is { } forms)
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
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        s.AppendLine(Indented(EntryMembers(aggregate)));
        s.AppendLine("    }");
        AppendFactoryAccessors(s, aggregate);
        AppendCreateRoles(s, aggregate);
        AppendShareRoles(s, aggregate);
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
            if (operation.Factory)
            {
                var accessor = AccessorName(operation, factories++);
                AppendFactoryEntry(s, aggregate, operation, accessor);
                AppendFactoryDryRun(s, aggregate, operation, accessor);
                if (string.Equals(operation.Name, CreateName, StringComparison.Ordinal))
                {
                    AppendNew(s, aggregate, operation, accessor);
                }
            }
            else
            {
                AppendEntry(s, aggregate, operation);
                AppendAggregateEntry(s, aggregate, operation);
                if (operation.Unversioned)
                {
                    AppendUnversionedEntry(s, aggregate, operation);
                }

                AppendDryRun(s, aggregate, operation);
            }
        }

        if (aggregate.Delete is { } delete)
        {
            AppendDelete(s, aggregate, delete);
            AppendAggregateDelete(s, aggregate);
        }

        // One answer per name: overloads of an operation share its roles.
        foreach (var operation in aggregate.Operations.GroupBy(static o => o.Name, StringComparer.Ordinal).Select(static g => g.First()))
        {
            AppendMay(s, operation);
        }

        return s.ToString().TrimEnd();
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

    // The roles Create names, told to the save as well: `Supply.New(…)` then `Save()` is a Create, and asks them too.
    private static void AppendCreateRoles(StringBuilder s, OperatedAggregate aggregate)
    {
        if (aggregate.Operations.FirstOrDefault(static o => o.Factory && string.Equals(o.Name, CreateName, StringComparison.Ordinal))?.Roles is not { } roles)
        {
            return;
        }

        s.AppendLine();
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.Append("    internal static void __CreatedBy() => global::Rask.Data.GeneratedOperations.CreatedBy<").Append(aggregate.FullyQualifiedName)
            .Append(">(").Append(SymbolDisplay.FormatLiteral(roles, quote: true)).AppendLine(");");
    }

    // The roles an ISharedBy aggregate's ShareWith and StopSharingWith ask: b.Operation("Share", roles: …), else admin.
    private static void AppendShareRoles(StringBuilder s, OperatedAggregate aggregate)
    {
        if (aggregate.ShareRoles is not { } roles)
        {
            return;
        }

        s.AppendLine();
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.Append("    internal static void __SharedBy() => global::Rask.Data.GeneratedOperations.SharedBy<").Append(aggregate.FullyQualifiedName)
            .Append(">(").Append(SymbolDisplay.FormatLiteral(roles, quote: true)).AppendLine(");");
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
            // A generated default Create is written in full beside the accessors, under the same name.
            if (operation.Synthesized)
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

    // `await Supply.Delete(id, version)`: the roles of nameof(Delete) asked, then loaded and deleted in one transaction,
    // its DeletionRules() asked by the delete. Called with no version (or a db:), the generated write's Delete is meant,
    // which this one does not take, so the call still reaches it.
    private static void AppendDelete(StringBuilder s, OperatedAggregate aggregate, DeleteEntry delete)
    {
        var version = aggregate.Versioned ? "int version, " : "";
        var given = aggregate.Versioned ? "version" : "null";
        var roles = delete.Roles is { } named ? SymbolDisplay.FormatLiteral(named, quote: true) : "null";

        s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
            .AppendLine("</c> as one write: its roles asked, loaded and deleted — its DeletionRules() asked — in one transaction.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        }

        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
        s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        // With no version the token takes no default: the generated write's Delete(id, db = null, token = default) is
        // as near a call of the id alone, which the overload below takes instead.
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType).Append(" id, ").Append(version)
            .Append("global::System.Threading.CancellationToken cancellationToken").AppendLine(aggregate.Versioned ? " = default) =>" : ") =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Remove<").Append(aggregate.FullyQualifiedName).Append(">(\"Delete\", ")
            .Append(roles).Append(", id!, ").Append(given).AppendLine(", cancellationToken);");
        s.AppendLine();
        if (!aggregate.Versioned)
        {
            s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
                .AppendLine("</c> as one write: its roles asked, loaded and deleted — its DeletionRules() asked — in one transaction.</summary>");
            s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
            s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
            s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType).AppendLine(" id) =>");
            s.Append("        ").Append(aggregate.FullyQualifiedName).AppendLine(".Delete(id, global::System.Threading.CancellationToken.None);");
            s.AppendLine();
        }

        s.AppendLine("    /// <summary>Tries the delete without doing it: what its DeletionRules() and a stale version would refuse.</summary>");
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
            .Append(given).AppendLine(", cancellationToken);");
        s.AppendLine();

        AppendMay(s, new Operation(DeleteName, "", delete.Roles, new EquatableArray<OperationParameter>([]), Factory: false));
    }

    // `Supply.New(…)`: the private Create run and nothing saved — Rails' `new` beside `create`; Save() inserts it.
    private static void AppendNew(StringBuilder s, OperatedAggregate aggregate, Operation operation, string accessor)
    {
        s.Append("    /// <summary>Builds a new <c>").Append(aggregate.Name)
            .AppendLine("</c> with <c>Create(…)</c> and saves nothing: its steps run on it in memory, and <c>Save()</c> inserts it — its roles and rules asked then.</summary>");
        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <returns>The new aggregate, not yet stored.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(operation.ReturnType).Append(" New(")
            .Append(string.Join(", ", operation.Parameters.Select(static p => p.Type + " " + p.Name + (p.Default is { } value ? " = " + value : "")))).Append(") =>");
        s.AppendLine();
        s.Append("        ").Append(OperationsClass(aggregate)).Append('.').Append(accessor).Append("(null")
            .Append(string.Concat(operation.Parameters.Select(static p => ", " + p.Name))).AppendLine(");");
        s.AppendLine();
    }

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
        s.AppendLine("    /// <returns>A task that completes once the operation has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(operation.Name).Append('(').Append(aggregate.FullyQualifiedName)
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

    // `Supply.Delete(supply)`: the aggregate in hand deleted by its id, at the version it was read at.
    private static void AppendAggregateDelete(StringBuilder s, OperatedAggregate aggregate)
    {
        var self = AggregateParameter(aggregate, null);
        s.Append("    /// <summary>Deletes the <c>").Append(aggregate.Name)
            .AppendLine("</c> given as one write, by its id at the version it was read at.</summary>");
        s.Append("    /// <param name=\"").Append(self.TrimStart('@')).AppendLine("\">The aggregate as it was read.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
        s.AppendLine("    /// <returns>A task that completes once the delete has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.FullyQualifiedName).Append(' ').Append(self)
            .AppendLine(", global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).Append(".Delete(").Append(self).Append(".Id, ")
            .Append(aggregate.Versioned ? self + ".Version, " : "").AppendLine("cancellationToken);");
        s.AppendLine();
    }

    private static void AppendEntry(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var arguments = string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");

        s.Append("    /// <summary>Runs <c>").Append(operation.Name)
            .AppendLine("(…)</c> as one write: the aggregate loaded, the method called on it, and saved — its rules asked — in one transaction.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        }

        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("    /// <returns>A task that completes once the operation has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        if (aggregate.Versioned)
        {
            s.Append("int version, ");
        }

        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Run<").Append(aggregate.FullyQualifiedName).Append(">(\"")
            .Append(operation.Name).Append("\", ")
            .Append(RolesLiteral(operation));
        var longRun = AppendRunOptions(s, aggregate, operation);
        s.Append(", id!, ").Append(aggregate.Versioned ? "version" : "null").Append(", ").Append(Self).Append(" => ").Append(call)
            .Append(longRun ? GivenArgument(operation) : "").AppendLine(", cancellationToken);");
        s.AppendLine();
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
        s.AppendLine("    /// <returns>A task that completes once the operation has committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(' ').Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Run<").Append(aggregate.FullyQualifiedName).Append(">(\"")
            .Append(operation.Name).Append("\", ")
            .Append(RolesLiteral(operation));
        var longRun = AppendRunOptions(s, aggregate, operation);
        s.Append(", id!, null, ").Append(Self).Append(" => ").Append(call)
            .Append(longRun ? GivenArgument(operation) : "").AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // `, manyAggregates, forUpdate`: the long Run overload, for an operation that says either — or is handed ids, which only it takes.
    // True when it wrote them, so the ids (or null) follow the method.
    private static bool AppendRunOptions(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (operation.ManyAggregates is null && operation.ForUpdate is null && GivenIdsOf(operation) is null)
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
            .Append(">(\"").Append(operation.Name).Append("\", ").Append(RolesLiteral(operation))
            .Append(", ").Append(CodeText.LiteralOrNull(operation.ManyAggregates))
            .Append(", () => ").Append(call).Append(GivenArgument(operation)).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // What a form asks while it is filled in: the operation run on a copy, nothing saved (GeneratedOperations.Try).
    private static void AppendDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var arguments = string.Join(", ", operation.Parameters.Select(static p => p.Name));
        var call = operation.Call.Replace("{0}", operation.Name + "(" + arguments + ")");

        s.Append("    /// <summary>Tries <c>").Append(operation.Name)
            .AppendLine("(…)</c> on a copy of the aggregate, its rules asked as a save asks them, and nothing written: what it would be refused for.</summary>");
        s.AppendLine("    /// <param name=\"id\">The id of the aggregate.</param>");
        if (aggregate.Versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read.</param>");
        }

        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>Every failure under the field it names; empty when the operation would go through.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(')
            .Append(aggregate.IdType).Append(" id, ");
        if (aggregate.Versioned)
        {
            s.Append("int version, ");
        }

        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        global::Rask.Data.GeneratedOperations.Try<").Append(aggregate.FullyQualifiedName).Append(">(id!, ")
            .Append(aggregate.Versioned ? "version" : "null").Append(", ").Append(Self).Append(" => ").Append(call)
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
    }

    private static void AppendHidden(StringBuilder s)
    {
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
    }

    private static void AppendMay(StringBuilder s, Operation operation)
    {
        s.Append("    /// <summary>Whether the signed-in principal may run <c>").Append(operation.Name)
            .AppendLine("(…)</c>: holds one of the roles its <c>Configure</c> names, or any principal when it names none.</summary>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static bool May").Append(operation.Name).Append(" => ")
            .Append(operation.Roles is null ? "true" : "global::Rask.Data.GeneratedOperations.Admits(" + RolesLiteral(operation) + ")")
            .AppendLine(";");
        s.AppendLine();
    }

    private static string RolesLiteral(Operation operation) => CodeText.LiteralOrNull(operation.Roles);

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
        string? ShareRoles);

    /// <summary>The delete entry an aggregate that can be deleted gets, with the roles its Configure names.</summary>
    private sealed record DeleteEntry(string? Roles);

    private sealed record Operation(
        string Name,
        string Call,
        string? Roles,
        EquatableArray<OperationParameter> Parameters,
        bool Factory,
        string? ManyAggregates = null,
        RowLock? ForUpdate = null,
        bool Unversioned = false,
        SymbolLocation? Location = null,
        string? ReturnType = null,
        bool Synthesized = false);

    /// <summary>The rows <c>forUpdate:</c> locks: the aggregate's own (no navigation), or one child collection's.</summary>
    private sealed record RowLock(string? Navigation, string? Child);

    /// <summary>One parameter of an operation: <paramref name="Given" /> is what it adds to the entry's GivenIds, or null.</summary>
    private sealed record OperationParameter(string Type, string Name, string? Default, FormField? Field, string? Given = null);

    private sealed record OperationProblem(string Id, string Method, string Clash, SymbolLocation? Location);

    private sealed record NamedRoles(bool Constant, string? Roles, string? ManyAggregates = null, RowLock? ForUpdate = null);
}
