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
///     Rask's own plumbing tables — a queue, a session, which say its internal <c>IInfrastructure</c> — are filled by no reader, so their builder indexes stand.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BuilderUniqueAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK325";

    /// <summary>The property bag key naming the value object the quick-fix marks.</summary>
    public const string PropertyKey = "UniqueValue";

    /// <summary>The property bag key naming the tenant type the quick-fix adds, when the index is over the tenant too.</summary>
    public const string TenantKey = "UniqueTenant";

    /// <summary>A unique index is declared through the builder: The unique index over {0} of '{1}' is declared through the builder — {2}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Product> b) => b.HasIndex(p => p.Name).IsUnique();   // RASK325
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100), Unique;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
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

            // Which properties of the app's entities hold each value object: a type held by more than the one property the
            // index is over is no type that can say Unique — its uniqueness is that property's (EF Core's index).
            var holders = new Lazy<Dictionary<ITypeSymbol, int>>(() => Holders(start.Compilation), isThreadSafe: true);
            start.RegisterOperationAction(operation => Analyze(operation, holders), OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, Lazy<Dictionary<ITypeSymbol, int>> holders)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!string.Equals(call.TargetMethod.Name, "IsUnique", StringComparison.Ordinal) || Argument(call, 0)?.ConstantValue is { HasValue: true, Value: false } ||
            Unwrapped(Receiver(call)) is not IInvocationOperation { TargetMethod.Name: "HasIndex" } index ||
            Builder(Receiver(index)) is not { } entity || !AggregateShape.IsEntity(entity) || AggregateShape.IsInfrastructure(entity) ||
            Argument(index, 0) is not { } argument)
        {
            return;
        }

        // Only where a Unique<…> form says the same index: one value of the row, and beside it at most the tenant and one
        // key to each other row. More values (a record kept once over twelve columns), two keys to one aggregate, or a
        // reference alone (one-to-one) is no value object's to say — https://rask.sh/docs/guides/domain/ keeps those as EF's own index.
        var columns = Columns(argument);
        if (columns is null || !SaidByOneValue(entity, columns) || Filtered(index))
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty;
        var named = string.Join(", ", columns);
        var suggestion = "hold the value in a value object that says Unique instead";
        var additional = new List<Location>();
        // The one value, and the aggregates the other columns are the row's keys to: Unique<Provider, …, Tenant> on it.
        var keys = columns.Select(c => Property(entity, c)).OfType<IPropertySymbol>()
            .Select(static p => BelongsToShape.TargetOf(p.Type)).OfType<INamedTypeSymbol>().ToList();
        var single = columns.First(c => !string.Equals(c, AggregateShape.TenantColumn, StringComparison.Ordinal) &&
                                        (Property(entity, c) is not { } p || BelongsToShape.TargetOf(p.Type) is null));
        if (HeldElsewhere(Property(entity, single), holders))
        {
            return;
        }

        if (Property(entity, single) is { } property)
        {
            var tenant = columns.Contains(AggregateShape.TenantColumn) ? AggregateShape.TenantOf(entity) : null;
            var scope = keys.Select(static k => k.Name).Concat(tenant is null ? [] : [tenant.Name]).ToList();
            var marker = scope.Count == 0 ? "Unique" : "Unique<" + string.Join(", ", scope) + ">";
            if (Fixable(property) is { } value)
            {
                suggestion = "say " + marker + " on " + value.Name + " instead";
                // The quick-fix writes Unique or Unique<Tenant>, and deletes a line that is the whole statement.
                if (keys.Count == 0 && Whole(call))
                {
                    properties = properties.Add(PropertyKey, value.Name);
                    additional.Add(value.Locations.First(static l => l.IsInSource));
                    if (tenant is not null)
                    {
                        properties = properties.Add(TenantKey, tenant.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
                    }
                }
            }
            else if (ValueOf(property.Type) is var plain && !AggregateShape.IsValueObjectType(plain))
            {
                suggestion = "hold " + single + " in a value object that says " + marker + " instead — a " +
                             plain.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " cannot say it";
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, index.Syntax.GetLocation(), additional, properties, named, entity.Name, suggestion));
    }

    // Whether `columns` are what a value object saying Unique<…> on one of them makes the index over: exactly one column
    // that is a value of the row (not a reference), and every other the tenant or the one key the row has to an aggregate,
    // each aggregate named once — the type arguments name aggregates, so two keys to one could not be told apart.
    // A filtered index — HasFilter's SQL or Where's rows, before IsUnique or after it — is unique among some rows only: EF
    // Core's own, refused in the app's words with .Refused(…), never a plain Unique value's.
    private static bool Filtered(IInvocationOperation index)
    {
        IOperation current = index;
        while (FluentNext(current) is { } next)
        {
            if (next.TargetMethod.Name is "HasFilter" or "Where")
            {
                return true;
            }

            current = next;
        }

        return false;
    }

    // The call the chain goes on with: the one whose receiver (an extension's first argument) is this one.
    private static IInvocationOperation? FluentNext(IOperation current)
    {
        var parent = current.Parent;
        while (parent is IConversionOperation)
        {
            parent = parent.Parent;
        }

        return parent switch
        {
            IInvocationOperation next when ReferenceEquals(Unwrapped(Receiver(next)), current) || ReferenceEquals(next.Instance, parent) => next,
            IArgumentOperation { Parent: IInvocationOperation next } argument when next.TargetMethod.IsExtensionMethod &&
                ReferenceEquals(next.Arguments.FirstOrDefault(), argument) => next,
            _ => null,
        };
    }

    private static Dictionary<ITypeSymbol, int> Holders(Compilation compilation)
    {
        var holders = new Dictionary<ITypeSymbol, int>(SymbolEqualityComparer.Default);
        foreach (var type in Types(compilation.Assembly.GlobalNamespace))
        {
            if (!AggregateShape.IsEntity(type) || AggregateShape.IsInfrastructure(type))
            {
                continue;
            }

            foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(static p => !p.IsStatic && !p.IsIndexer))
            {
                var value = ValueOf(property.Type);
                if (OwnType(value))
                {
                    holders[value] = holders.TryGetValue(value, out var count) ? count + 1 : 1;
                }
            }
        }

        return holders;
    }

    // Whether another property holds the type too: Unique on it would index that one as well.
    private static bool HeldElsewhere(IPropertySymbol? property, Lazy<Dictionary<ITypeSymbol, int>> holders) =>
        property is not null && ValueOf(property.Type) is var held && OwnType(held) &&
        holders.Value.TryGetValue(held, out var holding) && holding > 1;

    // A type of the app's own that could say Unique of itself: a value object or a typed id — not a string, a number, a Guid
    // or an enum, which first need a value object of their own (the message says so).
    private static bool OwnType(ITypeSymbol type) =>
        type is INamedTypeSymbol { SpecialType: SpecialType.None, TypeKind: not TypeKind.Enum, DeclaringSyntaxReferences.Length: > 0 };

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space)
    {
        foreach (var member in space.GetMembers())
        {
            if (member is INamespaceSymbol inner)
            {
                foreach (var type in Types(inner))
                {
                    yield return type;
                }
            }
            else if (member is INamedTypeSymbol type)
            {
                yield return type;
                foreach (var nested in type.GetTypeMembers())
                {
                    yield return nested;
                }
            }
        }
    }

    private static bool SaidByOneValue(INamedTypeSymbol entity, List<string> columns)
    {
        var values = 0;
        var keyed = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var column in columns)
        {
            if (string.Equals(column, AggregateShape.TenantColumn, StringComparison.Ordinal))
            {
                continue;
            }

            var property = Property(entity, column);
            if (property is not null && BelongsToShape.TargetOf(property.Type) is { } target)
            {
                if (UniqueShape.KeysTo(entity, target).Count != 1 || !keyed.Add(target))
                {
                    return false;
                }

                continue;
            }

            values++;
        }

        return values == 1;
    }

    // The property of `entity` (or a base class of it) named `name`.
    private static IPropertySymbol? Property(INamedTypeSymbol entity, string name)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic) is { } property)
            {
                return property;
            }
        }

        return null;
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
