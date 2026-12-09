using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK303 — a line of an entity's <c>Configure</c> that an attribute on the member says where the member is declared:
///     <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique("…")</c> is <c>[Unique("…")]</c> on <c>Name</c>,
///     <c>b.Default(x =&gt; x.Limit, 10000)</c> is <c>[Default(10000)]</c>, <c>b.WhenReferenced("…")</c> is <c>[InUse("…")]</c>
///     on the class, <c>b.Reference(x =&gt; x.Company).WhenMissing("…")</c> is <c>[Missing("…")]</c> on <c>Company</c> and
///     <c>b.WhenMissing("…")</c> <c>[Missing("…")]</c> on the class.
/// </summary>
/// <remarks>
///     <para>
///         Reported only where the attribute makes exactly the model the line makes: a whole statement, nothing else in its
///         chain (no <c>Where</c>, <c>HasDatabaseName</c>, <c>Covering</c>), its sentence a constant an attribute can take, and
///         the member or class declared in the same file. A unique index is over one member — with the tenant's column
///         after it on an aggregate that belongs to a tenant, which <c>[Unique]</c> adds there, and alone on an aggregate with
///         no tenant column; a child's index is never reported, since a child keeps its root's tenant in a column of its own.
///     </para>
///     <para>
///         Silent in a project whose Rask.Data has no such attribute. The quick-fix (and Fix all) writes the attribute and
///         deletes the line.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MemberAttributeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK303";

    /// <summary>The diagnostic property holding the attribute to write, as written: <c>Unique(CompanyTexts.NameTaken)</c>.</summary>
    public const string AttributeProperty = "Attribute";

    private const string RaskData = "Rask.Data";
    private const string Messages = "ViolationMessageBuilderExtensions";
    private const string Tenant = "TenantId";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A Configure line an attribute on the member says",
        "'{0}' is [{1}] on {2}: write the attribute and delete the line",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "What is true of one member — it is unique, it defaults to a value, a reference to it that is not there is "
                     + "said so — is said on the member, as Rails' validates and Laravel's $attributes say it: [Unique], "
                     + "[Default(…)], [InUse(…)], [Missing(…)]. The attribute makes the same index, default and sentence, so the "
                     + "model is the same and Configure keeps only what no attribute says.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var attributes = new Attributes(
                start.Compilation.GetTypeByMetadataName("Rask.Data.UniqueAttribute"),
                start.Compilation.GetTypeByMetadataName("Rask.Data.DefaultAttribute"),
                start.Compilation.GetTypeByMetadataName("Rask.Data.InUseAttribute"),
                start.Compilation.GetTypeByMetadataName("Rask.Data.MissingAttribute"));
            if (attributes.Any)
            {
                start.RegisterOperationAction(c => Analyze(c, attributes), OperationKind.Invocation);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context, Attributes attributes)
    {
        var call = (IInvocationOperation)context.Operation;
        // A statement of its own: an arrow body's one call has no line to delete.
        if (call.Parent is not IExpressionStatementOperation { IsImplicit: false })
        {
            return;
        }

        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        var found = method.Name switch
        {
            "IsUnique" when attributes.UniqueType is not null && IsRasks(method, Messages) => Unique(call, attributes.UniqueType),
            "Default" when attributes.DefaultType is not null && IsRasks(method, "DefaultValueBuilderExtensions") => Default(call, attributes.DefaultType),
            "WhenReferenced" when attributes.InUseType is not null && IsRasks(method, Messages) => InUse(call, attributes.InUseType),
            "WhenMissing" when attributes.MissingType is not null && IsRasks(method, Messages) => Missing(call, attributes.MissingType),
            _ => null,
        };

        if (found is not { } said || Declaration(said.Holder, call.Syntax.SyntaxTree, call.Syntax, context.CancellationToken) is not { } declaration)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            call.Syntax.GetLocation(),
            new[] { declaration.GetLocation() },
            ImmutableDictionary<string, string?>.Empty.Add(AttributeProperty, said.Attribute),
            Shown(call), said.Attribute, said.Holder.Name));
    }

    // b.HasIndex(x => x.M).IsUnique("…"), or (x => new { x.M, x.TenantId }) on a tenant's type.
    private static Said? Unique(IInvocationOperation call, INamedTypeSymbol unique)
    {
        if (Text(call) is not { } text ||
            Receiver(call) is not IInvocationOperation { TargetMethod.Name: "HasIndex" } index ||
            index.TargetMethod.Parameters.Length != ReceiverCount(index) + 1 ||
            Builder(Receiver(index)) is not { } entity || !AggregateShape.IsAggregate(entity) ||
            Returned(Lambda(Argument(index, 0))) is not { } body)
        {
            return null;
        }

        // [Unique] puts the tenant's column after the member wherever the type has one: an aggregate with no TenantId is
        // indexed by the member alone. A child is left alone — it keeps its root's tenant in a column of its own, which
        // the line may or may not name.
        var tenant = AggregateShape.TenantOf(entity) is not null;
        IPropertySymbol? member = Unwrapped(body) switch
        {
            IPropertyReferenceOperation { Instance: IParameterReferenceOperation } single when !tenant && !HasTenantColumn(entity) => single.Property,
            IAnonymousObjectCreationOperation { Initializers.Length: 2 } pair when tenant &&
                Member(pair.Initializers[0]) is { } first && Member(pair.Initializers[1]) is { Name: Tenant } &&
                !string.Equals(first.Name, Tenant, StringComparison.Ordinal) => first,
            _ => null,
        };

        return member is null || HoldsSeveral(member.Type) || Has(member, unique) ? null : new Said(member, "Unique(" + text + ")");
    }

    // b.Default(x => x.M, 10000), or (x => x.M, Limit.Create(10000)): the constant as the column stores it.
    private static Said? Default(IInvocationOperation call, INamedTypeSymbol @default)
    {
        if (call.TargetMethod.Parameters.Length != ReceiverCount(call) + 2 ||
            Lambda(Argument(call, 1)) is not null ||
            Builder(Receiver(call)) is not { } entity || !AggregateShape.IsEntity(entity) ||
            Unwrapped(Returned(Lambda(Argument(call, 0)))) is not IPropertyReferenceOperation { Instance: IParameterReferenceOperation } picked ||
            Has(picked.Property, @default) ||
            Constant(Unwrapped(Argument(call, 1))) is not { } value)
        {
            return null;
        }

        return new Said(picked.Property, "Default(" + value + ")");
    }

    // b.WhenReferenced("…"), the one sentence of every reference to the class.
    private static Said? InUse(IInvocationOperation call, INamedTypeSymbol inUse) =>
        Text(call) is { } text && Builder(Receiver(call)) is { } entity && AggregateShape.IsEntity(entity) && !Has(entity, inUse)
            ? new Said(entity, "InUse(" + text + ")")
            : null;

    // b.WhenMissing("…") of the class, or b.Reference(x => x.M).WhenMissing("…") of one reference.
    private static Said? Missing(IInvocationOperation call, INamedTypeSymbol missing)
    {
        if (Text(call) is not { } text)
        {
            return null;
        }

        var receiver = Receiver(call);
        if (Builder(receiver) is { } entity)
        {
            return AggregateShape.IsEntity(entity) && !Has(entity, missing) ? new Said(entity, "Missing(" + text + ")") : null;
        }

        return receiver is IInvocationOperation { TargetMethod: { Name: "Reference" } reference } referenced &&
               IsRasks(reference.ReducedFrom ?? reference, "ReferenceBuilderExtensions") &&
               Builder(Receiver(referenced)) is { } holder && AggregateShape.IsEntity(holder) &&
               Unwrapped(Returned(Lambda(Argument(referenced, 0)))) is IPropertyReferenceOperation { Instance: IParameterReferenceOperation } picked &&
               !Has(picked.Property, missing)
            ? new Said(picked.Property, "Missing(" + text + ")")
            : null;
    }

    // The sentence: the call's one string argument, a constant, as written — a literal or a const.
    private static string? Text(IInvocationOperation call) =>
        call.TargetMethod.Parameters.Length == ReceiverCount(call) + 1 &&
        call.TargetMethod.Parameters[call.TargetMethod.Parameters.Length - 1].Type.SpecialType == SpecialType.System_String &&
        Argument(call, 0) is { ConstantValue: { HasValue: true, Value: string } } argument
            ? argument.Syntax.ToString()
            : null;

    // A constant an attribute can take, as written: 10000, "Diesel", Kind.Open, 2.5 for a decimal's 2.5m; a value object's
    // Create(10000) or new(10000) by its one constant.
    private static string? Constant(IOperation? value)
    {
        if (value is IInvocationOperation { TargetMethod: { IsStatic: true, Name: "Create" }, Arguments.Length: 1 } create)
        {
            return Constant(Unwrapped(create.Arguments[0].Value));
        }

        if (value is IObjectCreationOperation { Arguments.Length: 1, Initializer: null } created)
        {
            return Constant(Unwrapped(created.Arguments[0].Value));
        }

        if (value is not { ConstantValue: { HasValue: true, Value: not null } constant })
        {
            return null;
        }

        // A decimal is no attribute argument: its literal is written as the number it is, which [Default] converts back.
        if (constant.Value is decimal)
        {
            return value.Syntax is LiteralExpressionSyntax { Token.Text: var number } ? number.TrimEnd('m', 'M') : null;
        }

        return value.Syntax.ToString();
    }

    private static bool HasTenantColumn(INamedTypeSymbol entity)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(Tenant).OfType<IPropertySymbol>().Any(static p => !p.IsStatic))
            {
                return true;
            }
        }

        return false;
    }

    private static IPropertySymbol? Member(IOperation initializer) =>
        initializer is ISimpleAssignmentOperation { Value: var value } &&
        Unwrapped(value) is IPropertyReferenceOperation { Instance: IParameterReferenceOperation } reference
            ? reference.Property
            : null;

    private static bool Has(ISymbol symbol, INamedTypeSymbol attribute) =>
        symbol.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));

    private static bool IsRasks(IMethodSymbol method, string type) =>
        string.Equals(method.ContainingType?.Name, type, StringComparison.Ordinal) &&
        string.Equals(method.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal);

    // The member's or class's declaration in the file the line is in: the class that holds the line when it is one of them.
    private static SyntaxNode? Declaration(ISymbol holder, SyntaxTree tree, SyntaxNode call, CancellationToken cancellationToken)
    {
        var declarations = holder.DeclaringSyntaxReferences
            .Where(r => r.SyntaxTree == tree)
            .Select(r => r.GetSyntax(cancellationToken))
            .ToList();
        return declarations.FirstOrDefault(d => d is TypeDeclarationSyntax && d.Span.Contains(call.Span))
               ?? declarations.FirstOrDefault(static d => d is PropertyDeclarationSyntax or TypeDeclarationSyntax);
    }

    // The statement as the message shows it: from the call on the builder, `HasIndex(…).IsUnique(…)`.
    private static string Shown(IInvocationOperation call)
    {
        var text = call.Syntax.ToString();
        var at = text.IndexOf('.');
        return at > 0 && call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } ? text.Substring(at + 1) : text;
    }

    private sealed record Said(ISymbol Holder, string Attribute);

    private sealed record Attributes(INamedTypeSymbol? UniqueType, INamedTypeSymbol? DefaultType, INamedTypeSymbol? InUseType, INamedTypeSymbol? MissingType)
    {
        public bool Any => UniqueType is not null || DefaultType is not null || InUseType is not null || MissingType is not null;
    }
}
