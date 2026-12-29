using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK227 — <c>b.Operation(p =&gt; p.Mark, Roles.Admin)</c>: a second argument given in place. It was the operation's
///     roles before <c>[Authorize]</c> said who may write an aggregate, and it now binds to <c>manyAggregates</c>; read
///     as a reason it would open the write it meant to close, so the build stops until the argument is named.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PositionalManyAggregatesAnalyzer : DiagnosticAnalyzer
{
    private const string Builder = "Rask.Data.OperationBuilderExtensions";
    private const string ManyAggregates = "manyAggregates";

    /// <summary>RASK227: An operation's manyAggregates argument is given in place.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public int Stock { get; private set; }
    ///
    ///     public void Restock(int units) => Stock += units;
    ///
    ///     public static void Configure(EntityTypeBuilder<Product> b) => b.Operation(p => p.Restock, "Admin");   // RASK227
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public int Stock { get; private set; }
    ///
    ///     public void Restock(int units) => Stock += units;
    ///
    ///     public static void Configure(EntityTypeBuilder<Product> b) => b.Operation(p => p.Restock, manyAggregates: "A restock also notes its supplier");
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask227 = new(
        "RASK227",
        "An operation's manyAggregates argument is given in place",
        "'{0}' is given to '{1}' in place: name the argument — 'manyAggregates:'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A second argument of b.Operation given in place was the operation's roles once, and now binds to "
                     + "manyAggregates, the reason the operation writes more than one aggregate. Who may write an aggregate is "
                     + "[Authorize]; the reason is always named.",
        helpLinkUri: DiagnosticHelp.Link("RASK227"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rask227];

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
                context.ReportDiagnostic(Diagnostic.Create(Rask227, given.GetLocation(), given.Expression.ToString(), method.Name));
            }
        }
    }
}
