using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK150 — a required value object of an aggregate or an entity starts from a placeholder:
///     <c>public DriverName Name { get; private set; } = DriverName.Create("Unknown");</c>.
/// </summary>
/// <remarks>
///     The initializer is what a row holds before anything sets it, so it is what a new form over the generated model
///     starts from (the field shows <c>Unknown</c>) and what the save's rules are asked about when a path forgets to
///     set it — a made-up value passing as a real one. No initializer says what is true: there is no value until the
///     aggregate's factory or the form gives one, and a required field starts empty — CS8618 is suppressed on a private
///     or init setter (RASKSUP004) and RASK198 checks every factory sets it. A nullable property, a get-only one and
///     generated code are left alone.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PlaceholderValueObjectAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK150: A required value object starts from a placeholder.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; } = ProductName.Create("Unknown");   // RASK150
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask150 = new(
        "RASK150",
        "A required value object starts from a placeholder",
        "'{0}' on '{1}' starts as a made-up '{2}': the rules are asked about it as though someone gave it — leave it without an initializer and set it in the factory",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A non-nullable value-object property of an aggregate or an entity whose initializer makes a value "
                     + "(X.Create(\"Unknown\")) gives every new row, and every new form over the generated model, that "
                     + "value as if someone had entered it. Leave it without an initializer and set it where the aggregate is made.",
        helpLinkUri: DiagnosticHelp.Link("RASK150"));

    /// <summary>The fix starting the member as <c>null!</c>, for one whose setter is public.</summary>
    public const string NullForgiven = "NullForgiven";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask150);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var holders = new Holders(start.Compilation);
            start.RegisterSyntaxNodeAction(c => Analyze(c, holders), SyntaxKind.PropertyDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, Holders holders)
    {
        var declaration = (PropertyDeclarationSyntax)context.Node;
        if (declaration.Initializer is not { } initializer || FactorySetMembers.IsNullForgiven(initializer.Value) ||
            IsColumnDefault(initializer.Value, context.SemanticModel, context.CancellationToken) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } property ||
            property is { IsStatic: true } or { SetMethod: null } || AggregateShape.IsStamp(property) ||
            property.Type is not INamedTypeSymbol { IsReferenceType: true } held ||
            property.NullableAnnotation == NullableAnnotation.Annotated ||
            !AggregateShape.IsValueRecord(held) ||
            !AggregateShape.IsEntity(property.ContainingType))
        {
            return;
        }

        // A member CS8618 is suppressed on loses its initializer; one with a public setter is started as `null!`.
        var fix = FactorySetMembers.IsMember(property, holders, context.CancellationToken) ? NullForgivenInitializerAnalyzer.Remove : NullForgiven;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask150,
            initializer.Value.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(NullForgivenInitializerAnalyzer.FixProperty, fix),
            property.Name,
            property.ContainingType.Name,
            held.Name));
    }

    // `YardCapacity.Create(10000)`: made of numbers, flags or enum values only, it is the column's default (the model
    // generator registers it), not a made-up name — a text placeholder ("Unknown") is still one.
    private static bool IsColumnDefault(ExpressionSyntax value, SemanticModel model, System.Threading.CancellationToken cancellationToken)
    {
        var arguments = value switch
        {
            InvocationExpressionSyntax call => call.ArgumentList.Arguments,
            BaseObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
            _ => default,
        };

        if (arguments.Count == 0)
        {
            return false;
        }

        foreach (var argument in arguments)
        {
            if (model.GetConstantValue(argument.Expression, cancellationToken) is not { HasValue: true, Value: { } constant } ||
                constant is string or char)
            {
                return false;
            }
        }

        return true;
    }
}
