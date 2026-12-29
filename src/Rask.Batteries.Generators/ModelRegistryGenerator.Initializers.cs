using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A property's initializer is its column's default: `Size { get; private set; } = TankCapacity.Create(10000)` gives the
// column DEFAULT 10000 — the rows a migration finds when it adds the column, and the rows another writer leaves it out
// of — and `= Clock.Now` the database's own clock. Read here, at compile time, and registered for the model's build.
public sealed partial class ModelRegistryGenerator
{
    private const int NoClock = 0;
    private const int ClockOffset = 1;
    private const int ClockUtc = 2;

    /// <summary>RASK304: An initializer the database cannot default to.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Sku { get; private set; } = Guid.NewGuid().ToString("N");   // RASK304
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Sku { get; private set; } = "NEW";
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask304 = new(
        "RASK304",
        "An initializer the database cannot default to",
        "'{0}' is where {1} starts in C# only: the database cannot make it, so the column has no default",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A property's initializer is its column's default when the database can make it: a constant, a value "
                     + "object's Create (or constructor) over constants, or Clock.Now / Clock.Now.UtcDateTime, the database's "
                     + "clock. Anything else starts the entity in C# and leaves the column without a default, so a migration "
                     + "adding it fills the rows it finds with the type's own nothing.",
        helpLinkUri: DiagnosticHelp.Link("RASK304"));

    // Every initializer of the entity's own properties and of its bases declared in source, by property.
    private static EquatableArray<InitializerSpec> InitializersOf(INamedTypeSymbol entity, SemanticModel semanticModel)
    {
        var found = new List<InitializerSpec>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = entity; type is not null && type.Locations.Any(static l => l.IsInSource); type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || !seen.Add(property.Name) || !IsColumn(property))
                {
                    continue;
                }

                foreach (var reference in property.DeclaringSyntaxReferences)
                {
                    if (reference.GetSyntax() is PropertyDeclarationSyntax { Initializer: { } initializer })
                    {
                        var model = initializer.SyntaxTree == semanticModel.SyntaxTree
                            ? semanticModel
                            : semanticModel.Compilation.GetSemanticModel(initializer.SyntaxTree);
                        if (model.GetOperation(initializer) is IPropertyInitializerOperation { Value: var value } &&
                            Read(property, value, initializer, model) is { } spec)
                        {
                            found.Add(spec);
                        }
                    }
                }
            }
        }

        found.Sort(static (a, b) => string.CompareOrdinal(a.Property, b.Property));
        return new EquatableArray<InitializerSpec>(found);
    }

    // A property that is a column of its own: not a collection, not Rask's BelongsTo/HasMany, not [NotMapped].
    private static bool IsColumn(IPropertySymbol property)
    {
        var type = property.Type;
        if (type.SpecialType == SpecialType.System_String)
        {
            return !property.GetAttributes().Any(IsNotMapped);
        }

        if (type is IArrayTypeSymbol ||
            type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_Collections_IEnumerable) ||
            string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
        {
            return false;
        }

        return !property.GetAttributes().Any(IsNotMapped);
    }

    private static bool IsNotMapped(AttributeData attribute) =>
        string.Equals(attribute.AttributeClass?.Name, "NotMappedAttribute", StringComparison.Ordinal);

    // What the initializer says: a default, the clock, nothing to say (null, 0, false, "", the first enum value), or C#
    // the database cannot make.
    private static InitializerSpec? Read(IPropertySymbol property, IOperation value, EqualsValueClauseSyntax initializer, SemanticModel model)
    {
        var inner = Unconverted(value);
        var constant = value.ConstantValue.HasValue ? value : inner;
        if (value is IDefaultValueOperation || inner is IDefaultValueOperation)
        {
            return null;
        }

        if (constant.ConstantValue.HasValue)
        {
            if (constant.ConstantValue.Value is not { } given || IsNothing(given))
            {
                return null;
            }

            if (Literal(given, constant.Type) is { } literal)
            {
                return new InitializerSpec(property.Name, literal, NoClock, null, null);
            }
        }

        if (Clock(inner) is var clock && clock != NoClock)
        {
            return new InitializerSpec(property.Name, null, clock, null, null);
        }

        if (MadeOfNothing(initializer.Value, model))
        {
            return null;
        }

        if ((Made(property, value) ?? Unbound(initializer.Value, model, static (named, of) => of.GetSymbolInfo(named).Symbol as INamedTypeSymbol)) is { } code)
        {
            return new InitializerSpec(property.Name, code, NoClock, null, null);
        }

        return new InitializerSpec(
            property.Name, null, NoClock, SymbolLocation.From(initializer.Value.GetLocation()), CodeText.SingleLine(initializer.Value.ToString()));
    }

    /// <summary>
    ///     The C# that makes an initializer's value again wherever it is written — a constant, a value object's
    ///     <c>Create</c> or a constructor over constants, a static that never changes, a list of constants — or null: the
    ///     clock, a call that may answer differently each time, anything longer.
    /// </summary>
    internal static string? CodeOf(IPropertySymbol property, EqualsValueClauseSyntax initializer, SemanticModel model)
    {
        if (model.GetOperation(initializer) is not IPropertyInitializerOperation { Value: var value })
        {
            return null;
        }

        var inner = Unconverted(value);
        var constant = value.ConstantValue.HasValue ? value : inner;
        if (constant.ConstantValue.HasValue)
        {
            return constant.ConstantValue.Value is { } given ? Literal(given, constant.Type) : null;
        }

        if (inner is IInvocationOperation { Arguments.IsEmpty: true } or IInvalidOperation { Syntax: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } })
        {
            return null;
        }

        return Made(property, value) ?? Fixed(inner) ?? Unbound(initializer.Value, model, TypeMeant) ?? Listed(initializer.Value, model);
    }

    // `Amount.Zero`, `string.Empty`: a static field that is only read, or a static property that holds one value from the start.
    private static string? Fixed(IOperation value) => value switch
    {
        IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } field } when Reachable(field) =>
            Named(field.ContainingType) + "." + field.Name,
        IPropertyReferenceOperation { Property: { IsStatic: true, SetMethod: null } property }
            when Reachable(property) && (IsNamedCode(property) || HasBackingField(property)) =>
            Named(property.ContainingType) + "." + property.Name,
        _ => null,
    };

    // `Country.HU`, `Currency.EUR`, `Culture.Hu`: one of the set, compiled elsewhere, where a private backing field is not read.
    private static bool IsNamedCode(IPropertySymbol property) =>
        AggregateShape.IsIsoCode(property.ContainingType) && SymbolEqualityComparer.Default.Equals(property.Type, property.ContainingType);

    private static bool HasBackingField(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    // The type a call is made on. In `Label? Label { get; } = Label.Create("A")` the name is the property's too, and the
    // compiler, not seeing the generated Create, settles on neither: an initializer reads no instance member, so it is the type.
    private static INamedTypeSymbol? TypeMeant(ExpressionSyntax expression, SemanticModel model) =>
        model.GetSymbolInfo(expression).Symbol as INamedTypeSymbol ??
        (expression is IdentifierNameSyntax name
            ? model.LookupNamespacesAndTypes(name.SpanStart, name: name.Identifier.ValueText).OfType<INamedTypeSymbol>().FirstOrDefault()
            : null);

    // `[]` or `["A", "B"]`: a list of constants, written as the line wrote it.
    private static string? Listed(ExpressionSyntax expression, SemanticModel model)
    {
        if (expression is not CollectionExpressionSyntax list)
        {
            return null;
        }

        var written = new List<string>();
        foreach (var element in list.Elements)
        {
            if (element is not ExpressionElementSyntax { Expression: var item } ||
                model.GetConstantValue(item) is not { HasValue: true, Value: { } given } ||
                Literal(given, model.GetTypeInfo(item).Type) is not { } literal)
            {
                return null;
            }

            written.Add(literal);
        }

        return "[" + string.Join(", ", written) + "]";
    }

    // `new("")` or `Label.Create(0)`: a value object of C#'s nothing is the placeholder a constructor overwrites, as `""` is.
    private static bool MadeOfNothing(ExpressionSyntax expression, SemanticModel model)
    {
        var arguments = expression switch
        {
            InvocationExpressionSyntax call => call.ArgumentList,
            BaseObjectCreationExpressionSyntax creation => creation.ArgumentList,
            _ => null,
        };

        return arguments is { Arguments.Count: > 0 } &&
               arguments.Arguments.All(argument =>
                   model.GetConstantValue(argument.Expression) is { HasValue: true } constant &&
                   (constant.Value is null || IsNothing(constant.Value)));
    }

    // A value object made of constants: `Limit.Create(10000)`, `new Limit(10000)`, or `10000` through its implicit operator.
    private static string? Made(IPropertySymbol property, IOperation value)
    {
        switch (Unconverted(value))
        {
            case IConversionOperation { OperatorMethod: { } conversion, Operand: var operand }
                when Reachable(conversion) && Unconverted(operand).ConstantValue is { HasValue: true, Value: { } given } &&
                     Literal(given, Unconverted(operand).Type) is { } literal:
                return "(" + Named(property.Type) + ")(" + literal + ")";

            case IInvocationOperation { Instance: null, TargetMethod: var method } call
                when Reachable(method) && Arguments(call.Arguments) is { } arguments:
                return Named(method.ContainingType) + "." + method.Name + "(" + arguments + ")";

            case IObjectCreationOperation { Initializer: null, Constructor: { } constructor, Type: { } created } creation
                when Reachable(constructor) && Arguments(creation.Arguments) is { } arguments:
                return "new " + Named(created) + "(" + arguments + ")";

            default:
                return null;
        }
    }

    // `TankCapacity.Create(10000)` where Create is another generator's, which this one cannot see: the type is read, and
    // the call written as the line wrote it, its arguments constants.
    private static string? Unbound(ExpressionSyntax expression, SemanticModel model, Func<ExpressionSyntax, SemanticModel, INamedTypeSymbol?> typeOf)
    {
        if (expression is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax method } access } call ||
            model.GetSymbolInfo(call).Symbol is not null ||
            typeOf(access.Expression, model) is not { } type ||
            !Reachable(type))
        {
            return null;
        }

        var written = new StringBuilder();
        foreach (var argument in call.ArgumentList.Arguments)
        {
            if (!argument.RefKindKeyword.IsKind(SyntaxKind.None) ||
                model.GetConstantValue(argument.Expression) is not { HasValue: true } constant)
            {
                return null;
            }

            var literal = constant.Value is { } given ? Literal(given, model.GetTypeInfo(argument.Expression).Type) : "null";
            if (literal is null)
            {
                return null;
            }

            written.Append(written.Length == 0 ? "" : ", ");
            if (argument.NameColon is { } name)
            {
                written.Append('@').Append(name.Name.Identifier.ValueText).Append(": ");
            }

            written.Append(literal);
        }

        return Named(type) + "." + method.Identifier.ValueText + "(" + written + ")";
    }

    // Every argument a constant, named, so an optional one left out stays out.
    private static string? Arguments(IEnumerable<IArgumentOperation> arguments)
    {
        var written = new StringBuilder();
        foreach (var argument in arguments)
        {
            if (argument.ArgumentKind == ArgumentKind.DefaultValue)
            {
                continue;
            }

            if (argument.ArgumentKind != ArgumentKind.Explicit || argument.Parameter is not { } parameter ||
                !argument.Value.ConstantValue.HasValue)
            {
                return null;
            }

            var literal = argument.Value.ConstantValue.Value is { } given ? Literal(given, argument.Value.Type) : "null";
            if (literal is null)
            {
                return null;
            }

            written.Append(written.Length == 0 ? "" : ", ").Append('@').Append(parameter.Name).Append(": ").Append(literal);
        }

        return written.ToString();
    }

    // Clock.Now (a DateTimeOffset) or Clock.Now.UtcDateTime (a DateTime): the database's clock, in UTC.
    private static int Clock(IOperation operation) => Unconverted(operation) switch
    {
        IPropertyReferenceOperation { Instance: null, Property: { Name: "Now" } now } when IsRaskClock(now.ContainingType) => ClockOffset,
        IPropertyReferenceOperation { Property.Name: "UtcDateTime", Instance: { } moment } when Clock(moment) == ClockOffset => ClockUtc,
        _ => NoClock,
    };

    private static bool IsRaskClock(INamedTypeSymbol? type) =>
        type is { Name: "Clock" } && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask", StringComparison.Ordinal);

    // The value under the compiler's own conversions (to a nullable, a wider number), never under a user's operator.
    private static IOperation Unconverted(IOperation operation)
    {
        while (operation is IConversionOperation { OperatorMethod: null, IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    // C#'s own nothing, which a column needs no default for.
    private static bool IsNothing(object given) => given switch
    {
        bool flag => !flag,
        string text => text.Length == 0,
        char letter => letter == '\0',
        decimal number => number == 0m,
        double number => number == 0d,
        float number => number == 0f,
        _ => given is IConvertible convertible && convertible.ToDecimal(CultureInfo.InvariantCulture) == 0m,
    };

    // The constant as C# writes it, typed as the initializer typed it; null for one no literal says (NaN, infinity).
    private static string? Literal(object given, ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumeration)
        {
            return Number(given) is { } number ? "(" + Named(enumeration) + ")(" + number + ")" : null;
        }

        return given switch
        {
            string text => SymbolDisplay.FormatLiteral(text, quote: true),
            char letter => SymbolDisplay.FormatLiteral(letter, quote: true),
            bool flag => flag ? "true" : "false",
            _ => Number(given),
        };
    }

    private static string? Number(object given) => given switch
    {
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        uint number => number.ToString(CultureInfo.InvariantCulture) + "U",
        ulong number => number.ToString(CultureInfo.InvariantCulture) + "UL",
        short number => "(short)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        ushort number => "(ushort)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        byte number => "(byte)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        sbyte number => "(sbyte)(" + number.ToString(CultureInfo.InvariantCulture) + ")",
        decimal number => number.ToString(CultureInfo.InvariantCulture) + "m",
        double number when !double.IsNaN(number) && !double.IsInfinity(number) => number.ToString("R", CultureInfo.InvariantCulture) + "d",
        float number when !float.IsNaN(number) && !float.IsInfinity(number) => number.ToString("R", CultureInfo.InvariantCulture) + "f",
        _ => null,
    };

    // A method, constructor or operator the generated registry, in the same assembly, can call.
    private static bool Reachable(ISymbol symbol)
    {
        for (var current = symbol; current is not null and not INamespaceSymbol; current = current.ContainingSymbol)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    private static string Named(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void DeclareInitializers(StringBuilder source, Candidate entity)
    {
        foreach (var initializer in entity.Initializers)
        {
            if (initializer.Code is { } code)
            {
                source.Append("        global::Rask.Data.ConventionRegistry.DeclareDefault(typeof(").Append(entity.FullyQualifiedName)
                    .Append("), ").Append(CodeText.Literal(initializer.Property)).Append(", static () => ").Append(code).AppendLine(");");
            }
            else if (initializer.ClockKind != NoClock)
            {
                source.Append("        global::Rask.Data.ConventionRegistry.DeclareClockDefault(typeof(").Append(entity.FullyQualifiedName)
                    .Append("), ").Append(CodeText.Literal(initializer.Property)).Append(", ")
                    .Append(initializer.ClockKind == ClockUtc ? "true" : "false").AppendLine(");");
            }
        }
    }

    private static void ReportCSharpOnlyInitializers(SourceProductionContext context, IEnumerable<Candidate> entities)
    {
        foreach (var entity in entities)
        {
            foreach (var initializer in entity.Initializers)
            {
                if (initializer.CSharpOnlyAt is { } at)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rask304, at.ToLocation(), initializer.Shown, initializer.Property));
                }
            }
        }
    }

    /// <summary>A property's initializer: its default's code, the clock, or where C# alone starts it.</summary>
    private sealed record InitializerSpec(string Property, string? Code, int ClockKind, SymbolLocation? CSharpOnlyAt, string? Shown);
}
