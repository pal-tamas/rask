using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK197 — a unique index (<c>HasIndex(…).IsUnique(…)</c>), an alternate key (<c>HasAlternateKey</c>) or a
///     <c>NoOverlap</c> rule on an aggregate that belongs to a tenant, whose columns leave the tenant out: Rask adds
///     nothing to an index, so it then holds across every tenant — one tenant's <c>"Kovács"</c> refuses another's.
/// </summary>
/// <remarks>
///     <para>
///         The tenant column is <c>TenantId</c> on an <c>IBelongsTo&lt;TTenant&gt;</c> aggregate, and the key the tenant
///         is read through on an <c>IBelongsToTenantThrough&lt;TParent&gt;</c> one — its property typed as the parent's id.
///         A uniqueness meant across every tenant says so on the index, <c>.AcrossTenants("why")</c>, and is left alone.
///     </para>
///     <para>
///         A warning, an error under <c>&lt;RaskStrict&gt;</c>. The quick-fix puts the tenant column first in the index,
///         where the filtered query reads it from; an index named by a lambda over a shadow <c>TenantId</c> gets none.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TenantlessUniqueAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK197";

    /// <summary>The property bag key holding the column the quick-fix puts first.</summary>
    public const string ColumnProperty = "TenantColumn";

    private const string AcrossTenants = "AcrossTenants";
    private const string UniqueIndex = "unique index";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A unique index on a tenant's aggregate leaves the tenant out",
        "The {0} on '{1}' leaves out {2}, so it holds across all tenants — put {2} first, or say .AcrossTenants(\"why\")",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Rask adds nothing to an index. On an aggregate that belongs to a tenant, a unique index, an alternate "
                     + "key or a NoOverlap rule whose columns leave the tenant out holds across every tenant: one tenant's "
                     + "value refuses another's, and the refusal tells the second tenant the first one's row exists. Put "
                     + "the tenant column first to hold it per tenant, or state the crossing with .AcrossTenants(\"why\"). "
                     + "A warning; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.IBelongsTo`1") is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (What(call) is not { } what || Builder(Receiver(call)) is not { } entity || TenantColumns(entity) is not { } tenant ||
            Argument(call, 0) is not { } argument || Columns(argument) is not { } columns ||
            columns.Exists(c => tenant.Names.Contains(c, StringComparer.Ordinal)))
        {
            return;
        }

        var chain = Chain(call);
        if (chain.Exists(static s => Is(s.TargetMethod.Name, AcrossTenants)) || (Is(what, UniqueIndex) && !IsUnique(chain)))
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty.Add(ColumnProperty, tenant.Names[0]);
        if (Lambda(argument) is not null && !tenant.Declared)
        {
            properties = properties.Add(ModelTypes.NoFixProperty, "a shadow TenantId has no member for the lambda to name");
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule, LocationOf(call, argument), properties, what, entity.Name, tenant.Names[0]));
    }

    private static string? What(IInvocationOperation call) => call.TargetMethod.Name switch
    {
        "HasIndex" => UniqueIndex,
        "HasAlternateKey" => "alternate key",
        "NoOverlap" when Is(call.TargetMethod.ContainingNamespace?.ToDisplayString(), "Rask.Data") => "NoOverlap rule",
        _ => null,
    };

    // The column a tenant's row is told apart by: TenantId, or the key its tenant is read through. Null for an entity that
    // belongs to no tenant, or to one through a key this cannot find (a foreign key only its Configure maps).
    private static Tenant? TenantColumns(INamedTypeSymbol entity)
    {
        if (AggregateShape.TenantOf(entity) is not null)
        {
            return new Tenant([AggregateShape.TenantColumn], PropertiesOf(entity).Any(static p => Is(p.Name, AggregateShape.TenantColumn)));
        }

        if (AggregateShape.TenantParentTypeOf(entity) is not { } parent || !AggregateShape.TryGetIdType(parent, out var id) || id is null)
        {
            return null;
        }

        var keys = PropertiesOf(entity).Where(p => SymbolEqualityComparer.Default.Equals(Underlying(p.Type), id)).Select(static p => p.Name).ToList();
        return keys.Count == 0 ? null : new Tenant(keys, Declared: true);
    }

    private static IEnumerable<IPropertySymbol> PropertiesOf(INamedTypeSymbol entity)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                yield return property;
            }
        }
    }

    private static ITypeSymbol Underlying(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    // The members an index names, by the first segment of each: `x => x.A`, `x => new { x.A, x.B }`, `x => x.Km.Start`,
    // "A", "Km.Start". Null when it names them any other way.
    private static List<string>? Columns(IOperation argument)
    {
        var names = new List<string>();
        if (Returned(Lambda(argument)) is { } body)
        {
            var returned = Unwrapped(body);
            var members = returned is IAnonymousObjectCreationOperation anonymous
                ? anonymous.Initializers.Select(static i => i is ISimpleAssignmentOperation a ? Unwrapped(a.Value) : null)
                : [returned];
            foreach (var member in members)
            {
                if (RootMember(member) is not { } name)
                {
                    return null;
                }

                names.Add(name);
            }
        }
        else if (Unwrapped(argument) is IArrayCreationOperation { Initializer: { } strings })
        {
            foreach (var element in strings.ElementValues)
            {
                if (element.ConstantValue is not { HasValue: true, Value: string name })
                {
                    return null;
                }

                names.Add(name.Split('.')[0]);
            }
        }
        else
        {
            return null;
        }

        return names.Count == 0 ? null : names;
    }

    // `A` of `x.A` and of `x.A.B`: the entity's own member a path starts at.
    private static string? RootMember(IOperation? member)
    {
        while (Unwrapped(member) is IPropertyReferenceOperation reference)
        {
            if (reference.Instance is IParameterReferenceOperation)
            {
                return reference.Property.Name;
            }

            member = reference.Instance;
        }

        return null;
    }

    // The steps made on the call's result, in order: `.IsUnique("…").AcrossTenants("…")` of `b.HasIndex(…)`.
    private static List<IInvocationOperation> Chain(IInvocationOperation call)
    {
        var steps = new List<IInvocationOperation>();
        IOperation current = call;
        while (Next(current) is { } next)
        {
            steps.Add(next);
            current = next;
        }

        return steps;
    }

    private static IInvocationOperation? Next(IOperation step)
    {
        var parent = step.Parent;
        while (parent is IConversionOperation { IsImplicit: true })
        {
            parent = parent.Parent;
        }

        return parent switch
        {
            IInvocationOperation next when next.Instance is not null => next,
            IArgumentOperation { Parameter.Ordinal: 0, Parent: IInvocationOperation { TargetMethod.IsExtensionMethod: true } next } => next,
            _ => null,
        };
    }

    // The last IsUnique says: IsUnique(), IsUnique(true), Rask's IsUnique("…") make it unique; IsUnique(false) does not.
    private static bool IsUnique(List<IInvocationOperation> chain) =>
        chain.LastOrDefault(static s => Is(s.TargetMethod.Name, "IsUnique")) is { } unique &&
        Argument(unique, 0)?.ConstantValue is not { HasValue: true, Value: false };

    // The argument the columns are written in: the lambda, or every name of a params list.
    private static Location LocationOf(IInvocationOperation call, IOperation argument)
    {
        if (call.Syntax is InvocationExpressionSyntax { ArgumentList.Arguments: { Count: > 0 } arguments } &&
            Unwrapped(argument) is IArrayCreationOperation { IsImplicit: true, Initializer.ElementValues: { Length: > 0 } names })
        {
            var span = TextSpan.FromBounds(names[0].Syntax.SpanStart, names[names.Length - 1].Syntax.Span.End);
            return arguments.First().SyntaxTree.GetLocation(span);
        }

        return argument.Syntax.GetLocation();
    }

    private static bool Is(string? text, string expected) => string.Equals(text, expected, StringComparison.Ordinal);

    private sealed record Tenant(List<string> Names, bool Declared);
}
