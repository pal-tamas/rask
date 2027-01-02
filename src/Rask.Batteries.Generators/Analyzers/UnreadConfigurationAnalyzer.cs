using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK165 — a configuration call the generators read from the source — <c>KeepEmpty(…)</c>, <c>Json(…)</c> — written where they cannot see it; RASK172 — the same for how an operation runs
///     (<c>Operation(x =&gt; x.M, manyAggregates: …, forUpdate: …)</c>), which its generated entry would then not do.
/// </summary>
/// <remarks>
///     The generated model, writes and read face are generated before any EF model is built, so they read these calls
///     from the entity's own static <c>Configure</c>, as written there: a member named by a lambda, a pattern that is a
///     constant. Made in a helper, another class, <c>OnModelCreating</c> or an <c>IEntityTypeConfiguration</c>, the call
///     still configures the column, but the generated code behaves as if it were never made — an empty text is
///     cleared, the read face keeps the default names.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnreadConfigurationAnalyzer : DiagnosticAnalyzer
{
    private const string Configure = "Configure";
    private const string OperationExtensions = "Rask.Data.OperationBuilderExtensions";

    /// <summary>RASK165: A configuration call the generators read is written where they cannot see it.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record VatNumber(string Value) : Text(Value, MaxLength: 13);
    ///
    /// public static class Columns
    /// {
    ///     public static void Keep(EntityTypeBuilder<Company> b) => b.KeepEmpty(c => c.Vat);   // RASK165
    /// }
    ///
    /// public sealed partial class Company : Aggregate<CompanyId>
    /// {
    ///     public VatNumber? Vat { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Company> b) => Columns.Keep(b);
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record VatNumber(string Value) : Text(Value, MaxLength: 13);
    ///
    /// public sealed partial class Company : Aggregate<CompanyId>
    /// {
    ///     public VatNumber? Vat { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Company> b) => b.KeepEmpty(c => c.Vat);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask165 = new(
        "RASK165",
        "A configuration call the generators read is written where they cannot see it",
        "'{0}' configures '{1}', but the generated code never sees it: {2} — write it directly in the static Configure of '{1}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "KeepEmpty and Json are read from the entity's own static Configure, as "
                     + "written there, because the generated model, writes and read face exist before any EF model "
                     + "is built. Anywhere else the column is still configured, but the generated code acts as if "
                     + "the call were never made.",
        helpLinkUri: DiagnosticHelp.Link("RASK165"));

    /// <summary>RASK172: How an operation runs is written where its generated entry cannot read it.</summary>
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
    ///     public static void Configure(EntityTypeBuilder<Product> b) => Lock(b);
    ///
    ///     private static void Lock(EntityTypeBuilder<Product> b) => b.Operation(p => p.Restock, forUpdate: true);   // RASK172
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
    ///     public static void Configure(EntityTypeBuilder<Product> b) => b.Operation(p => p.Restock, forUpdate: true);
    /// }
    ///     ]]></code>
    /// </example>
    // How an operation runs that its entry's generator cannot read — a lock, a second aggregate — would be left undone: an
    // error, not RASK165's warning.
    private static readonly DiagnosticDescriptor Rask172 = new(
        "RASK172",
        "How an operation runs is written where its generated entry cannot read it",
        "'{2}' says how '{0}' runs, but its generated entries never see it, so they would run without it: {1} — "
        + "write it directly in the static Configure of '{0}', the operation as a lambda and the reason as a constant",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "b.Operation(x => x.M, manyAggregates: …, forUpdate: …) is read from the aggregate's own static Configure "
                     + "where the entry Supply.M(id, version, …) is generated. Made anywhere else, or with a reason that is no "
                     + "constant, the entry would neither lock nor say why it writes a second aggregate, so the build stops "
                     + "instead; a reason that is no constant leaves no entry at all.",
        helpLinkUri: DiagnosticHelp.Link("RASK172"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask165, Rask172);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
        context.RegisterSyntaxNodeAction(AnalyzeUngenerated, SyntaxKind.InvocationExpression);
    }

    // `b.Operation<X.WeighRequest>(forUpdate: true)` over a type that is missing: why it is, when the operation it names has none.
    // Read off the syntax, as a call of a missing type is no operation to visit.
    private static void AnalyzeUngenerated(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax
                {
                    Name: GenericNameSyntax { Identifier.ValueText: "Operation", TypeArgumentList.Arguments: { Count: 1 } named },
                },
            } call ||
            context.ContainingSymbol is not IMethodSymbol { Name: Configure, IsStatic: true, ContainingType: { } aggregate } ||
            !AggregateShape.IsAggregate(aggregate) ||
            context.SemanticModel.GetTypeInfo(named[0], context.CancellationToken).Type is not (null or IErrorTypeSymbol) ||
            OperationGenerator.RequestOperation(call, aggregate, context.SemanticModel, context.CancellationToken) is not { } operation ||
            aggregate.GetMembers(operation).OfType<IMethodSymbol>().FirstOrDefault(static m => !m.IsStatic && m.DeclaredAccessibility == Accessibility.Public) is not { } method ||
            OperationGenerator.WhyNoRequest(method, aggregate) is not { } why)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask172, named[0].GetLocation(), aggregate.Name, UngeneratedRequestAnalyzer.NotGenerated(aggregate, operation, why), "Operation"));
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        if (IsRequestForm(method))
        {
            AnalyzeRequestForm(context, call);
            return;
        }

        if (Read(method) is not { } read ||
            method.Parameters.Length == 0 ||
            method.Parameters[0].Type is not INamedTypeSymbol { TypeArguments.Length: 1 } builder ||
            builder.TypeArguments[0] is not INamedTypeSymbol entity ||
            !(read is ReadCall.Operation ? AggregateShape.IsAggregate(entity) : AggregateShape.IsEntity(entity)) ||
            call.Syntax is not InvocationExpressionSyntax syntax ||
            Unseen(syntax, method, read, entity, context) is not { } why)
        {
            return;
        }

        context.ReportDiagnostic(read is ReadCall.Operation
            ? Diagnostic.Create(Rask172, syntax.GetLocation(), entity.Name, why, method.Name)
            : Diagnostic.Create(Rask165, syntax.GetLocation(), method.Name, entity.Name, why));
    }

    private enum ReadCall
    {
        KeepEmpty,
        Json,
        Operation,
    }

    // `b.Operation<X.UpdateRequest>(forUpdate: true)`: Rask.Data's request form, an extension member, whose receiver — the
    // aggregate's builder — is no parameter of the method.
    private static bool IsRequestForm(IMethodSymbol method) =>
        string.Equals(method.Name, "Operation", System.StringComparison.Ordinal) &&
        string.Equals(Outermost(method.ContainingType).ToDisplayString(), OperationExtensions, System.StringComparison.Ordinal) &&
        !method.Parameters.Any(static p => string.Equals(p.Name, "operation", System.StringComparison.Ordinal));

    private static void AnalyzeRequestForm(OperationAnalysisContext context, IInvocationOperation call)
    {
        var model = context.Operation.SemanticModel;
        if (call.Syntax is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } syntax || model is null ||
            model.GetTypeInfo(access.Expression, context.CancellationToken).Type is not INamedTypeSymbol { TypeArguments.Length: 1 } builder ||
            builder.TypeArguments[0] is not INamedTypeSymbol entity || !AggregateShape.IsAggregate(entity))
        {
            return;
        }

        if ((OutsideConfigure(syntax, entity, context) ?? UnreadRequest(syntax, entity, model, context)) is { } why)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask172, syntax.GetLocation(), entity.Name, why, "Operation"));
        }
    }

    // Why the request form, in the aggregate's Configure, is not read: a type that names no operation, a reason that is no
    // constant; null when it is read.
    private static string? UnreadRequest(
        InvocationExpressionSyntax syntax, INamedTypeSymbol entity, SemanticModel model, OperationAnalysisContext context)
    {
        var operation = OperationGenerator.RequestOperation(syntax, entity, model, context.CancellationToken);
        if (operation is null ||
            !entity.GetMembers(operation).OfType<IMethodSymbol>().Any(static m => !m.IsStatic && m.DeclaredAccessibility == Accessibility.Public))
        {
            return "its request names no operation of '" + entity.Name + "' — the generated request of one, like " + entity.Name + ".UpdateRequest";
        }

        var many = OperationGenerator.RequestArguments(syntax.ArgumentList.Arguments).Many;
        return many is not null && model.GetConstantValue(many.Expression, context.CancellationToken) is not { HasValue: true, Value: string or null }
            ? "its manyAggregates reason is not a constant"
            : null;
    }

    private static INamedTypeSymbol Outermost(INamedTypeSymbol type)
    {
        while (type.ContainingType is { } outer)
        {
            type = outer;
        }

        return type;
    }

    // Why a call is not in the entity's own static Configure, where the generators read it; null when it is.
    private static string? OutsideConfigure(InvocationExpressionSyntax call, INamedTypeSymbol entity, OperationAnalysisContext context)
    {
        var declaration = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var model = context.Operation.SemanticModel;
        return declaration is null || model?.GetDeclaredSymbol(declaration, context.CancellationToken) is not IMethodSymbol holder ||
               !holder.IsStatic || !string.Equals(holder.Name, Configure, System.StringComparison.Ordinal) ||
               !SymbolEqualityComparer.Default.Equals(holder.ContainingType.OriginalDefinition, entity.OriginalDefinition)
            ? "it is made outside that method"
            : null;
    }

    // The calls a generator reads, by the type that declares them.
    private static ReadCall? Read(IMethodSymbol method) =>
        (method.ContainingType.ToDisplayString(), method.Name, method.Parameters.Length) switch
        {
            ("Rask.Data.KeepEmptyBuilderExtensions", "KeepEmpty", _) => ReadCall.KeepEmpty,
            ("Rask.Data.JsonBuilderExtensions", "Json", _) => ReadCall.Json,
            ("Rask.Data.OperationBuilderExtensions", "Operation", _) => ReadCall.Operation,
            _ => null,
        };

    // Why the generator does not see the call, or null when it does.
    private static string? Unseen(
        InvocationExpressionSyntax call, IMethodSymbol method, ReadCall read, INamedTypeSymbol entity, OperationAnalysisContext context)
    {
        // `b.KeepEmpty(…)` passes one argument fewer than the extension declares; `KeepEmptyBuilderExtensions.KeepEmpty(b, …)` does not.
        if (call.Expression is not MemberAccessExpressionSyntax || call.ArgumentList.Arguments.Count == method.Parameters.Length)
        {
            return "it is called as a static method";
        }

        if (OutsideConfigure(call, entity, context) is { } outside)
        {
            return outside;
        }

        if (context.Operation.SemanticModel is not { } model)
        {
            return null;
        }

        var arguments = call.ArgumentList.Arguments;

        if (read == ReadCall.Operation)
        {
            if (arguments.Count == 0 || OperationGenerator.NamedOperation(arguments[0].Expression, model, context.CancellationToken) is null)
            {
                return "its operation is neither a lambda naming a method nor a constant name";
            }

            return OperationGenerator.ManyAggregatesArgument(arguments) is { } many &&
                   model.GetConstantValue(many.Expression, context.CancellationToken) is not { HasValue: true, Value: string or null }
                ? "its manyAggregates reason is not a constant"
                : null;
        }

        return arguments.Count == 0 ||
               arguments[0].Expression is not LambdaExpressionSyntax { Body: MemberAccessExpressionSyntax }
            ? "its member is not a lambda naming a property"
            : null;
    }

}
