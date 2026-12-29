using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK374 — a tenant scope (<c>Tenant.Use(id)</c>, <c>tenant.Use()</c>, <c>Tenant.Across()</c>, <c>Tenant.None()</c>)
///     that can outlive the work it was opened for.
/// </summary>
/// <remarks>
///     <para>
///         A tenant scope is ambient: it rides the flow, and everything started inside it inherits it. A scope that is
///         stored, returned or handed on ends wherever its holder happens to dispose it — or never — and work started
///         inside one and not awaited (<c>_ = Send();</c>, a <c>Task.Run</c> left running) keeps it after the block has
///         ended. Either is how a job's <c>Tenant.Across()</c> reaches a user's page and shows them another customer's rows.
///     </para>
///     <para>
///         So the scope is opened as the resource of a <c>using</c> block or a <c>using</c> declaration — through a
///         <c>?:</c> or a <c>??</c> when it is conditional — and nothing inside it is started and dropped. What the build
///         cannot see (a method the block calls, which fires and forgets) is reset at run time: every live session's render,
///         event and query fetch starts from the session's own tenant. An error.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TenantScopeLifetimeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK374";

    private const string RaskData = "Rask.Data";
    private const string TenantScopes = "TenantScopes";

    /// <summary>A tenant scope can outlive the work it was opened for: {0} — a tenant scope rides the flow, so it is opened in a using block or a using declaration and ends with the work it scopes.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public static class Reports
    /// {
    ///     public static async Task Build()
    ///     {
    ///         var scope = Tenant.Across();   // RASK374
    ///         await Task.Delay(1);
    ///         scope.Dispose();
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public static class Reports
    /// {
    ///     public static async Task Build()
    ///     {
    ///         using (Tenant.Across())
    ///         {
    ///             await Task.Delay(1);
    ///         }
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A tenant scope can outlive the work it was opened for",
        "{0} — a tenant scope rides the flow, so it is opened in a using block or a using declaration and ends with the work it scopes",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Tenant.Use(id), tenant.Use(), Tenant.Across() and Tenant.None() set the tenant for everything that runs in "
                     + "the flow until they are disposed, including work started inside them. A scope that is stored, returned or "
                     + "passed on, or work started inside one and not awaited, carries the tenant past the block — the way one "
                     + "customer's page comes to show another's rows.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(RaskData + "." + TenantScopes) is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.Syntax is not InvocationExpressionSyntax syntax)
        {
            return;
        }

        if (IsScope(call.TargetMethod))
        {
            if (Escape(syntax) is { } how)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, syntax.GetLocation(), "'" + syntax + "' " + how));
            }

            return;
        }

        if (IsDropped(syntax) && StartsWork(call.TargetMethod) && call.SemanticModel is { } model &&
            ScopeAround(syntax, model, context.CancellationToken) is { } scope)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                syntax.GetLocation(),
                "'" + syntax + "' is started inside '" + scope + "' and not awaited, so it keeps the scope after the block ends: "
                + "await it, or open the scope inside the work"));
        }
    }

    // How the scope gets away from a using, or null when a using holds it.
    private static string? Escape(InvocationExpressionSyntax call)
    {
        SyntaxNode node = call;
        while (node.Parent is { } parent)
        {
            if (PassesOn(parent, node))
            {
                node = parent;
                continue;
            }

            switch (parent)
            {
                case UsingStatementSyntax:
                    return null;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } }:
                    return declaration.Parent is UsingStatementSyntax ||
                           (declaration.Parent is LocalDeclarationStatementSyntax local && local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword))
                        ? null
                        : "is stored in a variable";
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax or YieldStatementSyntax:
                    return "is returned";
                case ArgumentSyntax:
                    return "is passed on";
                case AssignmentExpressionSyntax:
                    return "is stored";
                case LambdaExpressionSyntax:
                    return "is returned from a lambda";
                default:
                    return "is not held by a using";
            }
        }

        return "is not held by a using";
    }

    // A ?:, a ?? or parentheses the scope only passes through on its way to a using.
    private static bool PassesOn(SyntaxNode parent, SyntaxNode node) => parent switch
    {
        ParenthesizedExpressionSyntax => true,
        ConditionalExpressionSyntax conditional => conditional.Condition != node,
        BinaryExpressionSyntax coalesce => coalesce.IsKind(SyntaxKind.CoalesceExpression),
        _ => false,
    };

    // A call whose value is thrown away: a statement of its own, or a discard.
    private static bool IsDropped(InvocationExpressionSyntax call) =>
        call.Parent switch
        {
            ExpressionStatementSyntax => true,
            AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" } } assignment => assignment.Right == call,
            _ => false,
        };

    // A call that starts work which runs on without its caller: one that hands back a task, or queues to the pool.
    private static bool StartsWork(IMethodSymbol method) =>
        IsTask(method.ReturnType) ||
        (method.ContainingType is { Name: "ThreadPool" } pool &&
         string.Equals(pool.ContainingNamespace?.ToDisplayString(), "System.Threading", StringComparison.Ordinal) &&
         method.Name.EndsWith("QueueUserWorkItem", StringComparison.Ordinal));

    private static bool IsTask(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Task" or "ValueTask" } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "System.Threading.Tasks", StringComparison.Ordinal);

    // The tenant scope a using around the call opened, or null. A lambda or a local function is a border: what runs in it
    // runs when it is called, which is the work it was started for.
    private static InvocationExpressionSyntax? ScopeAround(SyntaxNode call, SemanticModel model, CancellationToken cancellationToken)
    {
        var inner = call;
        foreach (var outer in call.Ancestors())
        {
            switch (outer)
            {
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax
                    or AccessorDeclarationSyntax or TypeDeclarationSyntax:
                    return null;
                case UsingStatementSyntax block when block.Statement == inner && ScopeOf(Resource(block), model, cancellationToken) is { } scope:
                    return scope;
                case BlockSyntax body when DeclaredBefore(body.Statements, inner, model, cancellationToken) is { } scope:
                    return scope;
            }

            inner = outer;
        }

        return null;
    }

    private static ExpressionSyntax? Resource(UsingStatementSyntax block) =>
        block.Expression ?? block.Declaration?.Variables.FirstOrDefault()?.Initializer?.Value;

    private static InvocationExpressionSyntax? DeclaredBefore(
        SyntaxList<StatementSyntax> statements, SyntaxNode inner, SemanticModel model, CancellationToken cancellationToken)
    {
        var at = statements.IndexOf(statement => statement == inner);
        for (var i = at - 1; i >= 0; i--)
        {
            if (statements[i] is LocalDeclarationStatementSyntax declaration && declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) &&
                ScopeOf(declaration.Declaration.Variables.FirstOrDefault()?.Initializer?.Value, model, cancellationToken) is { } scope)
            {
                return scope;
            }
        }

        return null;
    }

    // The tenant scope a using's resource opens, through a ?: or a ??, or null.
    private static InvocationExpressionSyntax? ScopeOf(ExpressionSyntax? resource, SemanticModel model, CancellationToken cancellationToken) =>
        resource switch
        {
            ParenthesizedExpressionSyntax parenthesized => ScopeOf(parenthesized.Expression, model, cancellationToken),
            ConditionalExpressionSyntax conditional =>
                ScopeOf(conditional.WhenTrue, model, cancellationToken) ?? ScopeOf(conditional.WhenFalse, model, cancellationToken),
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce =>
                ScopeOf(coalesce.Left, model, cancellationToken) ?? ScopeOf(coalesce.Right, model, cancellationToken),
            InvocationExpressionSyntax invocation when model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol method &&
                                                       IsScope(method) => invocation,
            _ => null,
        };

    // Tenant.Across() and Tenant.None() (Rask.Data's TenantScopes), and the Use(…) the build writes onto the tenant.
    private static bool IsScope(IMethodSymbol method)
    {
        if (method.ContainingType is { IsExtension: true, ContainingType: { Name: TenantScopes } holder } &&
            string.Equals(holder.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal))
        {
            return method.Name is "Across" or "None";
        }

        return method.Name is "Use" && IsDisposable(method.ReturnType) && IsTenant(OwnerOf(method));
    }

    private static bool IsDisposable(ITypeSymbol type) => type.SpecialType == SpecialType.System_IDisposable ||
                                                          type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_IDisposable);

    // The type a member is called on: the one an extension block extends, else the declaring type.
    private static ITypeSymbol? OwnerOf(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true } block ? block.ExtensionParameter?.Type : method.ContainingType;

    private static bool IsTenant(ITypeSymbol? type) =>
        type?.AllInterfaces.Any(static i => i.Name is "ITenant" &&
                                           string.Equals(i.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal)) == true;
}
