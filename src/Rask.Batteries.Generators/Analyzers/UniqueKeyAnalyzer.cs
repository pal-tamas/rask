using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK323 — a unique property whose type arguments do not say a key: a <c>Unique&lt;…&gt;</c> value Rask cannot store
///     as one column, or an aggregate the row does not name (or names twice); an <c>Exclusive&lt;…&gt;</c> value that is no
///     range, or whose type arguments name what the row does not hold once. RASK324 — a <c>UniqueWhen&lt;TEntity&gt;.When</c>
///     or <c>ExclusiveWhen&lt;TEntity&gt;.When</c> no filter can hold. RASK327 — a value whose <c>When</c> reads another entity
///     than the one holding it, or whose <c>UniqueRefused&lt;THolder&gt;</c> takes another entity's read face.
/// </summary>
/// <remarks>
///     All are errors: the index the property stands for would be made over something else, or not at all, and a save
///     would let through what the type says it refuses.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UniqueKeyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The id of the key's diagnostic.</summary>
    public const string KeyId = "RASK323";

    /// <summary>The id of the condition's diagnostic.</summary>
    public const string ConditionId = "RASK324";

    /// <summary>The id of the diagnostic of a condition held by another entity.</summary>
    public const string HolderId = "RASK327";

    /// <summary>A unique or exclusive value's type arguments do not say its key: '{0}.{1}' is {2}: {3}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique<Warehouse>;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductCode Code { get; private set; }   // RASK323
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Warehouse : Aggregate<WarehouseId> { }
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique<Warehouse>;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public BelongsTo<Warehouse> Warehouse { get; private set; }
    ///
    ///     public ProductCode Code { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor KeyRule = new(
        KeyId,
        "A unique or exclusive value's type arguments do not say its key",
        "'{0}.{1}' is {2}: {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Unique<…> on a value object is unique within what its type arguments "
                     + "name: the tenant, an aggregate the row belongs to or references (its one BelongsTo, its parent, or its "
                     + "{Aggregate}Id). A type argument that names neither, or one the row names twice, would make the index "
                     + "over something else. The value is one column. Exclusive<…> on a range value object reads its type "
                     + "arguments alike, and a value type among them names the one property of the row that holds it.",
        helpLinkUri: DiagnosticHelp.Link(KeyId));

    /// <summary>A unique or exclusive value's condition is no filter: The condition of '{0}' cannot be an index's filter: {1}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using System.Linq.Expressions;
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique, UniqueWhen<Product>
    /// {
    ///     public static Expression<Func<Product, bool>> When => p => p.Archived || p.Stock == 0;   // RASK324
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductCode Code { get; private set; }
    ///
    ///     public bool Archived { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using System.Linq.Expressions;
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique, UniqueWhen<Product>
    /// {
    ///     public static Expression<Func<Product, bool>> When => p => !p.Archived;
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductCode Code { get; private set; }
    ///
    ///     public bool Archived { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor ConditionRule = new(
        ConditionId,
        "A unique or exclusive value's condition is no filter",
        "The condition of '{0}' cannot be an index's filter: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A UniqueWhen<TEntity>'s When becomes the unique index's filter, an ExclusiveWhen<TEntity>'s the "
                     + "exclusive range's, which "
                     + "every database holds only as the row's own columns compared with constants, joined by &&: "
                     + "p => p.Api == Distribution && p.State == QueuedFileState.Waiting. A method call, a ||, or a value "
                     + "read from outside the row is not one.",
        helpLinkUri: DiagnosticHelp.Link(ConditionId));

    /// <summary>A unique or exclusive value's condition or refusal reads another entity: '{0}.{1}' holds {2}, whose {3}: {4}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using System.Linq.Expressions;
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique, UniqueWhen<Product>
    /// {
    ///     public static Expression<Func<Product, bool>> When => p => !p.Archived;
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductCode Code { get; private set; }
    ///
    ///     public bool Archived { get; private set; }
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public ProductCode Code { get; private set; }   // RASK327
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using System.Linq.Expressions;
    ///
    /// public sealed partial record ProductCode(string Value) : Text(Value), Unique, UniqueWhen<Product>
    /// {
    ///     public static Expression<Func<Product, bool>> When => p => !p.Archived;
    /// }
    ///
    /// public sealed partial record OrderReference(string Value) : Text(Value), Unique;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductCode Code { get; private set; }
    ///
    ///     public bool Archived { get; private set; }
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public OrderReference Reference { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor HolderRule = new(
        HolderId,
        "A unique or exclusive value's condition or refusal reads another entity",
        "'{0}.{1}' holds {2}, whose {3}: {4}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A value object saying UniqueWhen<TEntity> or ExclusiveWhen<TEntity> holds among the rows its When keeps, which are "
                     + "TEntity's: held by any other entity its index would have no filter to read. One saying "
                     + "UniqueRefused<THolder> is refused with a sentence of the row that holds it, handed as THolder — the "
                     + "read face of the entity holding the value: held by any other entity, that row is another type. Hold "
                     + "it on that entity only, or give the other entity a value of its own.",
        helpLinkUri: DiagnosticHelp.Link(HolderId));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(KeyRule, ConditionRule, HolderRule);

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

            start.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
            start.RegisterSyntaxNodeAction(AnalyzeCondition, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration, SyntaxKind.StructDeclaration);
        });
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsStatic || property.ContainingType is not { } entity || !AggregateShape.IsEntity(entity))
        {
            return;
        }

        if (ExclusiveShape.UseOf(property.Type) is { } exclusive)
        {
            AnalyzeExclusive(context, property, entity, exclusive);
        }

        if (UniqueShape.UseOf(property.Type) is not { } use)
        {
            return;
        }

        var location = property.Locations.FirstOrDefault() ?? Location.None;
        void Report(string what, string why) =>
            context.ReportDiagnostic(Diagnostic.Create(KeyRule, location, entity.Name, property.Name, what, why));

        if (!UniqueShape.StoredAsOneColumn(use.Declared))
        {
            Report("unique over " + use.Declared.Name,
                "a unique value is a value object of one value or a typed id, stored as one column");
        }

        foreach (var argument in use.Scope)
        {
            ReportPart(entity, argument, Report);
        }

        if (use.When is { } over && !SymbolEqualityComparer.Default.Equals(over, entity))
        {
            ReportHolder(context, location, entity, property, use.Declared, over);
        }

        if (UniqueShape.RefusedHolderOf(use.Declared) is { } holder && !UniqueShape.IsReadFaceOf(holder, entity))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                HolderRule, location, entity.Name, property.Name, use.Declared.Name, "Refused takes " + holder.Name,
                "the row it clashes with is " + ReadFaceName.Of(entity)));
        }
    }

    // An Exclusive<…> range: a range of two columns, each type argument the tenant, an aggregate the row names once, or
    // a value one property of the row holds.
    private static void AnalyzeExclusive(SymbolAnalysisContext context, IPropertySymbol property, INamedTypeSymbol entity, UniqueUse use)
    {
        var location = property.Locations.FirstOrDefault() ?? Location.None;
        void Report(string what, string why) =>
            context.ReportDiagnostic(Diagnostic.Create(KeyRule, location, entity.Name, property.Name, what, why));

        if (!ExclusiveShape.IsRange(use.Declared))
        {
            Report("exclusive over " + use.Declared.Name,
                "an exclusive value is a range of two columns — a record deriving from Range, or a DateRange");
        }

        foreach (var argument in use.Scope)
        {
            var part = ExclusiveShape.PartOf(entity, argument);
            if (part.Kind != UniquePartKind.Value)
            {
                ReportPart(entity, argument, Report, "exclusive within ");
                continue;
            }

            var held = ExclusiveShape.ValueProperties(entity, part.Type!);
            if (held.Count != 1)
            {
                Report("exclusive within " + argument.Name, held.Count == 0
                    ? argument.Name + " is neither the tenant, an aggregate, nor held by a property of " + entity.Name
                    : entity.Name + " holds " + argument.Name + " " + held.Count + " times (" + string.Join(", ", held)
                      + "), so which one is the key is ambiguous");
            }
        }

        if (use.When is { } over && !SymbolEqualityComparer.Default.Equals(over, entity))
        {
            ReportHolder(context, location, entity, property, use.Declared, over);
        }
    }

    // A When that reads another entity than the one holding the value.
    private static void ReportHolder(
        SymbolAnalysisContext context, Location location, INamedTypeSymbol entity, IPropertySymbol property, INamedTypeSymbol value, INamedTypeSymbol over) =>
        context.ReportDiagnostic(Diagnostic.Create(
            HolderRule, location, entity.Name, property.Name, value.Name, "When reads " + over.Name, "it holds among " + over.Name + "'s rows only"));

    private static void ReportPart(INamedTypeSymbol entity, ITypeSymbol argument, Action<string, string> report, string within = "unique within ")
    {
        var part = UniqueShape.PartOf(entity, argument);
        if (part.Kind == UniquePartKind.Unknown)
        {
            report(within + argument.Name, argument.Name + " is neither the tenant nor an aggregate");
            return;
        }

        if (part.Kind != UniquePartKind.Aggregate)
        {
            return;
        }

        var keys = UniqueShape.KeysTo(entity, part.Type!);
        if (keys.Count == 0)
        {
            report(within + argument.Name,
                entity.Name + " neither belongs to nor refers to " + argument.Name + " — give it a BelongsTo<" + argument.Name + ">");
        }
        else if (keys.Count > 1)
        {
            report(within + argument.Name,
                entity.Name + " refers to " + argument.Name + " " + keys.Count + " times (" + string.Join(", ", keys)
                + "), so which one is the key is ambiguous");
        }
    }

    // A UniqueWhen<TEntity>'s or ExclusiveWhen<TEntity>'s static When.
    private static void AnalyzeCondition(SyntaxNodeAnalysisContext context)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol type ||
            (UniqueShape.WhenOf(type) is null && ExclusiveShape.WhenOf(type) is null))
        {
            return;
        }

        var rows = declaration.Members.OfType<PropertyDeclarationSyntax>()
            .Where(static p => string.Equals(p.Identifier.ValueText, "When", StringComparison.Ordinal))
            .Select(static p => p.ExpressionBody?.Expression ??
                                p.AccessorList?.Accessors.FirstOrDefault()?.ExpressionBody?.Expression)
            .FirstOrDefault(static e => e is not null);
        if (rows is null || Lambda(context.SemanticModel.GetOperation(rows, context.CancellationToken)) is not { } lambda ||
            lambda.Symbol.Parameters.Length != 1)
        {
            return;
        }

        if (Returned(lambda) is not { } body)
        {
            context.ReportDiagnostic(Diagnostic.Create(ConditionRule, rows.GetLocation(), type.Name, "it is no single expression"));
            return;
        }

        if (Refusal(body, lambda.Symbol.Parameters[0]) is var (at, why))
        {
            context.ReportDiagnostic(Diagnostic.Create(ConditionRule, at.Syntax.GetLocation(), type.Name, why));
        }
    }

    // The first part of the condition no index filter holds, and why; null when all of it is one.
    private static (IOperation At, string Why)? Refusal(IOperation term, IParameterSymbol row)
    {
        term = Unwrapped(term)!;
        switch (term)
        {
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.And } both:
                return Refusal(both.LeftOperand, row) ?? Refusal(both.RightOperand, row);
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalOr or BinaryOperatorKind.Or }:
                return (term, "it joins with ||, which a filtered index cannot hold");
            case IBinaryOperation comparison when IsComparison(comparison.OperatorKind):
                var left = Column(comparison.LeftOperand, row);
                var right = Column(comparison.RightOperand, row);
                return (left && IsConstant(comparison.RightOperand)) || (right && IsConstant(comparison.LeftOperand))
                    ? null
                    : (term, "it does not compare one of the row's columns with a constant");
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not } not when Column(not.Operand, row) && IsBoolean(not.Operand):
                return null;
            default:
                return Column(term, row) && IsBoolean(term) ? null : (term, "'" + term.Syntax + "' is not a column compared with a constant");
        }
    }

    private static bool IsComparison(BinaryOperatorKind kind) => kind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
        or BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;

    private static bool IsBoolean(IOperation operation) => Unwrapped(operation)?.Type?.SpecialType == SpecialType.System_Boolean;

    // `p.State`, `p.Plate.Value`: a member path from the row.
    private static bool Column(IOperation operation, IParameterSymbol row)
    {
        var current = Strip(operation);
        if (current is not IPropertyReferenceOperation and not IFieldReferenceOperation)
        {
            return false;
        }

        while (current is IMemberReferenceOperation { Instance: { } instance })
        {
            current = Strip(instance);
        }

        return current is IParameterReferenceOperation parameter && SymbolEqualityComparer.Default.Equals(parameter.Parameter, row);
    }

    // A literal, a constant, an enum member, a static readonly field: what the model writes into the filter once — never
    // a static property, which may be a clock (DateTime.UtcNow).
    private static bool IsConstant(IOperation operation)
    {
        var stripped = Strip(operation);
        return stripped.ConstantValue.HasValue ||
               stripped is IDefaultValueOperation ||
               stripped is IFieldReferenceOperation { Field: { IsStatic: true } field } && (field.IsConst || field.IsReadOnly);
    }

    // Under every conversion, a user-defined one too: `p.Plate == "ABC"` through a value object's own conversion.
    private static IOperation Strip(IOperation operation)
    {
        while (operation is IConversionOperation conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }
}
