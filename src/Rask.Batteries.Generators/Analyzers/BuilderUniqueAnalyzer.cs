using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK325 — a unique index declared through EF Core's builder, <c>HasIndex(…).IsUnique()</c>, on an aggregate or one of its
///     children: the value object it is over says it, <c>Unique&lt;…&gt;</c>, and a save that breaks it is then refused under
///     the field in the reader's language, rather than as the provider's error.
/// </summary>
/// <remarks>
///     A warning. The quick-fix, for an index over one property (and the tenant) that holds a value object of the app's,
///     adds <c>Unique</c> (<c>Unique&lt;Tenant&gt;</c>) to that value object and deletes the line. A property of a plain
///     type — a string, a number — needs a value object first, which the message says and no fix guesses.
///     A table that says <c>IInfrastructure</c> — a queue, a session — is plumbing no reader fills in, so its builder index stands.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BuilderUniqueAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK325";

    /// <summary>The property bag key naming the value object the quick-fix marks.</summary>
    public const string PropertyKey = "UniqueValue";

    /// <summary>The property bag key holding the marker the quick-fix adds: <c>Unique&lt;Tenant&gt;</c>, <c>UniqueAcrossTenants</c>, <c>Unique</c>.</summary>
    public const string MarkerKey = "UniqueMarker";

    /// <summary>The property bag key naming the tenant type the quick-fix adds, when the index is over the tenant too.</summary>
    public const string TenantKey = "UniqueTenant";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A unique index is declared through the builder",
        "The unique index over {0} of '{1}' is declared through the builder — {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A value no other row holds is said by its value object: record DriverName(string Value) : Text(Value), "
                     + "Unique<Tenant>. Rask makes the "
                     + "index over the tenant, the parent and the references the type names, and a save that breaks it is "
                     + "refused under the field with a sentence built from its [Display] name. An index declared through "
                     + "EF Core's builder says none of that: its violation is the provider's error.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Values.Unique") is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!string.Equals(call.TargetMethod.Name, "IsUnique", StringComparison.Ordinal) || Argument(call, 0)?.ConstantValue is { HasValue: true, Value: false } ||
            Unwrapped(Receiver(call)) is not IInvocationOperation { TargetMethod.Name: "HasIndex" } index ||
            Builder(Receiver(index)) is not { } entity || !AggregateShape.IsEntity(entity) || AggregateShape.IsInfrastructure(entity) ||
            Argument(index, 0) is not { } argument)
        {
            return;
        }

        var columns = Columns(argument);

        // Two unique indexes sharing a value column: no value object can say both (one column is held by one property), so
        // the builder's lines stand.
        if (columns is not null && SharesAValueColumn(entity, call, columns))
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty;
        var named = columns is null ? "its columns" : string.Join(", ", columns);
        var suggestion = Suggestion(entity, columns);
        var additional = new List<Location>();
        var own = columns?.Where(static c => !string.Equals(c, AggregateShape.TenantColumn, StringComparison.Ordinal)).ToList();
        if (own is { Count: 1 } && own[0] is var single &&
            entity.GetMembers(single).OfType<IPropertySymbol>().FirstOrDefault() is { IsStatic: false } property && Whole(call))
        {
            var tenant = columns!.Contains(AggregateShape.TenantColumn) ? AggregateShape.TenantOf(entity) : null;
            var marker = MarkerFor(entity, tenant);
            if (Fixable(property) is { } value)
            {
                properties = properties.Add(MarkerKey, marker);
                suggestion = "say " + marker + " on " + value.Name + " instead";
                properties = properties.Add(PropertyKey, value.Name);
                additional.Add(value.Locations.First(static l => l.IsInSource));
                if (tenant is not null)
                {
                    properties = properties.Add(TenantKey, tenant.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
                }
            }
            else if (!BelongsToShape.Is(property) && ValueOf(property.Type) is var plain && !AggregateShape.IsValueObjectType(plain))
            {
                suggestion = "hold " + single + " in a value object that says " + marker + " instead — a " +
                             plain.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " cannot say it";
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, index.Syntax.GetLocation(), additional, properties, named, entity.Name, suggestion));
    }

    // The marker the value object says: within the tenant the index names, across tenants on a tenant's row, else plain.
    private static string MarkerFor(INamedTypeSymbol entity, INamedTypeSymbol? tenant)
    {
        if (tenant is not null)
        {
            return "Unique<" + tenant.Name + ">";
        }

        return AggregateShape.TenantOf(entity) is not null ? "UniqueAcrossTenants" : "Unique";
    }

    // What to write instead: the entity saying Unique<…> of itself for an index over its references and parent alone, a value
    // object of several members for one over several values, else one value object.
    private static string Suggestion(INamedTypeSymbol entity, List<string>? columns)
    {
        var own = columns?.Where(static c => !string.Equals(c, AggregateShape.TenantColumn, StringComparison.Ordinal)).ToList();
        if (own is not { Count: > 0 })
        {
            return "hold the value in a value object that says Unique instead";
        }

        var references = own.Select(c => ReferencedBy(entity, c)).ToList();
        if (references.TrueForAll(static r => r is not null))
        {
            return "say Unique<" + string.Join(", ", references.Select(static r => r!.Name)) + "> on " + entity.Name +
                   " instead: one row per what it names";
        }

        return own.Count - references.Count(static r => r is not null) > 1
            ? "hold " + string.Join(", ", own.Where((_, i) => references[i] is null)) +
              " in one value object of several members that says Unique<…> instead"
            : "hold the value in a value object that says Unique instead";
    }

    // The aggregate a column names: a BelongsTo, a property named for it (ProviderId), or the parent holding the entity.
    private static INamedTypeSymbol? ReferencedBy(INamedTypeSymbol entity, string column)
    {
        if (entity.GetMembers(column).OfType<IPropertySymbol>().FirstOrDefault() is { } property &&
            BelongsToShape.TargetOf(property.Type) is INamedTypeSymbol target)
        {
            return target;
        }

        return column.EndsWith("Id", StringComparison.Ordinal) && column.Length > 2
            ? entity.ContainingNamespace?.GetTypeMembers(column.Substring(0, column.Length - 2)).FirstOrDefault(AggregateShape.IsEntity)
            : null;
    }

    // Whether another unique index of the same Configure names one of this index's value columns too.
    private static bool SharesAValueColumn(INamedTypeSymbol entity, IInvocationOperation call, List<string> columns)
    {
        IOperation root = call;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        var values = columns.Where(c => !string.Equals(c, AggregateShape.TenantColumn, StringComparison.Ordinal) && ReferencedBy(entity, c) is null)
            .ToList();
        foreach (var other in root.Descendants().OfType<IInvocationOperation>())
        {
            if (ReferenceEquals(other, call) || !string.Equals(other.TargetMethod.Name, "IsUnique", StringComparison.Ordinal) ||
                Unwrapped(Receiver(other)) is not IInvocationOperation { TargetMethod.Name: "HasIndex" } index ||
                Argument(index, 0) is not { } argument || Columns(argument) is not { } theirs)
            {
                continue;
            }

            if (theirs.Exists(values.Contains))
            {
                return true;
            }
        }

        return false;
    }

    // The value object of the app's the property holds, when the quick-fix can mark it: one value, in source, not unique yet.
    private static INamedTypeSymbol? Fixable(IPropertySymbol property) =>
        !BelongsToShape.Is(property) && ValueOf(property.Type) is INamedTypeSymbol value && AggregateShape.IsValueObjectType(value) &&
        UniqueShape.MarkerOf(value) is null && UniqueShape.StoredAsOneColumn(value) &&
        value.DeclaringSyntaxReferences.Length >= 1 && value.Locations.Any(static l => l.IsInSource)
            ? value
            : null;

    // The property's type, a nullable aside (int? → int).
    private static ITypeSymbol ValueOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    // The index's call is the whole statement, `b.HasIndex(…).IsUnique()` and at most a name after it: the line can go.
    private static bool Whole(IInvocationOperation call)
    {
        IOperation current = call;
        while (Next(current) is { } next)
        {
            current = next;
        }

        return current.Parent is IExpressionStatementOperation;
    }

    // The name step chained on `current`: an instance call's receiver, or an extension call's first argument
    // (Relational's `HasDatabaseName` is an extension method, so the call it is chained on sits under an argument).
    private static IInvocationOperation? Next(IOperation current) => current.Parent switch
    {
        IInvocationOperation { TargetMethod.Name: "HasDatabaseName" or "HasName" } next => next,
        IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "HasDatabaseName" or "HasName" } next } => next,
        IConversionOperation { Parent: IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "HasDatabaseName" or "HasName" } next } } => next,
        _ => null,
    };

    // `x => x.A`, `x => new { x.A, x.TenantId }`, "A": the members an index names. Null for any other shape.
    private static List<string>? Columns(IOperation argument)
    {
        if (Returned(Lambda(argument)) is { } body)
        {
            var returned = Unwrapped(body);
            var members = returned is IAnonymousObjectCreationOperation anonymous
                ? anonymous.Initializers.Select(static i => i is ISimpleAssignmentOperation a ? Unwrapped(a.Value) : null)
                : [returned];
            var names = new List<string>();
            foreach (var member in members)
            {
                if (member is not IPropertyReferenceOperation { Instance: IParameterReferenceOperation } reference)
                {
                    return null;
                }

                names.Add(reference.Property.Name);
            }

            return names;
        }

        return Unwrapped(argument) is IArrayCreationOperation { Initializer: { } strings } &&
               strings.ElementValues.All(static e => e.ConstantValue is { HasValue: true, Value: string })
            ? [.. strings.ElementValues.Select(static e => (string)e.ConstantValue.Value!)]
            : null;
    }
}
