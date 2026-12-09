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
///     RASK310 — a <c>Unique&lt;T, …&gt;</c> property whose type arguments do not say a key: a value Rask cannot store as one
///     column, an aggregate the row does not name (or names twice), a condition over another entity. RASK311 — a
///     <c>UniqueWhen&lt;T&gt;</c> condition, or a unique value object's <c>When</c>, that no index filter can hold.
/// </summary>
/// <remarks>
///     Both are errors: the index the property stands for would be made over something else, or not at all, and a save
///     would let through what the type says it refuses.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UniqueKeyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The id of the key's diagnostic.</summary>
    public const string KeyId = "RASK310";

    /// <summary>The id of the condition's diagnostic.</summary>
    public const string ConditionId = "RASK311";

    private static readonly DiagnosticDescriptor KeyRule = new(
        KeyId,
        "A unique value's type arguments do not say its key",
        "'{0}.{1}' is {2}: {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Unique<T, …> is stored as T's column, unique within what its other type arguments name: the tenant, an "
                     + "aggregate the row belongs to or references (its one BelongsTo, its parent, or its {Aggregate}Id), and "
                     + "a UniqueWhen<T> condition over the row's own entity. A type argument that names none of these, or one "
                     + "the row names twice, would make the index over something else.",
        helpLinkUri: DiagnosticHelp.Link(KeyId));

    private static readonly DiagnosticDescriptor ConditionRule = new(
        ConditionId,
        "A unique value's condition is no index filter",
        "The condition of '{0}' cannot be an index's filter: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A UniqueWhen<T> condition, or a unique value object's When, becomes the unique index's filter, which "
                     + "every database holds only as the row's own columns compared with constants, joined by &&: "
                     + "p => p.Api == Distribution && p.State == QueuedFileState.Waiting. A method call, a ||, or a value "
                     + "read from outside the row is not one.",
        helpLinkUri: DiagnosticHelp.Link(ConditionId));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(KeyRule, ConditionRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Values.Unique`1") is null)
            {
                return;
            }

            start.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
            start.RegisterSyntaxNodeAction(AnalyzeCondition, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration);
        });
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsStatic || property.ContainingType is not { } entity || !AggregateShape.IsEntity(entity) ||
            UniqueShape.Of(property.Type) is not { } unique)
        {
            return;
        }

        var location = property.Locations.FirstOrDefault() ?? Location.None;
        void Report(string what, string why) =>
            context.ReportDiagnostic(Diagnostic.Create(KeyRule, location, entity.Name, property.Name, what, why));

        if (!UniqueShape.StoredAsOneColumn(unique.TypeArguments[0]))
        {
            Report("unique over " + unique.TypeArguments[0].Name,
                "a unique value is a value object of one value, a typed id or a plain value, stored as one column");
        }

        foreach (var argument in unique.TypeArguments.Skip(1))
        {
            var part = UniqueShape.PartOf(entity, argument);
            switch (part.Kind)
            {
                case UniquePartKind.Unknown:
                    Report("unique within " + argument.Name,
                        argument.Name + " is no tenant, no aggregate and no UniqueWhen<" + entity.Name + "> condition");
                    break;
                case UniquePartKind.Condition when !SymbolEqualityComparer.Default.Equals(part.Type, entity):
                    Report("unique among the rows " + argument.Name + " keeps",
                        argument.Name + " is a condition over " + part.Type?.Name + ", not over " + entity.Name);
                    break;
                case UniquePartKind.Aggregate:
                    var keys = UniqueShape.KeysTo(entity, part.Type!);
                    if (keys.Count == 0)
                    {
                        Report("unique within " + argument.Name,
                            entity.Name + " neither belongs to nor refers to " + argument.Name + " — give it a BelongsTo<" + argument.Name + ">");
                    }
                    else if (keys.Count > 1)
                    {
                        Report("unique within " + argument.Name,
                            entity.Name + " refers to " + argument.Name + " " + keys.Count + " times (" + string.Join(", ", keys)
                            + "), so which one is the key is ambiguous");
                    }

                    break;
            }
        }

        if (UniqueShape.DerivedOf(property.Type) is { } derived && UniqueValueGenerator.WhenOf(derived) is { } over &&
            !SymbolEqualityComparer.Default.Equals(over, entity))
        {
            Report("a " + derived.Name, derived.Name + "'s When is over " + over.Name + ", so it holds only on " + over.Name);
        }
    }

    // UniqueWhen<T>'s base constructor argument, or a unique value object's When.
    private static void AnalyzeCondition(SyntaxNodeAnalysisContext context)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol type)
        {
            return;
        }

        ExpressionSyntax? rows = null;
        if (UniqueShape.ConditionOf(type) is not null)
        {
            rows = declaration.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault()?.ArgumentList.Arguments.FirstOrDefault()?.Expression
                   ?? declaration.Members.OfType<ConstructorDeclarationSyntax>()
                       .Select(static c => c.Initializer?.ArgumentList.Arguments.FirstOrDefault()?.Expression)
                       .FirstOrDefault(static e => e is not null);
        }
        else if (UniqueShape.DerivedOf(type) is not null)
        {
            rows = declaration.Members.OfType<PropertyDeclarationSyntax>()
                .Where(static p => string.Equals(p.Identifier.ValueText, "When", StringComparison.Ordinal))
                .Select(static p => p.ExpressionBody?.Expression ??
                                    p.AccessorList?.Accessors.FirstOrDefault()?.ExpressionBody?.Expression)
                .FirstOrDefault(static e => e is not null);
        }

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
