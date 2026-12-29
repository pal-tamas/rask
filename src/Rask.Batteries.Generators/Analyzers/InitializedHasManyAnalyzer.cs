using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK201 — children declared another way than the one, <c>public HasMany&lt;Chip&gt; Chips { get; } = [];</c>:
///     started with <c>= new()</c> or <c>= new HasMany&lt;Chip&gt;()</c>, or declared <c>partial</c> with no other half.
/// </summary>
/// <remarks>
///     Every form is the same property over the same backing field, so EF Core maps them alike and the move is no
///     migration. This rule, and its quick-fix with Fix all, leave one way to declare the children. A suggestion
///     everywhere, an error under <c>&lt;RaskStrict&gt;</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class InitializedHasManyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK201";

    private const string MetadataName = "Rask.Data.HasMany`1";

    /// <summary>A HasMany not declared with = []: '{0}.{1}' declares its children another way — declare 'HasMany&lt;{2}&gt; {1} {{ get; }} = [];'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = new();   // RASK201
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A HasMany not declared with = []",
        "'{0}.{1}' declares its children another way — declare 'HasMany<{2}> {1} {{ get; }} = [];'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "public HasMany<Chip> Chips { get; } = []; is the one way to declare an aggregate's children: "
                     + "= new(), = new HasMany<Chip>() and a partial declaration say the same thing another way. Every "
                     + "form is the same property over the same backing field EF Core maps, so the move is no "
                     + "migration. A suggestion; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(MetadataName) is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.PropertyDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var declaration = (PropertyDeclarationSyntax)context.Node;
        if (!IsDeclaredAnotherWay(declaration) ||
            declaration.Parent is not (ClassDeclarationSyntax or RecordDeclarationSyntax or StructDeclarationSyntax) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { IsStatic: false, PartialImplementationPart: null } property ||
            !IsHasMany(property.Type) ||
            property.Type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return;
        }

        var child = ((INamedTypeSymbol)property.Type).TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule, declaration.Identifier.GetLocation(), property.ContainingType.Name, property.Name, child));
    }

    // A bare `{ get; }` that is `partial` with no initializer, or starts with an empty `new()` / `new HasMany<X>()`: the
    // shapes `{ get; } = [];` says the same as. An implementing half the author wrote (a body) is theirs to keep.
    private static bool IsDeclaredAnotherWay(PropertyDeclarationSyntax declaration) =>
        !declaration.Modifiers.Any(SyntaxKind.StaticKeyword) &&
        declaration is { ExpressionBody: null, AccessorList.Accessors.Count: 1 } &&
        declaration.AccessorList.Accessors[0] is { Body: null, ExpressionBody: null, Modifiers.Count: 0 } get &&
        get.Keyword.IsKind(SyntaxKind.GetKeyword) &&
        (declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            ? declaration.Initializer is null
            : declaration.Initializer?.Value is { } value && IsEmptyCreation(value));

    private static bool IsEmptyCreation(ExpressionSyntax value) => value switch
    {
        ImplicitObjectCreationExpressionSyntax created => created.ArgumentList.Arguments.Count == 0 && created.Initializer is null,
        ObjectCreationExpressionSyntax created =>
            (created.ArgumentList is null || created.ArgumentList.Arguments.Count == 0) && created.Initializer is null,
        _ => false,
    };

    private static bool IsHasMany(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "HasMany", Arity: 1 } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
}
