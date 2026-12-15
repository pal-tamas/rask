using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The members of a Rask domain type that hold a value without an initializer: EF Core materializes them, and the
///     type's factories set them. What RASKSUP004 spares CS8618 on, what RASK198 checks every factory sets, and what
///     RASK199 says needs no <c>= null!</c>.
/// </summary>
/// <remarks>
///     <para>
///         The domain types (<see cref="Holders" />) are the aggregates and the entities, and the value objects that are
///         classes: a plain class an entity holds as a complex type.
///         A record needs nothing — its positional constructor sets every member.
///     </para>
///     <para>
///         The member is a non-nullable, reference-typed, instance auto-property declared on the type itself, whose
///         setter is <c>private</c> or <c>init</c> (nothing outside the type can leave it unset, then), that is not
///         <c>required</c> (the compiler checks that one already), not <c>partial</c> (a generated half owns it) and not
///         <c>[NotMapped]</c> (EF Core never fills it).
///     </para>
/// </remarks>
internal static class FactorySetMembers
{
    private const string NotMapped = "NotMappedAttribute";
    private const string NotMappedNamespace = "System.ComponentModel.DataAnnotations.Schema";

    /// <summary>Whether <paramref name="property" /> is one of them, its initializer aside.</summary>
    /// <remarks>
    ///     A property typed as one of Rask's value records is one on any class, whatever its setter: a form over a model
    ///     of the app's own starts it empty and refuses to submit it unset (forms-validation.md), so it is never null
    ///     where it is read — and making it <c>required</c> or nullable would break the <c>new()</c> the form makes, or
    ///     make the field optional.
    /// </remarks>
    public static bool IsMember(IPropertySymbol property, Holders holders, CancellationToken cancellationToken) =>
        property is { IsStatic: false, IsRequired: false, IsAbstract: false, IsIndexer: false, SetMethod: { } setter } &&
        property.Type is { IsReferenceType: true } and not ITypeParameterSymbol &&
        property.NullableAnnotation == NullableAnnotation.NotAnnotated &&
        (IsFormField(property) || ((setter.IsInitOnly || setter.DeclaredAccessibility == Accessibility.Private) && holders.Contains(property.ContainingType))) &&
        !IsNotMapped(property) &&
        Declaration(property, cancellationToken) is { } declaration && IsAuto(declaration);

    /// <summary>
    ///     Whether <paramref name="property" /> is a <c>{ get; }</c> auto-property of a domain type: set where the type is
    ///     built and never again, and loaded by EF Core through the compiler's backing field. What RASKSUP004 spares CS8618 on
    ///     beside <see cref="IsMember" />; RASK198 and RASK199 keep to the members with a setter.
    /// </summary>
    public static bool IsGetOnlyMember(IPropertySymbol property, Holders holders, CancellationToken cancellationToken) =>
        property is { IsStatic: false, IsRequired: false, IsAbstract: false, IsIndexer: false, SetMethod: null } &&
        property.Type is { IsReferenceType: true } and not ITypeParameterSymbol &&
        property.NullableAnnotation == NullableAnnotation.NotAnnotated &&
        holders.Contains(property.ContainingType) &&
        !IsNotMapped(property) &&
        Declaration(property, cancellationToken) is { } declaration && IsAuto(declaration);

    /// <summary>
    ///     The members of <paramref name="type" /> that start without a value: no initializer, so a factory sets them. A
    ///     stamp (<c>CreatedAt</c>, <c>UpdatedAt</c>) is not one: Rask writes it on save.
    /// </summary>
    public static IEnumerable<IPropertySymbol> Unset(INamedTypeSymbol type, Holders holders, CancellationToken cancellationToken) =>
        type.GetMembers()
            .OfType<IPropertySymbol>()
            .Where(p => IsMember(p, holders, cancellationToken) && !AggregateShape.IsStamp(p) &&
                        Declaration(p, cancellationToken) is { Initializer: null });

    /// <summary>
    ///     Whether <paramref name="property" /> holds another aggregate or entity, or a collection of them: a navigation
    ///     EF Core fixes up, which a factory need not set.
    /// </summary>
    public static bool IsNavigation(IPropertySymbol property) =>
        AggregateShape.IsEntity(property.Type) ||
        property.Type is INamedTypeSymbol { IsGenericType: true } generic && generic.TypeArguments.Any(AggregateShape.IsEntity);

    /// <summary>The property's declaration, when it has exactly one.</summary>
    public static PropertyDeclarationSyntax? Declaration(IPropertySymbol property, CancellationToken cancellationToken) =>
        property.DeclaringSyntaxReferences.Length == 1
            ? property.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) as PropertyDeclarationSyntax
            : null;

    /// <summary>Whether the initializer says only "no value yet": <c>null!</c> or <c>default!</c>.</summary>
    public static bool IsNullForgiven(ExpressionSyntax value) =>
        value is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } forgiven &&
        forgiven.Operand.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression;

    private static bool IsNotMapped(IPropertySymbol property) =>
        property.GetAttributes().Any(static a => a.AttributeClass is { Name: NotMapped } attribute &&
                                                 string.Equals(attribute.ContainingNamespace?.ToDisplayString(), NotMappedNamespace, StringComparison.Ordinal));

    // A Rask value record, which a form holds required and starts empty.
    private static bool IsFormField(IPropertySymbol property) =>
        property.Type is INamedTypeSymbol type && AggregateShape.IsValueRecord(type);

    // `{ get; private set; }`: no body, no arrow, nothing generated behind it.
    private static bool IsAuto(PropertyDeclarationSyntax declaration) =>
        declaration is { ExpressionBody: null, AccessorList: { } accessors } &&
        !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
        accessors.Accessors.All(static a => a is { Body: null, ExpressionBody: null });
}
