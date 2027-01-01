using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK316 — a query reads a member of a code (<c>OrderBy(x =&gt; x.PackageType.Name)</c>), which lives in the code, not
///     in the database.
/// </summary>
/// <remarks>
///     A column holds a code's stored value and nothing else: its <c>Name</c>, its <c>Code</c>, whether it is retired and
///     any data the record carries are the code's, in memory. A query compares and orders by the code itself
///     (<c>x.PackageType == PackageType.Box</c>, <c>OrderBy(x =&gt; x.PackageType)</c>, <c>codes.Contains(x.PackageType)</c>), which is
///     its column. "In a query" is inside a lambda that becomes an expression tree — every LINQ provider's, Rask's reads
///     and EF Core's alike; a lambda over rows already read is a delegate and reads the name in memory.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CodeInQueryAnalyzer : DiagnosticAnalyzer
{
    private const string ExpressionNamespace = "System.Linq.Expressions";

    /// <summary>RASK316: A query reads a member of a code.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(2, "G");
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Colour Colour { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IQueryable<Product> ByColour(IQueryable<Product> products) =>
    ///         products.OrderBy(p => p.Colour.Name);   // RASK316
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(2, "G");
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Colour Colour { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IQueryable<Product> ByColour(IQueryable<Product> products) =>
    ///         products.OrderBy(p => p.Colour);
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask316 = new(
        "RASK316",
        "A query reads a member of a code",
        "'{0}' reads {1}.{2} inside a query — names live in code, not in the database: compare or order by '{3}' itself, or read the rows first and use {2} in memory",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A code (a record deriving from Rask.Values.Code or Code<TValue>) is stored as its value alone. Its Name, its "
                     + "Code, whether it is retired and any data it carries live in the code, so no database can compare, order or "
                     + "select by them. Compare and order by the code itself — x.PackageType == PackageType.Box, OrderBy(x => x.PackageType), "
                     + "codes.Contains(x.PackageType) — or read the rows and use the member in memory.",
        helpLinkUri: DiagnosticHelp.Link("RASK316"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask316);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Values.ICode") is null)
            {
                return;
            }

            // Over what the compiler has bound already, for every analyzer at once: asked of the syntax, each member access of a project was bound again.
            start.RegisterOperationAction(
                Analyze, OperationKind.PropertyReference, OperationKind.FieldReference, OperationKind.MethodReference, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var (receiver, member) = Read(context.Operation);
        if (receiver?.Type is not { } held || !AggregateShape.IsCode(held)
            || string.Equals(member, nameof(Equals), StringComparison.Ordinal)
            || AccessOf(context.Operation.Syntax) is not { } access
            || !InExpressionTree(context.Operation))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask316, access.Name.GetLocation(), access.ToString(), held.Name, member, access.Expression.ToString()));
    }

    // What is read, and of what: an extension method is read of its first argument.
    private static (IOperation? Receiver, string Member) Read(IOperation operation) => operation switch
    {
        IInvocationOperation { TargetMethod: { IsExtensionMethod: true } extension, Instance: null, Arguments: { Length: > 0 } arguments } =>
            (Written(arguments[0].Value), extension.Name),
        IInvocationOperation call => (Written(call.Instance), call.TargetMethod.Name),
        IMemberReferenceOperation { Member: { IsStatic: false } read } reference => (Written(reference.Instance), read.Name),
        _ => (null, ""),
    };

    // A code handed to what takes its base or its interface is that code still.
    private static IOperation? Written(IOperation? receiver) =>
        receiver is IConversionOperation { IsImplicit: true } converted ? Written(converted.Operand) : receiver;

    private static MemberAccessExpressionSyntax? AccessOf(SyntaxNode syntax) => syntax switch
    {
        MemberAccessExpressionSyntax access => access,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax called } => called,
        _ => null,
    };

    // Inside a lambda C# makes an expression tree of — a query's — at any depth: a lambda nested in one is part of it. One
    // handed to a method of the Rask namespace (the kit's columns, a bound field) names a member, and is no query.
    private static bool InExpressionTree(IOperation operation)
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is IAnonymousFunctionOperation && at.Parent is { Type: INamedTypeSymbol { Name: "Expression", Arity: 1 } tree } quoted
                && string.Equals(tree.ContainingNamespace?.ToDisplayString(), ExpressionNamespace, StringComparison.Ordinal))
            {
                return !HandedToTheKit(quoted);
            }
        }

        return false;
    }

    // A lambda handed to a method of Rask's own markup namespace — the kit's columns and bound controls.
    private static bool HandedToTheKit(IOperation quoted) =>
        quoted.Parent is IArgumentOperation { Parent: IInvocationOperation { TargetMethod.ContainingNamespace: { } called } }
        && string.Equals(called.ToDisplayString(), "Rask", StringComparison.Ordinal);
}
