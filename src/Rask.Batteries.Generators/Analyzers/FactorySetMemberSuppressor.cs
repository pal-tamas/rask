using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASKSUP004 — suppresses "non-nullable member uninitialized" (<b>CS8618</b>) on a member of an aggregate or an
///     entity that EF Core materializes and the type's factories set: <c>public ChipValidity Valid { get; private set; }</c>,
///     with no <c>= null!</c>.
/// </summary>
/// <remarks>
///     <para>
///         Which members are spared is <see cref="FactorySetMembers.IsMember" />: a private or init setter, so nothing
///         outside the type can leave it unset, and RASK198 checks every factory sets it. A value object, a plain class
///         and a member with a public setter still hear CS8618.
///     </para>
///     <para>
///         With no constructor of its own the compiler reports CS8618 on the member; with one it reports it on the
///         constructor, naming the member. Only a parameterless constructor (the one EF Core and the factories use) is
///         spared there — a constructor that takes arguments and leaves a member unset is a real gap.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FactorySetMemberSuppressor : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Uninitialized = new(
        "RASKSUP004",
        "CS8618",
        "EF Core materializes this member of an aggregate or an entity, and every factory sets it (RASK198).");

    /// <inheritdoc />
    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(Uninitialized);

    /// <inheritdoc />
    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics.Where(d => IsFactorySet(context, d)))
        {
            context.ReportSuppression(Suppression.Create(Uninitialized, diagnostic));
        }
    }

    private static bool IsFactorySet(SuppressionAnalysisContext context, Diagnostic diagnostic)
    {
        if (diagnostic.Location.SourceTree is not { } tree)
        {
            return false;
        }

        var model = context.GetSemanticModel(tree);
        var node = tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan);
        var property = Property(model, node, diagnostic, context.CancellationToken);
        return property is not null && FactorySetMembers.IsMember(property, context.CancellationToken);
    }

    // The member CS8618 names: the property it is reported on, or the one a parameterless constructor leaves unset.
    private static IPropertySymbol? Property(SemanticModel model, SyntaxNode node, Diagnostic diagnostic, System.Threading.CancellationToken cancellationToken)
    {
        if (node.FirstAncestorOrSelf<PropertyDeclarationSyntax>() is { } declaration)
        {
            return model.GetDeclaredSymbol(declaration, cancellationToken) as IPropertySymbol;
        }

        return node.FirstAncestorOrSelf<ConstructorDeclarationSyntax>() is { ParameterList.Parameters.Count: 0, Initializer: null } constructor &&
               model.GetDeclaredSymbol(constructor, cancellationToken) is { } built
            ? Named(built.ContainingType, diagnostic)
            : null;
    }

    // On a constructor the member is only in the message: "Non-nullable property 'Valid' must contain a non-null value …".
    private static IPropertySymbol? Named(INamedTypeSymbol type, Diagnostic diagnostic)
    {
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        var open = message.IndexOf('\'');
        var close = open < 0 ? -1 : message.IndexOf('\'', open + 1);
        if (close < 0)
        {
            return null;
        }

        var name = message.Substring(open + 1, close - open - 1);
        return type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
    }
}
