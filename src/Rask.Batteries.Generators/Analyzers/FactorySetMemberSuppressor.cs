using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASKSUP004 — suppresses "non-nullable member uninitialized" (<b>CS8618</b>) on a member of an aggregate, an
///     entity or a value-object class that EF Core materializes and the type's factories set:
///     <c>public ChipValidity Valid { get; private set; }</c> or <c>public ChipCode Code { get; }</c>, with no <c>= null!</c> — and on a property typed as a Rask
///     value record, which a form starts empty and never submits unset — and on an entity's declared stamp,
///     <c>public Timestamp CreatedAt { get; }</c> or <c>UpdatedAt</c>, which Rask writes on save before anything reads it.
/// </summary>
/// <remarks>
///     <para>
///         Which members are spared is <see cref="FactorySetMembers.IsMember" />: a private or init setter, so nothing
///         outside the type can leave it unset, and RASK198 checks every factory sets it — and
///         <see cref="FactorySetMembers.IsGetOnlyMember" />: a <c>{ get; }</c> auto-property, set only where the type is
///         built, which EF Core loads through its backing field. A record, a plain class's
///         other members and a public setter of anything but a value record still hear CS8618.
///     </para>
///     <para>
///         With no constructor of its own the compiler reports CS8618 on the member; with one it reports it on the
///         constructor, naming the member. Only a parameterless constructor (the one EF Core and the factories use) is
///         spared there — a constructor that takes arguments and leaves a member unset is a real gap — except for a stamp,
///         which no constructor sets.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FactorySetMemberSuppressor : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Uninitialized = new(
        "RASKSUP004",
        "CS8618",
        "EF Core materializes this member of a Rask domain type and every factory sets it (RASK198), Rask stamps it on save (CreatedAt, UpdatedAt), a form starts this value object empty, or the test's setup sets it before anything reads it.");

    /// <inheritdoc />
    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(Uninitialized);

    /// <inheritdoc />
    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        var holders = new Holders(context.Compilation);
        foreach (var diagnostic in context.ReportedDiagnostics.Where(d => IsFactorySet(context, holders, d)))
        {
            context.ReportSuppression(Suppression.Create(Uninitialized, diagnostic));
        }
    }

    private static bool IsFactorySet(SuppressionAnalysisContext context, Holders holders, Diagnostic diagnostic)
    {
        if (diagnostic.Location.SourceTree is not { } tree)
        {
            return false;
        }

        var model = context.GetSemanticModel(tree);
        var node = tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan);
        var member = Member(model, node, diagnostic, context.CancellationToken);
        return (member is IPropertySymbol property &&
                (AggregateShape.IsStamp(property) ||
                 FactorySetMembers.IsMember(property, holders, context.CancellationToken) ||
                 FactorySetMembers.IsGetOnlyMember(property, holders, context.CancellationToken) ||
                 IsComponentFilled(property, context.Compilation))) ||
               (member is not null && LifecycleSetMembers.SetBy(member, context.CancellationToken) is not null);
    }

    // A component's [RouteParam], [QueryParam] or [SkipFactory] property: the router or the component fills it.
    private static bool IsComponentFilled(IPropertySymbol property, Compilation compilation) =>
        ComponentFilledProperty.IsFilled(property) && NullForgivenInitializerAnalyzer.IsComponent(property.ContainingType, compilation.GetTypeByMetadataName("Rask.Core.Component"));

    // The member CS8618 names: the property or field it is reported on, or the one a parameterless constructor leaves unset.
    private static ISymbol? Member(SemanticModel model, SyntaxNode node, Diagnostic diagnostic, System.Threading.CancellationToken cancellationToken)
    {
        if (node.FirstAncestorOrSelf<PropertyDeclarationSyntax>() is { } declaration)
        {
            return model.GetDeclaredSymbol(declaration, cancellationToken);
        }

        if (node.FirstAncestorOrSelf<VariableDeclaratorSyntax>() is { Parent.Parent: FieldDeclarationSyntax } variable)
        {
            return model.GetDeclaredSymbol(variable, cancellationToken);
        }

        if (node.FirstAncestorOrSelf<ConstructorDeclarationSyntax>() is not { } constructor ||
            model.GetDeclaredSymbol(constructor, cancellationToken) is not { } built)
        {
            return null;
        }

        // Any constructor leaves a stamp to Rask; the other members only the parameterless one, which EF Core uses.
        var named = Named(built.ContainingType, diagnostic);
        return constructor is { ParameterList.Parameters.Count: 0, Initializer: null } || (named is IPropertySymbol stamp && AggregateShape.IsStamp(stamp))
            ? named
            : null;
    }

    // On a constructor the member is only in the message: "Non-nullable property 'Valid' must contain a non-null value …".
    private static ISymbol? Named(INamedTypeSymbol type, Diagnostic diagnostic)
    {
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        var open = message.IndexOf('\'');
        var close = open < 0 ? -1 : message.IndexOf('\'', open + 1);
        if (close < 0)
        {
            return null;
        }

        var name = message.Substring(open + 1, close - open - 1);
        return type.GetMembers(name).FirstOrDefault(static m => m is IPropertySymbol or IFieldSymbol);
    }
}
