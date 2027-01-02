using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using static Rask.Generators.ComponentSymbols;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK384 — a component writes a member of its own, or calls <c>StateHasChanged()</c>, after
///     <c>await x.ConfigureAwait(false)</c>.
///     <para>
///         Between two awaits a handler or a hook has the page to itself. <c>ConfigureAwait(false)</c> gives that up for the
///         rest of the method: what follows runs beside the page's repaints, which can draw one of two fields written
///         together. Told at the <c>ConfigureAwait</c>, which is what to take away. Code already off the page on purpose — a
///         lambda handed to <c>Task.Run</c> — is left alone, and so is an <c>await using</c>, whose await comes as the scope
///         ends.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LeftThePageAnalyzer : DiagnosticAnalyzer
{
    private const string RaskCoreAssembly = "Rask.Core";

    // ConfigureAwaitOptions.ContinueOnCapturedContext.
    private const int StaysOnTheContext = 1;

    /// <summary>RASK384: A component's state is changed after ConfigureAwait(false).</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Counter : Component
    /// {
    ///     private int _count;
    ///     private bool _saving = true;
    ///
    ///     private async Task Save()
    ///     {
    ///         var saved = await Task.FromResult(1).ConfigureAwait(false);   // RASK384
    ///         _count = saved;
    ///         _saving = false;
    ///     }
    ///
    ///     protected override Component? Render() => P[$"{_count}"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Counter : Component
    /// {
    ///     private int _count;
    ///     private bool _saving = true;
    ///
    ///     private async Task Save()
    ///     {
    ///         var saved = await Task.FromResult(1);
    ///         _count = saved;
    ///         _saving = false;
    ///     }
    ///
    ///     protected override Component? Render() => P[$"{_count}"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask384 = new(
        "RASK384",
        "A component's state is changed after ConfigureAwait(false)",
        "{0} after ConfigureAwait(false), so beside this component's repaints: the page can be drawn halfway through the "
        + "change; await without it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        "A handler or a lifecycle hook has the page to itself between two awaits. After ConfigureAwait(false) the rest of "
        + "the method runs beside the page's repaints, which can draw one of two members written together.",
        DiagnosticHelp.Link("RASK384"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask384);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Rask.Core's own components take the page's turn themselves where they write more than one member (PageTurn).
            if (!string.Equals(start.Compilation.AssemblyName, RaskCoreAssembly, StringComparison.Ordinal)
                && start.Compilation.GetTypeByMetadataName(ComponentFullName) is { } component)
            {
                start.RegisterOperationAction(ctx => Analyze(ctx, component), OperationKind.Invocation);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol component)
    {
        var configured = (IInvocationOperation)context.Operation;
        if (!LeavesThePage(configured)
            || !InheritsFromOrIs(context.ContainingSymbol.ContainingType, component)
            || AwaitOf(configured) is not { } awaited
            || FunctionAround(configured) is not { } function)
        {
            return;
        }

        foreach (var operation in Own(function))
        {
            if (ChangeIn(operation, component) is { } change && Reaches(awaited, operation.Syntax, function.Syntax))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask384, NameOf(configured), change));
                return;
            }
        }
    }

    // `x.ConfigureAwait(false)`, or with options that do not say ContinueOnCapturedContext.
    private static bool LeavesThePage(IInvocationOperation call) =>
        string.Equals(call.TargetMethod.Name, "ConfigureAwait", StringComparison.Ordinal)
        && call.Arguments.LastOrDefault()?.Value.ConstantValue is { HasValue: true, Value: { } said }
        && said switch
        {
            bool stays => !stays,
            int options => (options & StaysOnTheContext) == 0,
            _ => false,
        };

    // The word itself, not the whole chain before it: what the quick-fix takes away.
    private static Location NameOf(IInvocationOperation call) =>
        call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { } name } }
            ? name.GetLocation()
            : call.Syntax.GetLocation();

    // What the method goes on after: the await of it, or the stream an `await foreach` reads.
    private static SyntaxNode? AwaitOf(IInvocationOperation configured)
    {
        var parent = configured.Parent;
        while (parent is IConversionOperation or IParenthesizedOperation)
        {
            parent = parent.Parent;
        }

        return parent switch
        {
            IAwaitOperation awaited => awaited.Syntax,
            IForEachLoopOperation { IsAsynchronous: true } => configured.Syntax,
            _ => null,
        };
    }

    // The method, lambda or local function the await is in; null when code around it is off the page already.
    private static IOperation? FunctionAround(IOperation operation)
    {
        IOperation? nearest = null;
        var root = operation;
        for (var op = operation.Parent; op is not null; op = op.Parent)
        {
            root = op;
            if (op is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                nearest ??= op;
                if (IsHandedToTheThreadPool(op))
                {
                    return null;
                }
            }
        }

        return nearest ?? root;
    }

    // `Task.Run(async () => …)`, `Task.Factory.StartNew(…)`.
    private static bool IsHandedToTheThreadPool(IOperation function)
    {
        var op = function.Parent;
        while (op is IDelegateCreationOperation or IConversionOperation or IArgumentOperation)
        {
            op = op.Parent;
        }

        return op is IInvocationOperation { TargetMethod: { Name: "Run" or "StartNew", ContainingType.Name: "Task" or "TaskFactory" } };
    }

    // What the function itself does, in order, without the functions written in it.
    private static IEnumerable<IOperation> Own(IOperation function)
    {
        foreach (var child in function.ChildOperations)
        {
            if (child is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                continue;
            }

            yield return child;
            foreach (var inner in Own(child))
            {
                yield return inner;
            }
        }
    }

    // What the operation changes of the component itself, as the message says it; null when it changes nothing of it.
    private static string? ChangeIn(IOperation operation, INamedTypeSymbol component) => operation switch
    {
        IAssignmentOperation assignment => Written(assignment.Target),
        IIncrementOrDecrementOperation step => Written(step.Target),
        IInvocationOperation { TargetMethod: { Name: "StateHasChanged", Parameters.IsEmpty: true } method, Instance: IInstanceReferenceOperation }
            when InheritsFromOrIs(method.ContainingType, component) => "StateHasChanged() is called",
        _ => null,
    };

    private static string? Written(IOperation target) => target switch
    {
        // Not an object initializer's member, whose instance is the object being made.
        IMemberReferenceOperation
        {
            Instance: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance },
            Member: IFieldSymbol or IPropertySymbol,
        } own =>
            "'" + own.Member.Name + "' is written",
        ITupleOperation tuple => tuple.Elements.Select(Written).FirstOrDefault(static said => said is not null),
        _ => null,
    };

    // Whether the change can run once the await has come back.
    private static bool Reaches(SyntaxNode awaited, SyntaxNode change, SyntaxNode function)
    {
        // `_rows = await Read().ConfigureAwait(false)`.
        if (change.Span.Contains(awaited.Span))
        {
            return true;
        }

        if (change.SpanStart > awaited.SpanStart)
        {
            var shared = awaited.Ancestors().First(a => a.Span.Contains(change.Span));
            if (!AreOtherBranches(shared, awaited, change)
                && (IsWhereATryEnds(shared, change) || !Returns(awaited, shared)))
            {
                return true;
            }
        }

        // Written before the await, and run again by the next pass of a loop around both.
        return change.Ancestors()
            .TakeWhile(a => a != function)
            .Any(a => IsLoop(a) && a.Span.Contains(awaited.Span) && !Returns(awaited, a));
    }

    private static bool AreOtherBranches(SyntaxNode shared, SyntaxNode awaited, SyntaxNode change)
    {
        static bool In(SyntaxNode? branch, SyntaxNode node) => branch is not null && branch.Span.Contains(node.Span);

        return shared switch
        {
            IfStatementSyntax choice => In(choice.Statement, awaited) && In(choice.Else, change),
            ConditionalExpressionSyntax choice => In(choice.WhenTrue, awaited) && In(choice.WhenFalse, change),
            SwitchStatementSyntax choice => choice.Sections.Any(section => In(section, awaited)),
            SwitchExpressionSyntax choice => choice.Arms.Any(arm => In(arm, awaited)),
            _ => false,
        };
    }

    // In a try's catch or finally, which run however the try is left.
    private static bool IsWhereATryEnds(SyntaxNode shared, SyntaxNode change) =>
        shared is TryStatementSyntax tried && !tried.Block.Span.Contains(change.Span);

    // Whether what follows the await, up to `end`, always leaves the method.
    private static bool Returns(SyntaxNode awaited, SyntaxNode end)
    {
        for (var node = awaited; node != end && node.Parent is { } parent; node = parent)
        {
            if (IsExit(node)
                || (node is StatementSyntax && parent != end && StatementsOf(parent).Any(s => s.SpanStart > node.SpanStart && IsExit(s))))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExit(SyntaxNode node) => node is ReturnStatementSyntax or ThrowStatementSyntax;

    private static SyntaxList<StatementSyntax> StatementsOf(SyntaxNode node) => node switch
    {
        BlockSyntax block => block.Statements,
        SwitchSectionSyntax section => section.Statements,
        _ => default,
    };

    private static bool IsLoop(SyntaxNode node) =>
        node is WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax;
}
