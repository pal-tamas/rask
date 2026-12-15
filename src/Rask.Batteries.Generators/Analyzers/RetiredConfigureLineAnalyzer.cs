using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK303 — a line of an entity's <c>Configure</c> that Rask no longer takes, because something else says it:
///     <c>b.Default(x =&gt; x.Limit, Limit.Create(10000))</c> is the property's initializer, <c>= Limit.Create(10000)</c>;
///     <c>b.WhenReferenced("…")</c> and <c>b.WhenMissing("…")</c> are Rask's own sentence, made of the two types' names.
/// </summary>
/// <remarks>
///     Read from the syntax, since the methods are gone and the line no longer binds: a <c>Default</c>, <c>WhenReferenced</c>
///     or <c>WhenMissing</c> called on an EF Core entity or relationship builder, in a project that references Rask.Data. A
///     <c>Default</c> is reported only as a whole statement over a property declared in the same file, which the
///     quick-fix (and Fix all) gives the initializer; a <c>WhenReferenced</c> or <c>WhenMissing</c> anywhere, which it
///     deletes.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredConfigureLineAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK303";

    /// <summary>The diagnostic property holding the initializer to write: <c>Limit.Create(10000)</c>. Absent for a deletion.</summary>
    public const string InitializerProperty = "Initializer";

    private const string Builders = "Microsoft.EntityFrameworkCore.Metadata.Builders";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A Configure line something else says",
        "'{0}' {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A column's default is its property's initializer — `= Limit.Create(10000)`, `= Clock.Now` — and the "
                     + "sentence a refused delete or a missing reference says is Rask's own, made of the two types' "
                     + "[DisplayName]s. b.Default(…), WhenReferenced(…) and WhenMissing(…) are gone: the quick-fix moves the "
                     + "default onto the property and deletes the rest.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.ConventionRegistry") is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } access ||
            name is not ("Default" or "WhenReferenced" or "WhenMissing") ||
            context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type is not INamedTypeSymbol builder ||
            !string.Equals(builder.ContainingNamespace?.ToDisplayString(), Builders, StringComparison.Ordinal) ||
            !IsRasksOrNone(context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol))
        {
            return;
        }

        if (!string.Equals(name, "Default", StringComparison.Ordinal))
        {
            if (builder.Name is "EntityTypeBuilder" or "ReferenceCollectionBuilder" or "ReferenceReferenceBuilder")
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule, call.GetLocation(), name + "(…)", "is Rask's own sentence now, made of the types' names: delete it"));
            }

            return;
        }

        if (builder is not { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } ||
            call.Parent is not ExpressionStatementSyntax ||
            call.ArgumentList.Arguments.Count != 2 ||
            Picked(call.ArgumentList.Arguments[0].Expression) is not { } member ||
            builder.TypeArguments[0].GetMembers(member).OfType<IPropertySymbol>().FirstOrDefault() is not { } property ||
            property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken) is not PropertyDeclarationSyntax declaration ||
            declaration.SyntaxTree != call.SyntaxTree ||
            declaration.AccessorList is null)
        {
            return;
        }

        var value = call.ArgumentList.Arguments[1].Expression switch
        {
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0, ExpressionBody: { } body } => body,
            var given => given,
        };

        if (Skipped(value, property, context.SemanticModel, context.CancellationToken) is { } why)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, call.GetLocation(), "Default(…)", why));
            return;
        }

        var initializer = Initializer(value, property.Type, context.SemanticModel, context.CancellationToken);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            call.GetLocation(),
            new[] { declaration.GetLocation() },
            ImmutableDictionary<string, string?>.Empty.Add(InitializerProperty, initializer),
            "Default(…)", "is " + member + "'s initializer now: '" + member + " { … } = " + initializer + ";'"));
    }

    // Why the default writes no initializer and the line just goes — or null when it writes one:
    // C#'s own default (`= false` is CA1805), a value object (its factory sets it; an initializer is RASK150's
    // placeholder), or a value of a type the property cannot take.
    private static string? Skipped(ExpressionSyntax value, IPropertySymbol property, SemanticModel model, CancellationToken cancellationToken)
    {
        if (IsDefaultOf(value, property.Type, model, cancellationToken))
        {
            return "is " + property.Name + "'s C# default already: delete it";
        }

        if (property.Type is INamedTypeSymbol named && AggregateShape.IsValueRecord(Underlying(named)))
        {
            return "starts value object " + property.Name + ", which its factory sets: delete it";
        }

        return model.GetTypeInfo(value, cancellationToken).Type is { TypeKind: not TypeKind.Error } given &&
               !Converts(value, property.Type, model) && !IsMomentToDateTime(given, property.Type)
            ? "is a '" + given.ToDisplayString() + "', which " + property.Name + " cannot hold: set it in the factory and delete it"
            : null;
    }

    // The value as the property's type takes it: `Clock.Now` (a DateTimeOffset) on a DateTime is `Clock.Now.UtcDateTime`.
    private static string Initializer(ExpressionSyntax value, ITypeSymbol property, SemanticModel model, CancellationToken cancellationToken)
    {
        var written = value.WithoutTrivia().ToString();
        if (model.GetTypeInfo(value, cancellationToken).Type is not { } given || !IsMomentToDateTime(given, property) ||
            Converts(value, property, model))
        {
            return written;
        }

        return value is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax
            ? written + ".UtcDateTime"
            : "(" + written + ").UtcDateTime";
    }

    // As C# reads `= value` on the property: a constant fits a narrower number (`= 10` on a short).
    private static bool Converts(ExpressionSyntax value, ITypeSymbol property, SemanticModel model) =>
        model.ClassifyConversion(value, property).IsImplicit;

    private static bool IsMomentToDateTime(ITypeSymbol given, ITypeSymbol property) =>
        given.SpecialType == SpecialType.None && given is { Name: "DateTimeOffset", ContainingNamespace.Name: "System" } &&
        (property is INamedTypeSymbol named ? Underlying(named) : property).SpecialType == SpecialType.System_DateTime;

    // `int?` → `int`; any other type itself.
    private static INamedTypeSymbol Underlying(INamedTypeSymbol type) =>
        type is { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } && type.TypeArguments[0] is INamedTypeSymbol inner
            ? inner
            : type;

    // `default`, `null` on a reference or nullable, `false`, a zero, '\0' on a value type that is not nullable: what C#
    // starts the member with anyway.
    private static bool IsDefaultOf(ExpressionSyntax value, ITypeSymbol property, SemanticModel model, CancellationToken cancellationToken)
    {
        if (value.IsKind(SyntaxKind.DefaultLiteralExpression) || value is DefaultExpressionSyntax)
        {
            return true;
        }

        if (model.GetConstantValue(value, cancellationToken) is not { HasValue: true } constant)
        {
            return false;
        }

        if (constant.Value is null)
        {
            return !property.IsValueType || property.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        }

        if (!property.IsValueType || property.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return false;
        }

        return constant.Value switch
        {
            bool flag => !flag,
            char letter => letter == '\0',
            int number => number == 0,
            long number => number == 0,
            uint number => number == 0,
            ulong number => number == 0,
            short number => number == 0,
            ushort number => number == 0,
            byte number => number == 0,
            sbyte number => number == 0,
            decimal number => number == 0m,
            double number => number.Equals(0d),
            float number => number.Equals(0f),
            _ => false,
        };
    }

    // Unbound (the method is gone), or Rask's own still bound where its internals are seen.
    private static bool IsRasksOrNone(ISymbol? symbol) =>
        symbol is null ||
        string.Equals(symbol.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);

    // x => x.Limit: the member's name.
    private static string? Picked(ExpressionSyntax expression) => expression switch
    {
        SimpleLambdaExpressionSyntax { Parameter.Identifier.ValueText: var parameter, ExpressionBody: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax target, Name: IdentifierNameSyntax picked } }
            when string.Equals(target.Identifier.ValueText, parameter, StringComparison.Ordinal) => picked.Identifier.ValueText,
        _ => null,
    };
}
