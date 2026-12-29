using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK299 — one row read by its id through a filter: <c>await Driver.Where(d =&gt; d.Id == id).First()</c>,
///     <c>(await Driver.Where(d =&gt; d.Id == id)).SingleOrDefault()</c>, <c>Driver.FirstOrDefault(d =&gt; d.Id == id)</c>, which
///     the read face says by itself: <c>await Driver.Single(id)</c>, <c>await Driver.SingleOrDefault(id)</c>.
/// </summary>
/// <remarks>
///     Reported where the type's read face has the <c>Single(id)</c> the fix writes — bound speculatively at the call, so
///     the id must be of the face's own id type (a <c>DriverId?</c> is not). <c>First</c> and <c>Single</c> become
///     <c>Single(id)</c>, which throws <c>NotFound</c> naming the id; the <c>…OrDefault</c> forms <c>SingleOrDefault(id)</c>.
///     The quick-fix makes the move; Fix all makes every one.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReadByIdAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The call the fix writes in place of the reported one, as text.</summary>
    public const string ReplacementProperty = "Replacement";

    internal const string Id = "RASK299";

    private const string ReadModel = "Rask.Data.IReadModel";

    /// <summary>A row read by its id can be X.Single(id): '{0}' reads one row by its id, which the read face says by itself: '{1}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task Show(OrderId id)
    ///     {
    ///         var order = await Order.Where(o => o.Id == id).First();   // RASK299
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task Show(OrderId id)
    ///     {
    ///         var order = await Order.Single(id);
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask299 = new(
        Id,
        "A row read by its id can be X.Single(id)",
        "'{0}' reads one row by its id, which the read face says by itself: '{1}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Driver.Where(d => d.Id == id).First() and (await Driver.Where(d => d.Id == id)).SingleOrDefault() read one "
                     + "row by its id. The read face says it in one call: await Driver.Single(id), which throws NotFound naming "
                     + "the id, and await Driver.SingleOrDefault(id), which answers null.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask299);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ReadModel) is { } readModel)
            {
                start.RegisterSyntaxNodeAction(c => Analyze(c, readModel), SyntaxKind.InvocationExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol readModel)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (Replacement(call, context.SemanticModel, readModel, context.CancellationToken) is not { } replacement)
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty.Add(ReplacementProperty, replacement);
        context.ReportDiagnostic(Diagnostic.Create(Rask299, call.GetLocation(), properties, call.ToString(), replacement));
    }

    // The call the read face writes for `call`, as text — `await Driver.Single(id)`, `Driver.SingleOrDefault(id, ct)` —
    // or null when `call` is no read of one row by its id.
    private static string? Replacement(
        InvocationExpressionSyntax call, SemanticModel model, INamedTypeSymbol readModel, CancellationToken cancellationToken)
    {
        if (call.Expression is not MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access ||
            Terminal(access.Name.Identifier.ValueText) is not { } terminal)
        {
            return null;
        }

        if (Read(call, access, model, readModel, cancellationToken) is not var (type, predicate, token, awaited))
        {
            return null;
        }

        if ((token is not null && !IsToken(token, model, cancellationToken)) ||
            model.GetSymbolInfo(type, cancellationToken).Symbol is not INamedTypeSymbol ||
            SameId(predicate, model, cancellationToken) is not { } id)
        {
            return null;
        }

        var written = type.WithoutTrivia() + "." + terminal + "(" + id.WithoutTrivia() + (token is null ? "" : ", " + token.WithoutTrivia()) + ")";
        if (!Binds(written, call, id, model, cancellationToken))
        {
            return null;
        }

        // `(await Driver.Where(…)).Single()` awaited the rows; the one row is awaited instead.
        if (!awaited)
        {
            return written;
        }

        return Postfixed(call) ? "(await " + written + ")" : "await " + written;
    }

    // The type, the predicate, the token and whether the rows were awaited: `Driver.Where(d => d.Id == id).First(ct)`,
    // `(await Driver.Where(d => d.Id == id)).Single()` or `Driver.FirstOrDefault(d => d.Id == id, ct)`.
    private static (ExpressionSyntax Type, LambdaExpressionSyntax Predicate, ArgumentSyntax? Token, bool Awaited)? Read(
        InvocationExpressionSyntax call, MemberAccessExpressionSyntax access, SemanticModel model, INamedTypeSymbol readModel,
        CancellationToken cancellationToken)
    {
        var arguments = call.ArgumentList.Arguments;
        if (Filtered(access.Expression) is var (where, awaited))
        {
            // The awaited rows take no token; the query's own terminal takes one.
            var most = awaited ? 0 : 1;
            return arguments.Count <= most &&
                   where.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Where" } opening &&
                   where.ArgumentList.Arguments is { Count: 1 } opened &&
                   opened[0].Expression is LambdaExpressionSyntax lambda &&
                   Opens(where, model, readModel, "ModelQuery", cancellationToken)
                ? (opening.Expression, lambda, arguments.FirstOrDefault(), awaited)
                : null;
        }

        if (arguments.Count is not (1 or 2) || arguments[0].Expression is not LambdaExpressionSyntax predicate ||
            !Opens(call, model, readModel, "Task", cancellationToken))
        {
            return null;
        }

        var token = arguments.Count == 2 ? arguments[1] : null;
        return (access.Expression, predicate, token, false);
    }

    // First and Single read the row or throw; their OrDefault forms answer null.
    private static string? Terminal(string name) => name switch
    {
        "First" or "Single" => "Single",
        "FirstOrDefault" or "SingleOrDefault" => "SingleOrDefault",
        _ => null,
    };

    // `Driver.Where(…)` the terminal is called on, or `(await Driver.Where(…))` its rows are: the opening call.
    private static (InvocationExpressionSyntax Where, bool Awaited)? Filtered(ExpressionSyntax receiver) => receiver switch
    {
        InvocationExpressionSyntax where => (where, false),
        ParenthesizedExpressionSyntax { Expression: AwaitExpressionSyntax { Expression: InvocationExpressionSyntax where } } => (where, true),
        _ => null,
    };

    // A static call on the type whose first parameter is a predicate over a read face, answering `returns` — the
    // query Where opens, or the task a terminal is.
    private static bool Opens(
        InvocationExpressionSyntax opening, SemanticModel model, INamedTypeSymbol readModel, string returns, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(opening, cancellationToken).Symbol is IMethodSymbol
        {
            IsStatic: true,
            ReturnType.Name: var answer,
            Parameters: { Length: > 0 } parameters,
        } &&
        parameters[0].Type is INamedTypeSymbol { Name: "Expression", TypeArguments: { Length: 1 } held } &&
        held[0] is INamedTypeSymbol { TypeArguments: { Length: 2 } func } &&
        func[0] is { } row &&
        string.Equals(answer, returns, StringComparison.Ordinal) &&
        row.AllInterfaces.Contains(readModel, SymbolEqualityComparer.Default);

    private static bool IsToken(ArgumentSyntax token, SemanticModel model, CancellationToken cancellationToken) =>
        token.NameColon is null or { Name.Identifier.ValueText: "cancellationToken" } &&
        model.GetTypeInfo(token.Expression, cancellationToken).Type is { Name: "CancellationToken", ContainingNamespace: { Name: "Threading", ContainingNamespace.Name: "System" } };

    // `d => d.Id == id` or `d => id == d.Id`: the id, written without the row.
    private static ExpressionSyntax? SameId(LambdaExpressionSyntax predicate, SemanticModel model, CancellationToken cancellationToken)
    {
        var parameter = predicate switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: { Count: 1 } only } => only[0].Identifier.ValueText,
            _ => null,
        };
        if (parameter is null || predicate.ExpressionBody is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression } same)
        {
            return null;
        }

        (ExpressionSyntax? key, ExpressionSyntax? id) = (null, null);
        if (IsKey(same.Left, parameter))
        {
            (key, id) = (same.Left, same.Right);
        }
        else if (IsKey(same.Right, parameter))
        {
            (key, id) = (same.Right, same.Left);
        }

        // The id is of the key's own type: a `DriverId?` or a number of another width is no argument Single(id) takes.
        return key is not null && id is not null && !Reads(id, parameter) &&
               model.GetSymbolInfo(key, cancellationToken).Symbol is IPropertySymbol property &&
               SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(id, cancellationToken).Type, property.Type)
            ? id
            : null;
    }

    private static bool IsKey(ExpressionSyntax side, string parameter) =>
        side is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: var row }, Name.Identifier.ValueText: "Id" } &&
        string.Equals(row, parameter, StringComparison.Ordinal);

    private static bool Reads(ExpressionSyntax id, string parameter) =>
        id.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(n => string.Equals(n.Identifier.ValueText, parameter, StringComparison.Ordinal));

    // Whether `Driver.Single(id)` binds where the call is written, to a method taking the id's type first: the read face
    // has it.
    private static bool Binds(string written, InvocationExpressionSyntax call, ExpressionSyntax id, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSpeculativeSymbolInfo(call.SpanStart, SyntaxFactory.ParseExpression(written), SpeculativeBindingOption.BindAsExpression).Symbol is
            IMethodSymbol { Parameters: { Length: > 0 } parameters } &&
        SymbolEqualityComparer.Default.Equals(parameters[0].Type, model.GetTypeInfo(id, cancellationToken).Type);

    // `(await X.Where(…)).Single().Name`: an await written where a member, an index or a call follows needs its parentheses.
    private static bool Postfixed(InvocationExpressionSyntax call) =>
        call.Parent is MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax or ElementAccessExpressionSyntax
            or InvocationExpressionSyntax or PostfixUnaryExpressionSyntax;
}
