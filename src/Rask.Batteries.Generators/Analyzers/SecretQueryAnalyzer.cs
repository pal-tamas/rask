using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK168 — a query compares a <c>Secret</c> column: <c>db.Set&lt;Partner&gt;().Where(p =&gt; p.ApiKey == key)</c>.
/// </summary>
/// <remarks>
///     A secret is stored as its ciphertext, which Data Protection makes anew each time it is written, so the value a query
///     sends never equals the one a row holds: the filter matches nothing, silently. Found in any expression tree — a
///     LINQ query's lambda — as an equality, an ordering, <c>Equals</c>, <c>CompareTo</c> or <c>Contains</c> over a secret.
///     A key looked up by its value is a <c>SecretToken</c>, whose hash is the same every time.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SecretQueryAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK168: A query compares a secret.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record PartnerKey(string Value) : Secret;
    ///
    /// public sealed partial class Partner : Aggregate<PartnerId>
    /// {
    ///     public PartnerKey ApiKey { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static IQueryable<Partner> With(IQueryable<Partner> q, PartnerKey key) =>
    ///         q.Where(p => p.ApiKey == key);   // RASK168
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record PartnerKey(string Value) : Secret;
    ///
    /// public sealed partial class Partner : Aggregate<PartnerId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public PartnerKey ApiKey { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static Partner? With(IQueryable<Partner> q, string name, PartnerKey key) =>
    ///         q.Where(p => p.Name == name).AsEnumerable().FirstOrDefault(p => p.ApiKey == key);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask168 = new(
        "RASK168",
        "A query compares a secret",
        "This query compares the secret '{0}', which is stored as a ciphertext made anew each time it is written — no row " +
        "would ever match: load the row by another column and compare in memory, or keep a key the app finds a row by as a SecretToken",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A value object declared from Rask.Values.Secret is encrypted at rest through the host's Data Protection "
                     + "key ring, and every encryption of the same text gives a different ciphertext. A query that "
                     + "filters, orders or joins on one is translated into SQL that compares ciphertexts, and silently finds "
                     + "nothing. A key the app must find a row by is a Rask.Auth SecretToken, stored as its hash.",
        helpLinkUri: DiagnosticHelp.Link("RASK168"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask168);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(AnalyzeBinary, OperationKind.Binary);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeBinary(OperationAnalysisContext context)
    {
        var binary = (IBinaryOperation)context.Operation;
        if (binary.OperatorKind is not (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThan or
            BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual))
        {
            return;
        }

        if (IsNull(binary.LeftOperand) || IsNull(binary.RightOperand))
        {
            return;
        }

        Report(context, SecretOf(binary.LeftOperand) ?? SecretOf(binary.RightOperand));
    }

    // `p.ApiKey != null` asks whether a row holds one, which SQL answers without the ciphertext.
    private static bool IsNull(IOperation operand) => operand.ConstantValue is { HasValue: true, Value: null };

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (invocation.TargetMethod.Name is not ("Equals" or "Contains" or "CompareTo"))
        {
            return;
        }

        var secret = (invocation.Instance is { } instance ? SecretOf(instance) : null) ??
                     invocation.Arguments.Select(static a => SecretOf(a.Value)).FirstOrDefault(static s => s is not null) ??
                     ElementSecret(invocation);
        Report(context, secret);
    }

    private static void Report(OperationAnalysisContext context, ITypeSymbol? secret)
    {
        if (secret is not null && InExpressionTree(context.Operation))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask168, context.Operation.Syntax.GetLocation(), secret.Name));
        }
    }

    // The secret an operand is, through the conversions the compiler wrapped it in.
    private static ITypeSymbol? SecretOf(IOperation operand)
    {
        while (operand is IConversionOperation { IsImplicit: true } conversion)
        {
            operand = conversion.Operand;
        }

        return operand.Type is { } type && AggregateShape.IsSecretKind(type) ? type : null;
    }

    // `keys.Contains(p.ApiKey)` over a list of secrets: the element type names it.
    private static ITypeSymbol? ElementSecret(IInvocationOperation invocation) =>
        invocation.TargetMethod.Name is "Contains" && invocation.TargetMethod.IsGenericMethod &&
        invocation.TargetMethod.TypeArguments.FirstOrDefault() is { } element && AggregateShape.IsSecretKind(element)
            ? element
            : null;

    // Inside a lambda the compiler turns into an expression tree — what a LINQ provider translates into SQL.
    private static bool InExpressionTree(IOperation operation)
    {
        for (var current = operation.Parent; current is not null; current = current.Parent)
        {
            if (current is IAnonymousFunctionOperation lambda)
            {
                return operation.SemanticModel?.GetTypeInfo(lambda.Syntax).ConvertedType is INamedTypeSymbol
                {
                    MetadataName: "Expression`1",
                    ContainingNamespace: { Name: "Expressions", ContainingNamespace: { Name: "Linq", ContainingNamespace.Name: "System" } },
                };
            }
        }

        return false;
    }
}
