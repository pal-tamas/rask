using System;
using System.Collections.Concurrent;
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
///     RASK267 — an aggregate that belongs to a tenant and keeps it in a REQUIRED <c>TenantId</c> is written inside
///     <c>Tenant.None()</c>, which gives a new row no tenant: the save is refused at run time.
/// </summary>
/// <remarks>
///     <para>
///         Inside <c>Tenant.None()</c> a new row of a tenant's table keeps a NULL <c>TenantId</c> — an administrator, a
///         row that belongs to no tenant. A table that requires the column (<c>IsRequired()</c> in its <c>Configure</c>,
///         <c>[Required]</c> on the property, or a <c>TenantId</c> declared not nullable) cannot hold one, so the write is
///         reported where it is made: the factory entry (<c>Driver.Create(…)</c>), <c>X.Create(x)</c> and <c>x.Save()</c>,
///         lexically inside a <c>using (Tenant.None())</c> block or after a <c>using var _ = Tenant.None();</c>, with no
///         nearer <c>Tenant.Use(id)</c> or <c>Tenant.Across()</c> between them.
///     </para>
///     <para>
///         What the build cannot see — a write in a method the block calls, a <c>Configure</c> in a class of its own — is
///         refused at run time with the same sentence. An error.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TenantlessInsertAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK267";

    private const string RaskData = "Rask.Data";
    private const string TenantScopes = "TenantScopes";
    private const string ModelSet = "ModelSet";

    /// <summary>A row whose TenantId is required is written inside Tenant.None(): '{0}' is written inside {1}.None(), which gives a new row no tenant, and its TenantId is required ({2}) — open .</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>, IBelongsTo<Tenant>
    /// {
    ///     public Guid? TenantId { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Order> b) => b.Property(o => o.TenantId).IsRequired();
    /// }
    ///
    /// public static class Imports
    /// {
    ///     public static async Task Load(Order order)
    ///     {
    ///         using (Tenant.None())
    ///         {
    ///             await order.Save();   // RASK267
    ///         }
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>, IBelongsTo<Tenant>
    /// {
    ///     public Guid? TenantId { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Order> b) => b.Property(o => o.TenantId).IsRequired();
    /// }
    ///
    /// public static class Imports
    /// {
    ///     public static async Task Load(Order order, Guid tenant)
    ///     {
    ///         using (Tenant.Use(tenant))
    ///         {
    ///             await order.Save();
    ///         }
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A row whose TenantId is required is written inside Tenant.None()",
        "'{0}' is written inside {1}.None(), which gives a new row no tenant, and its TenantId is required ({2}) — open "
        + "{1}.Use(id) around the write, or leave TenantId optional when a row of no tenant is one it holds",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Inside Tenant.None() a new row of a tenant's table keeps a NULL TenantId: it belongs to no tenant, as an "
                     + "administrator does. A table whose TenantId is required — IsRequired() in its Configure, [Required], or "
                     + "a TenantId that is not nullable — cannot hold such a row, and the save is refused at run time.",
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

            // Why each aggregate's TenantId is required, or "" when it is not: read once per type, from its declaration.
            var required = new ConcurrentDictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);
            start.RegisterOperationAction(c => Analyze(c, required), OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, ConcurrentDictionary<INamedTypeSymbol, string> required)
    {
        var call = (IInvocationOperation)context.Operation;
        if (Written(call) is not { } aggregate || AggregateShape.TenantOf(aggregate) is null || AggregateShape.IsAccount(aggregate))
        {
            return;
        }

        var why = required.GetOrAdd(aggregate, type => RequiredBecause(type, context.CancellationToken));
        if (why.Length == 0 || call.SemanticModel is not { } model ||
            NoneAround(call.Syntax, model, context.CancellationToken) is not { } tenant)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, call.Syntax.GetLocation(), aggregate.Name, tenant, why));
    }

    // The aggregate a call writes a new row of: a factory's generated entry (Driver.Create(…)), or Rask.Data's
    // X.Create(x) and x.Save(). Null for any other call.
    private static INamedTypeSymbol? Written(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (OperationEntries.AggregateOf(method) is { } entered)
        {
            return IsFactory(entered, method.Name) ? entered : null;
        }

        // An opener — `Driver.Create(request)`, the aggregate's own public static Task<Driver> — inserts as an entry does.
        if (method is { IsStatic: true, ContainingType: { } owner, ReturnType: INamedTypeSymbol { Name: "Task", TypeArguments.Length: 1 } task } &&
            SymbolEqualityComparer.Default.Equals(task.TypeArguments[0], owner) && AggregateShape.IsAggregate(owner))
        {
            return owner;
        }

        return method is
        {
            Name: "Create" or "Save",
            ContainingType:
            {
                IsExtension: true,
                ExtensionParameter.Type: INamedTypeSymbol extended,
                ContainingType: { Name: ModelSet } holder,
            },
        } &&
               string.Equals(holder.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal)
            ? extended
            : null;
    }

    // An entry named after a static method of the aggregate that returns one: a factory, so the entry inserts.
    private static bool IsFactory(INamedTypeSymbol aggregate, string name) =>
        aggregate.GetMembers(name).OfType<IMethodSymbol>()
            .Any(m => m.IsStatic && (SymbolEqualityComparer.Default.Equals(m.ReturnType, aggregate) ||
                                     (m.ReturnType is INamedTypeSymbol { Name: "Task", TypeArguments.Length: 1 } task &&
                                      SymbolEqualityComparer.Default.Equals(task.TypeArguments[0], aggregate))));

    // Why the aggregate's TenantId cannot hold NULL, or "" when it can.
    private static string RequiredBecause(INamedTypeSymbol aggregate, CancellationToken cancellationToken)
    {
        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(AggregateShape.TenantColumn).OfType<IPropertySymbol>().FirstOrDefault() is not { } declared)
            {
                continue;
            }

            if (declared.Type is { IsValueType: true } and not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
            {
                return "it is declared " + declared.Type.Name + ", not " + declared.Type.Name + "?";
            }

            if (declared.GetAttributes().Any(static a => a.AttributeClass is { Name: "RequiredAttribute" }))
            {
                return "[Required]";
            }

            break;
        }

        return IsRequiredInConfigure(aggregate, cancellationToken) ? "IsRequired() in its Configure" : "";
    }

    // b.Property(x => x.TenantId).IsRequired(), b.Property("TenantId").IsRequired(true), b.Property(Columns.TenantId)…:
    // read from the aggregate's own static Configure, as written there.
    private static bool IsRequiredInConfigure(INamedTypeSymbol aggregate, CancellationToken cancellationToken) =>
        aggregate.GetMembers("Configure").OfType<IMethodSymbol>()
            .Where(static m => m.IsStatic)
            .SelectMany(static m => m.DeclaringSyntaxReferences)
            .SelectMany(reference => reference.GetSyntax(cancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Any(IsTenantIdRequired);

    private static bool IsTenantIdRequired(InvocationExpressionSyntax call) =>
        call is
        {
            Expression: MemberAccessExpressionSyntax
            {
                Name.Identifier.ValueText: "IsRequired",
                Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax property } named,
            },
        } &&
        string.Equals(property.Name.Identifier.ValueText, "Property", StringComparison.Ordinal) &&
        named.ArgumentList.Arguments.Count > 0 &&
        NamesTenantId(named.ArgumentList.Arguments[0].Expression) &&
        !call.ArgumentList.Arguments.Any(static a => a.Expression.IsKind(SyntaxKind.FalseLiteralExpression));

    // x => x.TenantId, "TenantId", Columns.TenantId.
    private static bool NamesTenantId(ExpressionSyntax argument) => argument switch
    {
        SimpleLambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax body } => IsTenantId(body.Name.Identifier.ValueText),
        LiteralExpressionSyntax { Token.ValueText: var text } => IsTenantId(text),
        MemberAccessExpressionSyntax access => IsTenantId(access.Name.Identifier.ValueText),
        _ => false,
    };

    private static bool IsTenantId(string name) => string.Equals(name, AggregateShape.TenantColumn, StringComparison.Ordinal);

    // The tenant type a Tenant.None() scope around the write is opened on (as written: "Tenant"), or null when the
    // nearest tenant scope is another one, or none is in sight. A lambda or a local function is a border: it may run
    // after the scope ends.
    private static string? NoneAround(SyntaxNode write, SemanticModel model, CancellationToken cancellationToken)
    {
        var inner = write;
        foreach (var outer in write.Ancestors())
        {
            switch (outer)
            {
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax
                    or AccessorDeclarationSyntax or TypeDeclarationSyntax:
                    return null;
                case UsingStatementSyntax block when block.Statement == inner &&
                                                     Scope(Resource(block), model, cancellationToken) is { } scope:
                    return scope.None;
                case BlockSyntax body when DeclaredBefore(body.Statements, inner, model, cancellationToken) is { } scope:
                    return scope.None;
            }

            inner = outer;
        }

        return null;
    }

    private static ExpressionSyntax? Resource(UsingStatementSyntax block) =>
        block.Expression ?? block.Declaration?.Variables.FirstOrDefault()?.Initializer?.Value;

    // The nearest `using var _ = Tenant.…();` before the statement the write is in.
    private static TenantScope? DeclaredBefore(
        SyntaxList<StatementSyntax> statements, SyntaxNode inner, SemanticModel model,
        CancellationToken cancellationToken)
    {
        var at = -1;
        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] == inner)
            {
                at = i;
                break;
            }
        }

        for (var i = at - 1; i >= 0; i--)
        {
            if (statements[i] is LocalDeclarationStatementSyntax declaration && declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) &&
                Scope(declaration.Declaration.Variables.FirstOrDefault()?.Initializer?.Value, model, cancellationToken) is { } scope)
            {
                return scope;
            }
        }

        return null;
    }

    // What a using's resource says about the tenant: None() on a tenant, Across() or a Use(…) of one, or nothing.
    private static TenantScope? Scope(ExpressionSyntax? resource, SemanticModel model, CancellationToken cancellationToken)
    {
        if (resource is not InvocationExpressionSyntax invocation ||
            model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol method)
        {
            return null;
        }

        if (IsTenantScope(method))
        {
            return new TenantScope(
                method.Name is "None" && invocation.Expression is MemberAccessExpressionSyntax access ? access.Expression.ToString() : null);
        }

        return method.Name is "Use" && IsTenant(OwnerOf(method)) ? new TenantScope(None: null) : null;
    }

    // The type a member is called on: the one an extension block extends, else the declaring type.
    private static ITypeSymbol? OwnerOf(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true } block ? block.ExtensionParameter?.Type : method.ContainingType;

    private static bool IsTenantScope(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true, ContainingType: { Name: TenantScopes } holder } &&
        string.Equals(holder.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal);

    private static bool IsTenant(ITypeSymbol? type) =>
        type?.AllInterfaces.Any(static i => i.Name is "ITenant" &&
                                           string.Equals(i.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal)) == true;

    // A tenant scope a using opens: None is the tenant type it was opened on for Tenant.None(), null for any other.
    private sealed record TenantScope(string? None);
}
