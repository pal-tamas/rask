using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK201 — children declared the older way, <c>public HasMany&lt;Chip&gt; Chips { get; } = new();</c>, where
///     <c>public partial HasMany&lt;Chip&gt; Chips { get; }</c> says the same and Rask writes the <c>= new()</c>.
/// </summary>
/// <remarks>
///     Both compile to the same property over the same backing field, so EF Core maps them alike and the move is no
///     migration. The older form keeps compiling for a release; this rule, and its quick-fix with Fix all, leave one way
///     to declare the children. A suggestion everywhere, an error under <c>&lt;RaskStrict&gt;</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class InitializedHasManyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK201";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A HasMany started by hand",
        "'{0}.{1}' starts its children by hand — declare 'partial HasMany<{2}> {1} {{ get; }}', which Rask completes",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "public HasMany<Chip> Chips { get; } = new(); is the older way to declare an aggregate's children. "
                     + "Declare public partial HasMany<Chip> Chips { get; } in a partial class and Rask writes the empty "
                     + "collection it starts as: the same property, the same backing field EF Core maps, no migration. "
                     + "A suggestion; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(HasManyGenerator.MetadataName) is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.PropertyDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var declaration = (PropertyDeclarationSyntax)context.Node;
        if (!IsStartedByHand(declaration) ||
            declaration.Parent is not (ClassDeclarationSyntax or RecordDeclarationSyntax or StructDeclarationSyntax) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { IsStatic: false } property ||
            !HasManyGenerator.IsHasMany(property.Type) ||
            property.Type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return;
        }

        var child = ((INamedTypeSymbol)property.Type).TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule, declaration.Identifier.GetLocation(), property.ContainingType.Name, property.Name, child));
    }

    // `{ get; } = new();`, `= new HasMany<X>();`, `= [];` — nothing on it the generated half would not write.
    private static bool IsStartedByHand(PropertyDeclarationSyntax declaration) =>
        !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
        !declaration.Modifiers.Any(SyntaxKind.StaticKeyword) &&
        declaration is { ExpressionBody: null, AccessorList.Accessors.Count: 1, Initializer.Value: var value } &&
        declaration.AccessorList.Accessors[0] is { Body: null, ExpressionBody: null, Modifiers.Count: 0 } get &&
        get.Keyword.IsKind(SyntaxKind.GetKeyword) &&
        IsEmpty(value);

    private static bool IsEmpty(ExpressionSyntax value) => value switch
    {
        CollectionExpressionSyntax collection => collection.Elements.Count == 0,
        ImplicitObjectCreationExpressionSyntax created => created.ArgumentList.Arguments.Count == 0 && created.Initializer is null,
        ObjectCreationExpressionSyntax created =>
            (created.ArgumentList is null || created.ArgumentList.Arguments.Count == 0) && created.Initializer is null,
        _ => false,
    };
}
