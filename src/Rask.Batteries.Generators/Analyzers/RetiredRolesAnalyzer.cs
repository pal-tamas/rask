using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK227 — <c>b.Operation(p =&gt; p.Mark, Roles.Admin)</c>: a second argument given in place, which was the
///     operation's roles before <c>[Authorize]</c> said who may write an aggregate, and now binds to
///     <c>manyAggregates</c>. Read as a reason it would open the write it meant to close, so the build stops until the
///     argument is named — or the roles moved to <c>[Authorize]</c>, which its quick-fix does.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredRolesAnalyzer : DiagnosticAnalyzer
{
    private const string Builder = "Rask.Data.OperationBuilderExtensions";
    private const string ManyAggregates = "manyAggregates";

    internal static readonly DiagnosticDescriptor Rask224 = new(
        "RASK227",
        "An operation's second argument is given in place, where the roles once were",
        "'{0}' is given to '{1}' in place, where the roles once were; who may run it is [Authorize] now — move the roles "
        + "there, or name the argument 'manyAggregates:' if it is the reason it writes a second aggregate",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Who may write an aggregate is ASP.NET's own [Authorize]: on the aggregate, a step or a factory. "
                     + "b.Operation(x => x.M, roles: …), b.Writes(roles: …) and [WrittenBy] are gone. A second argument given "
                     + "in place, once the roles, now binds to manyAggregates and would leave the write open, so it must "
                     + "be named.",
        helpLinkUri: DiagnosticHelp.Link("RASK227"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rask224];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        if (!string.Equals(method.Name, "Operation", StringComparison.Ordinal) ||
            !string.Equals(method.ContainingType.ToDisplayString(), Builder, StringComparison.Ordinal))
        {
            return;
        }

        foreach (var argument in call.Arguments)
        {
            if (string.Equals(argument.Parameter?.Name, ManyAggregates, StringComparison.Ordinal) &&
                argument.ArgumentKind == ArgumentKind.Explicit &&
                argument.Syntax is ArgumentSyntax { NameColon: null } given)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask224, given.GetLocation(), given.Expression.ToString(), method.Name));
            }
        }
    }
}
