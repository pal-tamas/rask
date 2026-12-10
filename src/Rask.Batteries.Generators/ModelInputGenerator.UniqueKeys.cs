using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The unique keys `X.CreateOrUpdate(key…, create, update)` and `X.FindOrCreate(key…, create)` find by: each Unique<T, …>
// property, and each `b.HasIndex(…).IsUnique(…)` of the aggregate's own
// static Configure whose columns are properties the generated code can name — the tenant's column aside, which the ambient
// tenant pins.
public sealed partial class ModelInputGenerator
{
    // The generated method's own parameters, which a key column's may not take.
    private static readonly HashSet<string> CreateOrUpdateParameters = new(StringComparer.Ordinal)
    {
        "create", "update", "cancellationToken",
    };

    private static readonly SymbolDisplayFormat KeyTypeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    /// <summary>
    ///     The aggregate's unique keys, named: <c>CreateOrUpdate</c> and <c>FindOrCreate</c>, or — when two keys take the same
    ///     parameter types — <c>CreateOrUpdateBy{Columns}</c> and <c>FindOrCreateBy{Columns}</c> for each of them, so neither
    ///     hides the other.
    /// </summary>
    private static IEnumerable<UniqueKey> UniqueKeysOf(INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        var keys = new List<(List<KeyColumn> Columns, string? Rows)>();
        foreach (var (columns, rows) in DeclaredUniqueColumns(symbol, compilation, cancellationToken)
                     .Select(static c => (c, (string?)null))
                     .Concat(UniqueValueColumns(symbol)))
        {
            if (KeyColumns(symbol, columns) is { Count: > 0 } key &&
                !keys.Exists(k => k.Columns.Select(static c => c.Property).SequenceEqual(key.Select(static c => c.Property), StringComparer.Ordinal)))
            {
                keys.Add((key, rows));
            }
        }

        foreach (var group in keys.GroupBy(static k => string.Join(",", k.Columns.Select(static c => c.Type)), StringComparer.Ordinal))
        {
            var clash = group.Count() > 1;
            foreach (var (key, rows) in group)
            {
                var by = clash ? "By" + string.Concat(key.Select(static c => c.Property)) : "";
                yield return new UniqueKey(by, new EquatableArray<KeyColumn>(key), rows);
            }
        }
    }

    // The columns of each unique index the aggregate's static Configure declares on its builder, as written: a lambda's
    // members (`x => x.A`, `x => new { x.A, x.B }`) or the names (`"A", nameof(B)`). An index named any other way — a
    // value object's inner member, an expression — is left out.
    private static IEnumerable<List<string>> DeclaredUniqueColumns(
        INamedTypeSymbol symbol, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (var reference in symbol.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences))
        {
            var syntax = reference.GetSyntax(cancellationToken);
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);

            foreach (var call in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsUnique" } unique ||
                    IsNotUnique(call, model, cancellationToken) ||
                    IndexOf(unique.Expression) is not { } index ||
                    !IsBuilderOf(index, symbol, model, cancellationToken) ||
                    ColumnsOf(index, model, cancellationToken) is not { Count: > 0 } columns)
                {
                    continue;
                }

                yield return columns;
            }
        }
    }

    // Each Unique<T, …> property: the value first, then each aggregate the type names by the member that refers to it — the
    // tenant aside, which the ambient tenant pins — and its condition as the code that reads it. A key the type cannot say
    // (RASK323) is left out.
    private static IEnumerable<(List<string> Columns, string? Rows)> UniqueValueColumns(INamedTypeSymbol symbol)
    {
        foreach (var property in GeneratedModelShape.Properties(symbol).Where(static p => !p.IsStatic && !p.IsIndexer))
        {
            if (UniqueShape.Of(property.Type) is not { } unique)
            {
                continue;
            }

            var columns = new List<string> { property.Name };
            string? rows = null;
            var readable = true;
            foreach (var part in unique.TypeArguments.Skip(1).Select(argument => (Argument: argument, Part: UniqueShape.PartOf(symbol, argument))))
            {
                switch (part.Part.Kind)
                {
                    case UniquePartKind.Aggregate when UniqueShape.KeysTo(symbol, part.Part.Type!) is { Count: 1 } keys:
                        columns.Add(keys[0]);
                        break;
                    case UniquePartKind.Condition:
                        rows = "new " + part.Argument.ToDisplayString(KeyTypeFormat) + "().Rows";
                        break;
                    case UniquePartKind.Tenant:
                        break;
                    default:
                        readable = false;
                        break;
                }
            }

            if (UniqueShape.DerivedOf(property.Type) is { } derived && UniqueValueGenerator.WhenOf(derived) is not null)
            {
                rows = derived.ToDisplayString(KeyTypeFormat) + "." + UniqueValueGenerator.WhenAccessor;
            }

            if (readable)
            {
                yield return (columns, rows);
            }
        }
    }

    // `IsUnique(false)`: the index is not unique.
    private static bool IsNotUnique(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken) =>
        call.ArgumentList.Arguments.Count > 0 &&
        model.GetConstantValue(call.ArgumentList.Arguments[0].Expression, cancellationToken) is { HasValue: true, Value: false };

    // The `HasIndex(…)` call an `IsUnique` is chained on, through the steps between (`.HasDatabaseName(…)`).
    private static InvocationExpressionSyntax? IndexOf(ExpressionSyntax receiver)
    {
        while (receiver is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax step } invocation)
        {
            if (string.Equals(step.Name.Identifier.ValueText, "HasIndex", StringComparison.Ordinal))
            {
                return invocation;
            }

            receiver = step.Expression;
        }

        return null;
    }

    // `b.HasIndex(…)` on the aggregate's own EntityTypeBuilder<T>.
    private static bool IsBuilderOf(
        InvocationExpressionSyntax index, INamedTypeSymbol symbol, SemanticModel model, CancellationToken cancellationToken) =>
        index.Expression is MemberAccessExpressionSyntax access &&
        model.GetTypeInfo(access.Expression, cancellationToken).Type is INamedTypeSymbol { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } builder &&
        SymbolEqualityComparer.Default.Equals(builder.TypeArguments[0], symbol);

    private static List<string>? ColumnsOf(InvocationExpressionSyntax index, SemanticModel model, CancellationToken cancellationToken)
    {
        var arguments = index.ArgumentList.Arguments;
        if (arguments.Count == 0)
        {
            return null;
        }

        if (arguments[0].Expression is LambdaExpressionSyntax lambda)
        {
            return LambdaColumns(lambda);
        }

        var names = new List<string>();
        foreach (var argument in arguments)
        {
            if (model.GetConstantValue(argument.Expression, cancellationToken) is not { HasValue: true, Value: string name } ||
                name.IndexOf('.') >= 0)
            {
                return null;
            }

            names.Add(name);
        }

        return names;
    }

    // `x => x.A` and `x => new { x.A, x.B }`: each member read straight off the row.
    private static List<string>? LambdaColumns(LambdaExpressionSyntax lambda)
    {
        var row = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized =>
                parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => null,
        };
        if (row is null)
        {
            return null;
        }

        var members = lambda.ExpressionBody switch
        {
            AnonymousObjectCreationExpressionSyntax anonymous => anonymous.Initializers.Select(static i => i.Expression).ToList(),
            { } single => new List<ExpressionSyntax> { single },
            _ => null,
        };
        if (members is null)
        {
            return null;
        }

        var names = new List<string>();
        foreach (var member in members)
        {
            if (member is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access ||
                !string.Equals(owner.Identifier.ValueText, row, StringComparison.Ordinal))
            {
                return null;
            }

            names.Add(access.Name.Identifier.ValueText);
        }

        return names;
    }

    // The key's parameters, one for each column but the tenant's; null when a column is no property the generated code can
    // read, or its type is one it cannot name.
    private static List<KeyColumn>? KeyColumns(INamedTypeSymbol symbol, List<string> columns)
    {
        var tenant = AggregateShape.TenantOf(symbol) is not null;
        var properties = GeneratedModelShape.Properties(symbol).ToList();
        var key = new List<KeyColumn>();
        foreach (var column in columns)
        {
            if (tenant && string.Equals(column, AggregateShape.TenantColumn, StringComparison.Ordinal))
            {
                continue;
            }

            var property = properties.Find(p => string.Equals(p.Name, column, StringComparison.Ordinal));
            if (property is not { IsStatic: false, IsIndexer: false, GetMethod: { } get } ||
                !Reachable(get.DeclaredAccessibility) || !Nameable(property.Type))
            {
                return null;
            }

            // A Unique<T> is found by the value it wraps.
            var held = UniqueShape.ValueOrSelf(property.Type);
            var type = held is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? nullable.TypeArguments[0]
                : held.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            if (!Comparable(type))
            {
                return null;
            }

            key.Add(new KeyColumn(column, ParameterName(column), type.ToDisplayString(KeyTypeFormat), !type.IsValueType));
        }

        return key;
    }

    // `__row.Number == number` compiles: a class compares by reference at worst, a struct needs its `==`.
    private static bool Comparable(ITypeSymbol type) =>
        !type.IsValueType || type.SpecialType != SpecialType.None || type.TypeKind == TypeKind.Enum ||
        type.GetMembers("op_Equality").Length > 0;

    private static bool Reachable(Accessibility accessibility) =>
        accessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;

    // A type the generated code, in the aggregate's namespace and assembly, can write: no private or protected type on the way.
    private static bool Nameable(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => false,
        IArrayTypeSymbol array => Nameable(array.ElementType),
        INamedTypeSymbol named => Reachable(named.DeclaredAccessibility) &&
                                  (named.ContainingType is null || Nameable(named.ContainingType)) &&
                                  named.TypeArguments.All(Nameable),
        _ => false,
    };

    // `ExternalId` → `externalId`; a keyword is escaped, and a name the method takes for itself gets `Key` after it.
    private static string ParameterName(string property)
    {
        var name = char.ToLowerInvariant(property[0]) + property.Substring(1);
        if (CreateOrUpdateParameters.Contains(name))
        {
            name += "Key";
        }

        return SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? "@" + name
            : name;
    }

    /// <summary>
    ///     A unique key, what its <c>CreateOrUpdate</c> and <c>FindOrCreate</c> are named after (<c>ByLabel</c>, or nothing), and
    ///     the code reading the rows it holds among — a Unique's condition — or null for every row.
    /// </summary>
    private sealed record UniqueKey(string By, EquatableArray<KeyColumn> Columns, string? Rows = null);

    /// <summary>One column of a unique key: the property, its parameter, and the parameter's type.</summary>
    private sealed record KeyColumn(string Property, string Parameter, string Type, bool IsReference);
}
