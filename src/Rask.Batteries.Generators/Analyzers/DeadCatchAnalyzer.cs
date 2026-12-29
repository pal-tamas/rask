using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK298 — a <c>catch (KeyNotFoundException)</c> around an awaited Rask read or write, or a
///     <c>catch (InvalidOperationException)</c> around an awaited Rask <c>First</c> or <c>Find</c>: Rask throws
///     <c>NotFound</c> for a row that is not there, so the catch compiles and catches nothing.
/// </summary>
/// <remarks>
///     <para>
///         A Rask read or write is a static member of an aggregate or an entity (the generated <c>Find</c>, <c>Delete</c>,
///         <c>Where</c>, an operation's entry), a member of an extension block over one, or a member of <c>Rask.Data</c>
///         (<c>ModelQuery.First</c>, <c>Save</c>). Only a call the try awaits counts; a lambda or a local function in
///         the try is not walked.
///     </para>
///     <para>
///         A <c>KeyNotFoundException</c> catch is left alone when the try also reads an indexer (a dictionary's throws
///         it) or calls into <c>Rask.Auth</c> (whose accounts throw it). An <c>InvalidOperationException</c> catch is
///         left alone when the try also calls a Rask <c>Single</c> or <c>SingleOrDefault</c> (two rows throw it), or
///         anything of <c>System.Linq</c> or EF Core.
///     </para>
///     <para>A warning, an error under <c>&lt;RaskStrict&gt;</c>.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DeadCatchAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK298";

    private const string RaskData = "Rask.Data";
    private const string KeyNotFound = "KeyNotFoundException";
    private const string InvalidOperation = "InvalidOperationException";

    /// <summary>A catch Rask's reads and writes never reach: Rask throws NotFound for a row that is not there, so this catch of {0} catches nothing — delete the catch, or catch NotFound.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task<bool> Exists(OrderId id)
    ///     {
    ///         try
    ///         {
    ///             await Order.Find(id);
    ///             return true;
    ///         }
    ///         catch (InvalidOperationException)   // RASK298
    ///         {
    ///             return false;
    ///         }
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task<bool> Exists(OrderId id) => await Order.FindOrDefault(id) is not null;
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A catch Rask's reads and writes never reach",
        "Rask throws NotFound for a row that is not there, so this catch of {0} catches nothing — delete the catch, or catch NotFound",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Rask's NotFound derives from Exception, not from KeyNotFoundException, and Rask's First and Find "
                     + "throw it rather than InvalidOperationException. A catch of either around a Rask read or write "
                     + "compiles and catches nothing: the missing row reaches the page as its 404, a toast or nothing "
                     + "for a handler, which is usually what was wanted — delete the catch. Where the catch's body is "
                     + "the answer, catch NotFound. A warning; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.NotFound") is null ||
                start.Compilation.GetTypeByMetadataName("Rask.Data.ModelQuery`1") is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Try);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var attempt = (ITryOperation)context.Operation;
        var catches = attempt.Catches.Where(static c => CaughtName(c) is not null).ToList();
        if (catches.Count == 0)
        {
            return;
        }

        var body = Walk(attempt.Body).ToList();
        var awaited = body.Where(static o => o is IAwaitOperation or IForEachLoopOperation { IsAsynchronous: true })
            .SelectMany(static o => Awaited(o is IForEachLoopOperation loop ? loop.Collection : ((IAwaitOperation)o).Operation))
            .Where(static m => m is not null && IsRask(m))
            .Select(static m => m!)
            .ToList();
        if (awaited.Count == 0)
        {
            return;
        }

        var members = body.Select(Member).Where(static m => m is not null).Select(static m => m!).ToList();
        foreach (var clause in catches)
        {
            var caught = CaughtName(clause)!;
            if (Dead(caught, body, awaited, members) && clause.Syntax is CatchClauseSyntax { Declaration.Type: { } type })
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, type.GetLocation(), caught));
            }
        }
    }

    private static bool Dead(string caught, List<IOperation> body, List<ISymbol> awaited, List<ISymbol> members) =>
        string.Equals(caught, KeyNotFound, StringComparison.Ordinal)
            ? !body.Any(static o => o is IPropertyReferenceOperation { Property.IsIndexer: true } indexer && !IsRask(indexer.Property)) &&
              !members.Any(static m => Within(m.ContainingNamespace, "Rask.Auth"))
            : awaited.Any(static m => m.Name is "First" or "Find") &&
              !members.Any(static m => (IsRask(m) && m.Name is "Single" or "SingleOrDefault") ||
                                       Within(m.ContainingNamespace, "System.Linq") ||
                                       Within(m.ContainingNamespace, "Microsoft.EntityFrameworkCore"));

    // The exception a clause catches, when it is one Rask's reads and writes no longer throw for a missing row.
    private static string? CaughtName(ICatchClauseOperation clause) =>
        clause.ExceptionType switch
        {
            INamedTypeSymbol { Name: KeyNotFound, ContainingNamespace: { Name: "Generic", ContainingNamespace: { Name: "Collections", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } } => KeyNotFound,
            INamedTypeSymbol { Name: InvalidOperation, ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } => InvalidOperation,
            _ => null,
        };

    // What an await or an await foreach reaches: the members called under it, and the type awaited itself — a query
    // held in a variable or a parameter (`await query`) is Rask.Data's ModelQuery, with no call in sight.
    private static IEnumerable<ISymbol?> Awaited(IOperation awaited) =>
        Walk(awaited).Select(Member).Append(awaited.Type);

    // The member an operation calls or reads.
    private static ISymbol? Member(IOperation operation) =>
        operation switch
        {
            IInvocationOperation call => call.TargetMethod,
            IPropertyReferenceOperation property => property.Property,
            _ => null,
        };

    // A member of Rask.Data, or a static member of an entity — its own, or one of an extension block over it.
    private static bool IsRask(ISymbol member)
    {
        if (Within(member.ContainingNamespace, RaskData))
        {
            return true;
        }

        var type = member.ContainingType;
        var owner = type is { IsExtension: true, ExtensionParameter.Type: var extended } ? extended : type;
        return (member.IsStatic || type is { IsExtension: true }) && owner is not null && AggregateShape.IsEntity(owner);
    }

    private static bool Within(INamespaceSymbol? ns, string root)
    {
        var name = ns?.ToDisplayString() ?? "";
        return string.Equals(name, root, StringComparison.Ordinal) || name.StartsWith(root + ".", StringComparison.Ordinal);
    }

    // The operations under a root, a lambda's or a local function's body left out: what runs there runs later, or not
    // in this try.
    private static IEnumerable<IOperation> Walk(IOperation? root)
    {
        if (root is null)
        {
            yield break;
        }

        var pending = new Stack<IOperation>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            yield return current;
            foreach (var child in current.ChildOperations.Where(static c => c is not (IAnonymousFunctionOperation or ILocalFunctionOperation)))
            {
                pending.Push(child);
            }
        }
    }
}
