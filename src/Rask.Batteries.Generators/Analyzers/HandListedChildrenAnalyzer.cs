using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK193 — an aggregate holds a list of its children by hand: a private <c>List&lt;X&gt;</c> behind an
///     <c>IReadOnlyList&lt;X&gt;</c> (or <c>IReadOnlyCollection&lt;X&gt;</c>, <c>IEnumerable&lt;X&gt;</c>) view, or a
///     public mutable collection of them — <c>List&lt;X&gt;</c>, <c>ICollection&lt;X&gt;</c>, <c>IList&lt;X&gt;</c>,
///     <c>HashSet&lt;X&gt;</c>, anything RASK085 calls mutable — where one <c>HasMany&lt;X&gt;</c> says the same.
/// </summary>
/// <remarks>
///     <para>
///         The pair is two members for one thing, and only one of them is guarded: the aggregate's other methods, and
///         anything that reaches the field, change the list without RASK180 seeing it. <c>HasMany&lt;X&gt;</c> is the
///         list and the view at once, its mutators the aggregate's alone, its generated <c>Update</c> the form's rows made children —
///         and EF Core maps it as it mapped the field, so the move writes no migration.
///     </para>
///     <para>
///         Only children: the element is an entity that is not an aggregate. A list of another aggregate's rows is
///         RASK087's. RASK085 leaves these to it, so a child list is reported once. A suggestion everywhere, an error under <c>&lt;RaskStrict&gt;</c>.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HandListedChildrenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's property naming the backing field, for the code fix; absent for a public list.</summary>
    public const string FieldProperty = "Field";

    /// <summary>RASK193: A child list exposed by hand.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     private readonly List<OrderLine> _lines = [];
    ///
    ///     public IReadOnlyList<OrderLine> Lines => _lines;   // RASK193
    ///
    ///     public void Take(OrderLine line) => _lines.Add(line);
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    ///
    ///     public void Take(OrderLine line) => Lines.Add(line);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask192 = new(
        "RASK193",
        "A child list exposed by hand",
        "'{0}.{1}' holds its '{2}' children by hand — declare 'public HasMany<{2}> {1} {{ get; }} = [];', which only "
        + "'{0}' changes",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A private List<X> field with a read-only view of it, or a public List<X>, ICollection<X> or other mutable collection, is the "
                     + "aggregate's children written by hand. Declare them as one HasMany<X>: everyone reads it, only the "
                     + "aggregate changes it (RASK180), and EF Core maps it as it mapped the list — no migration.",
        helpLinkUri: DiagnosticHelp.Link("RASK193"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask192);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var types = ModelTypes.Resolve(start.Compilation);
            if (types.EntityOfId is null)
            {
                return;
            }

            start.RegisterSymbolAction(ctx => Analyze(ctx, types), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, ModelTypes types)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!types.IsEntity(type) || !AggregateShape.IsAggregate(type))
        {
            return;
        }

        foreach (var member in type.GetMembers())
        {
            if (member is not IPropertySymbol
                {
                    IsStatic: false, IsIndexer: false, IsOverride: false,
                    DeclaredAccessibility: Accessibility.Public,
                    GetMethod.DeclaredAccessibility: Accessibility.Public,
                    Type: INamedTypeSymbol held,
                } property
                || property.DeclaringSyntaxReferences.Length == 0
                || property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is not PropertyDeclarationSyntax declaration
                || (MutableCollection.ElementOf(held) ?? ViewedElement(held)) is not INamedTypeSymbol child
                || !types.IsChildOfAggregate(type, child))
            {
                continue;
            }

            // A mutable collection is the hand-held list itself; a view is one only over a private List<X>.
            var properties = ImmutableDictionary<string, string?>.Empty;
            if (MutableCollection.ElementOf(held) is null)
            {
                if (BackingList(type, declaration, child) is not { } field)
                {
                    continue;
                }

                properties = properties.Add(FieldProperty, field.Name);
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Rask192, declaration.Type.GetLocation(), properties, type.Name, property.Name, child.Name));
        }
    }

    // The private List<X> the view's getter hands out: `=> _parts`, `=> _parts.AsReadOnly()`, `{ get { return _parts; } }`.
    private static IFieldSymbol? BackingList(INamedTypeSymbol type, PropertyDeclarationSyntax declaration, INamedTypeSymbol child)
    {
        if (GetterOf(declaration) is not { } body)
        {
            return null;
        }

        var named = body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Select(static n => n.Identifier.ValueText).ToImmutableHashSet(StringComparer.Ordinal);
        return type.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f =>
            f is { IsStatic: false, DeclaredAccessibility: Accessibility.Private, Type: INamedTypeSymbol fieldType } &&
            named.Contains(f.Name) &&
            string.Equals(fieldType.OriginalDefinition.ToDisplayString(), "System.Collections.Generic.List<T>", StringComparison.Ordinal) &&
            SymbolEqualityComparer.Default.Equals(fieldType.TypeArguments[0], child));
    }

    private static SyntaxNode? GetterOf(PropertyDeclarationSyntax declaration)
    {
        if (declaration.ExpressionBody is { } arrow)
        {
            return arrow.Expression;
        }

        var get = declaration.AccessorList?.Accessors.FirstOrDefault(static a => a.Keyword.IsKind(SyntaxKind.GetKeyword));
        return (SyntaxNode?)get?.ExpressionBody?.Expression ?? get?.Body;
    }

    // The X of an IReadOnlyList<X>, IReadOnlyCollection<X> or IEnumerable<X> view, or null for any other type.
    private static ITypeSymbol? ViewedElement(INamedTypeSymbol held) =>
        held.OriginalDefinition.SpecialType is SpecialType.System_Collections_Generic_IReadOnlyList_T
            or SpecialType.System_Collections_Generic_IReadOnlyCollection_T
            or SpecialType.System_Collections_Generic_IEnumerable_T
            ? held.TypeArguments[0]
            : null;
}
