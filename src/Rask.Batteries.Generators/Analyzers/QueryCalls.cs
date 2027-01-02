using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     What the query rules and the query-site generator ask of code in a component: which call is a
///     <c>Query(…)</c> or a <c>Command(…)</c>, which call reads data, which writes it, and which aggregates a read
///     reaches.
/// </summary>
internal static class QueryCalls
{
    private const string Core = "Rask.Core";

    // The static members of an aggregate that write: the generated defaults, and the form helpers that run them.
    private static readonly HashSet<string> Writes = new(StringComparer.Ordinal)
    {
        "Create", "Update", "Delete", "Save", "Validate", "ValidateDelete",
    };

    /// <summary>Whether <paramref name="type" /> derives from <c>Rask.Core.Component</c>.</summary>
    internal static bool IsComponent(ITypeSymbol? type) => type is INamedTypeSymbol named && CqrsDispatchGenerator.IsComponent(named);

    /// <summary>
    ///     <c>Query(…)</c>, declared on <c>Rask.Core.Component</c> and handed the read first — not the framework's own
    ///     overload that is handed a site.
    /// </summary>
    internal static bool IsQuery(IMethodSymbol method) =>
        IsComponentMember(method, "Query") && method.Parameters.FirstOrDefault()?.Type.TypeKind == TypeKind.Delegate;

    /// <summary>
    ///     The framework's own UI assemblies run queries on its internal overloads (the work feed): no rule and no
    ///     registration is about them.
    /// </summary>
    internal static bool IsFramework(Compilation compilation) =>
        compilation.AssemblyName is "Rask.Core" or "Rask.Old";

    /// <summary><c>Command(…)</c>, declared on <c>Rask.Core.Component</c>.</summary>
    internal static bool IsCommand(IMethodSymbol method) => IsComponentMember(method, "Command");

    /// <summary><c>Rask.Core.Query&lt;T&gt;</c>.</summary>
    internal static bool IsQueryType(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Query", Arity: 1 } named && InCore(named);

    /// <summary><c>Rask.Core.Command</c>, <c>Command&lt;TArg&gt;</c>, <c>Command&lt;TArg, TResult&gt;</c>.</summary>
    internal static bool IsCommandType(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Command" } named && InCore(named);

    /// <summary><c>query.On&lt;E&gt;(…)</c>: a query naming an event it reads again on.</summary>
    internal static bool IsOn(IMethodSymbol method) =>
        method is { Name: "On", Arity: 1 } && IsQueryType(method.ContainingType);

    /// <summary>The lambda a <c>Query(…)</c> or <c>Command(…)</c> was handed, or null when it was handed something else.</summary>
    internal static IAnonymousFunctionOperation? LambdaOf(IInvocationOperation call) =>
        call.Arguments.FirstOrDefault() is { Value: var value } && Unwrap(value) is IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda }
            ? lambda
            : null;

    /// <summary>
    ///     Whether <paramref name="call" /> reads data: a read-face terminal (<c>Page</c>, <c>Count</c>, <c>First</c>, …),
    ///     an aggregate's <c>Find</c>/<c>FindOrDefault</c>/<c>Choice</c>, or a read face awaited.
    /// </summary>
    internal static bool IsDataRead(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (IsReadFace(method.ContainingType) || (method.IsExtensionMethod && IsReadFace(method.Parameters.FirstOrDefault()?.Type)))
        {
            return ReturnsWork(method);
        }

        return OwnerOf(method) is { } owner && AggregateShape.IsEntity(owner) && method.IsStatic && ReturnsWork(method) && !IsWrite(owner, method);
    }

    /// <summary><c>await Driver.Where(…)</c>: a read face awaited is read.</summary>
    internal static bool IsDataRead(IAwaitOperation awaited) => IsReadFace(awaited.Operation.Type);

    /// <summary>Whether <paramref name="call" /> writes: an entry, a generated write, or an aggregate's own method.</summary>
    internal static bool IsDataWrite(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (OwnerOf(method) is not { } owner || !AggregateShape.IsEntity(owner))
        {
            return false;
        }

        return method.IsStatic ? IsWrite(owner, method) : IsAggregateOperation(call) is not null;
    }

    /// <summary>
    ///     The aggregate whose own method <paramref name="call" /> runs on an instance — <c>driver.Rename(…)</c> — when that
    ///     method has a generated entry; null for anything else.
    /// </summary>
    internal static INamedTypeSymbol? IsAggregateOperation(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (method.IsStatic || method.MethodKind != MethodKind.Ordinary || call.Instance is null ||
            method.ContainingType is not { } owner || !AggregateShape.IsAggregate(owner) ||
            method.DeclaringSyntaxReferences.Length == 0)
        {
            return null;
        }

        return OperationEntries.Named(owner, method.Name).Any() ? owner : null;
    }

    /// <summary>
    ///     The aggregates <paramref name="operation" /> reads: every entity its expressions are typed by, and the entity of
    ///     every read face (<c>DriverRead</c> → <c>Driver</c>), so a navigation (<c>d.Company.Name</c>) counts.
    /// </summary>
    internal static void CollectReads(IOperation operation, Compilation compilation, HashSet<INamedTypeSymbol> into)
    {
        foreach (var part in operation.DescendantsAndSelf())
        {
            Collect(part.Type, compilation, into, 0);
            if (part is IInvocationOperation { TargetMethod: var method })
            {
                Collect(OwnerOf(method), compilation, into, 0);
            }
        }
    }

    /// <summary>
    ///     A lambda that runs where it is written, before the call it is handed to returns: an argument of a LINQ-to-objects
    ///     operator (<c>stands.Select(p =&gt; …)</c>) or of a list's own <c>ConvertAll</c>/<c>ForEach</c>/<c>Find</c>/<c>Exists</c> — not a
    ///     handler, a query or anything else kept to run later.
    /// </summary>
    internal static bool RunsInPlace(IDelegateCreationOperation creation)
    {
        IOperation? parent = creation.Parent;
        while (parent is IConversionOperation)
        {
            parent = parent.Parent;
        }

        if (parent is not IArgumentOperation { Parent: IInvocationOperation { TargetMethod: var method } })
        {
            return false;
        }

        var owner = (method.ReducedFrom ?? method).ContainingType;
        var ns = owner?.ContainingNamespace?.ToDisplayString();
        return (owner is { Name: "Enumerable" or "MemoryExtensions" } && string.Equals(ns, "System.Linq", StringComparison.Ordinal)) ||
               (owner is { Name: "List" or "Array" } && method.Name is "ConvertAll" or "ForEach" or "Find" or "FindAll" or "Exists" or "TrueForAll" &&
                ns is "System.Collections.Generic" or "System");
    }

    /// <summary>The type a call is made on: the type an extension block extends, else the declaring type.</summary>
    internal static INamedTypeSymbol? OwnerOf(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol extended } ? extended : method.ContainingType;

    /// <summary>Through implicit conversions.</summary>
    internal static IOperation Unwrap(IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true, Operand: var operand })
        {
            operation = operand;
        }

        return operation;
    }

    private static void Collect(ITypeSymbol? type, Compilation compilation, HashSet<INamedTypeSymbol> into, int depth)
    {
        if (type is not INamedTypeSymbol named || depth > 4)
        {
            return;
        }

        if (AggregateShape.IsEntity(named) && named.DeclaringSyntaxReferences.Length > 0)
        {
            into.Add(named.OriginalDefinition);
        }
        else if (EntityOfReadFace(named, compilation) is { } entity)
        {
            into.Add(entity);
        }

        foreach (var argument in named.TypeArguments)
        {
            Collect(argument, compilation, into, depth + 1);
        }
    }

    // `DriverRead` is the read face of `Driver`, declared beside it.
    private static INamedTypeSymbol? EntityOfReadFace(INamedTypeSymbol type, Compilation compilation)
    {
        if (type.ContainingType is not null || type.Name.Length <= ReadFaceName.Suffix.Length ||
            !type.Name.EndsWith(ReadFaceName.Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = type.Name.Substring(0, type.Name.Length - ReadFaceName.Suffix.Length);
        var holder = type.ContainingNamespace;
        var entity = holder?.GetTypeMembers(name).FirstOrDefault(static t => AggregateShape.IsEntity(t));
        return entity is { DeclaringSyntaxReferences.Length: > 0 } && compilation.Assembly.Equals(entity.ContainingAssembly, SymbolEqualityComparer.Default)
            ? entity
            : null;
    }

    private static bool IsWrite(INamedTypeSymbol owner, IMethodSymbol method) =>
        Writes.Contains(method.Name) || method.Name.StartsWith("DryRun", StringComparison.Ordinal) ||
        (AggregateShape.IsAggregate(owner) && OperationEntries.Named(owner, method.Name).Any());

    private static bool IsReadFace(ITypeSymbol? type) =>
        type is INamedTypeSymbol named &&
        string.Equals(named.OriginalDefinition.ContainingNamespace?.ToDisplayString(), "Rask.Data", System.StringComparison.Ordinal) &&
        named.Name is "ModelQuery" or "Projection";

    // A read runs when its task does: Task, ValueTask, an async stream.
    private static bool ReturnsWork(IMethodSymbol method) =>
        method.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask" or "IAsyncEnumerable" or "TaskAwaiter" };

    private static bool IsComponentMember(IMethodSymbol method, string name) =>
        string.Equals(method.Name, name, StringComparison.Ordinal) &&
        method.ContainingType is { Name: "Component" } type && InCore(type);

    private static bool InCore(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), Core, StringComparison.Ordinal);
}
