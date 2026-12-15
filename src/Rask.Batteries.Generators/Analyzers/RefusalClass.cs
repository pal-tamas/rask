using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     A refusal class RASK373 rewrites: one that says nothing but its sentence, whole (<c>: Conflict</c>) or under one
///     field (<c>() : UnprocessableContent([new FieldFailure(S, [F])])</c>).
/// </summary>
internal sealed class RefusalClass
{
    private RefusalClass(string shape, ISymbol? member, string? field)
    {
        Shape = shape;
        Member = member;
        Field = field;
    }

    /// <summary><see cref="RefusalWhenAnalyzer.ConflictShape" /> or <see cref="RefusalWhenAnalyzer.FieldShape" />.</summary>
    public string Shape { get; }

    /// <summary>The static member its sentence reads, which the throw site must reach; null for a literal.</summary>
    public ISymbol? Member { get; }

    /// <summary>The field its failure names (<c>LastDay</c>, <c>Kind.SumInvoice</c>); field shape only.</summary>
    public string? Field { get; }

    public static RefusalClass? Read(
        ClassDeclarationSyntax declaration,
        INamedTypeSymbol type,
        SemanticModel model,
        INamedTypeSymbol conflict,
        INamedTypeSymbol unprocessable,
        INamedTypeSymbol fieldFailure,
        CancellationToken cancellationToken)
    {
        if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword) ||
            declaration.TypeParameterList is not null ||
            declaration.ParameterList is { Parameters.Count: > 0 } ||
            declaration.BaseList is not { Types.Count: 1 } bases ||
            declaration.Members.Count != 1 ||
            SentenceOf(declaration.Members[0]) is not { } sentence ||
            !SaysItself(sentence, model, cancellationToken, out var member))
        {
            return null;
        }

        var written = bases.Types[0];
        if (SymbolEqualityComparer.Default.Equals(type.BaseType, conflict) && written is SimpleBaseTypeSyntax)
        {
            return new RefusalClass(RefusalWhenAnalyzer.ConflictShape, member, null);
        }

        return SymbolEqualityComparer.Default.Equals(type.BaseType, unprocessable) &&
               written is PrimaryConstructorBaseTypeSyntax { ArgumentList.Arguments.Count: 1 } call &&
               FieldOf(call.ArgumentList.Arguments[0], sentence, model, fieldFailure, cancellationToken) is { } field
            ? new RefusalClass(RefusalWhenAnalyzer.FieldShape, member, field)
            : null;
    }

    // `public override string Sentence => S;` and nothing else on it.
    private static ExpressionSyntax? SentenceOf(MemberDeclarationSyntax member) =>
        member is PropertyDeclarationSyntax
        {
            Identifier.ValueText: "Sentence",
            AttributeLists.Count: 0,
            AccessorList: null,
            ExpressionBody.Expression: { } sentence,
        } property &&
        property.Modifiers.Count == 2 &&
        property.Modifiers.Any(SyntaxKind.PublicKeyword) &&
        property.Modifiers.Any(SyntaxKind.OverrideKeyword)
            ? sentence
            : null;

    // A string literal, or a static field or property read by its name — what a throw site elsewhere can say as well.
    private static bool SaysItself(ExpressionSyntax sentence, SemanticModel model, CancellationToken cancellationToken, out ISymbol? member)
    {
        member = null;
        if (sentence.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return true;
        }

        if (sentence is not (IdentifierNameSyntax or MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression }))
        {
            return false;
        }

        member = model.GetSymbolInfo(sentence, cancellationToken).Symbol;
        return member is IFieldSymbol { IsStatic: true, Type.SpecialType: SpecialType.System_String } or
            IPropertySymbol { IsStatic: true, IsIndexer: false, GetMethod: not null, Type.SpecialType: SpecialType.System_String };
    }

    // `[new FieldFailure(S, [F])]`, S the sentence the class says and F a constant field path.
    private static string? FieldOf(
        ArgumentSyntax argument,
        ExpressionSyntax sentence,
        SemanticModel model,
        INamedTypeSymbol fieldFailure,
        CancellationToken cancellationToken)
    {
        if (argument is not { NameColon: null, Expression: CollectionExpressionSyntax { Elements.Count: 1 } failures } ||
            failures.Elements[0] is not ExpressionElementSyntax { Expression: BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments.Count: 2 } created } ||
            created.ArgumentList!.Arguments[0] is not { NameColon: null } said ||
            created.ArgumentList.Arguments[1] is not { NameColon: null, Expression: CollectionExpressionSyntax { Elements.Count: 1 } fields } ||
            fields.Elements[0] is not ExpressionElementSyntax named ||
            !SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(created, cancellationToken).Type, fieldFailure) ||
            !SyntaxFactory.AreEquivalent(said.Expression, sentence))
        {
            return null;
        }

        return model.GetConstantValue(named.Expression, cancellationToken) is { HasValue: true, Value: string field } && RefusalField.IsPath(field)
            ? field
            : null;
    }
}
