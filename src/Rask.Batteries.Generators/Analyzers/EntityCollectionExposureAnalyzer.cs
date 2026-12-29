using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK085 — an entity hands out a mutable collection of other entities.
/// </summary>
/// <remarks>
///     <para>
///         A private setter does not protect a <c>List&lt;OrderLine&gt;</c>: the list itself is the state,
///         and <c>order.Lines.Add(line)</c> changes it without the order hearing about it. EF Core maps a
///         read-only navigation through its backing field by convention, so the entity can expose
///         <c>IReadOnlyCollection&lt;OrderLine&gt;</c> and keep the list to itself at no cost to mapping.
///     </para>
///     <para>
///         Only a collection of ENTITIES — the element type derives from <c>Rask.Data.Entity&lt;TId&gt;</c>. A list of
///         strings or of value objects is not a navigation, and mapping one is configured explicitly anyway.
///     </para>
///     <para>
///         "Mutable" is "implements <c>ICollection&lt;T&gt;</c>", less the collections that implement it
///         only to throw: <c>ReadOnlyCollection&lt;T&gt;</c> and the immutable and frozen families — and Rask.Data's
///         <c>HasMany&lt;TChild&gt;</c>, whose mutators only its aggregate may call (RASK180). Arrays
///         are not reported — EF Core cannot map one as a navigation, so no entity that works has one.
///     </para>
///     <para>
///         Not an aggregate's own children: those are RASK193's, which asks for one <c>HasMany&lt;X&gt;</c> — the private
///         list behind a read-only view this fix would write is the very shape it reports. RASK085 keeps the rest: a child
///         entity's list, and a list of other aggregates.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EntityCollectionExposureAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK085: Entity exposes a mutable collection of entities.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///
    /// public sealed partial class OrderLine : Entity<OrderLineId>
    /// {
    ///     public List<Part> Parts { get; private set; } = new();   // RASK085
    /// }
    ///
    /// public sealed partial class Part : Entity<PartId> { }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public HasMany<OrderLine> Lines { get; } = [];
    /// }
    ///
    /// public sealed partial class OrderLine : Entity<OrderLineId>
    /// {
    ///     private readonly List<Part> _parts = [];
    ///
    ///     public IReadOnlyCollection<Part> Parts => _parts;
    ///
    ///     public void Fit(Part part) => _parts.Add(part);
    /// }
    ///
    /// public sealed partial class Part : Entity<PartId> { }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask085 = new(
        "RASK085",
        "Entity exposes a mutable collection of entities",
        "'{0}.{1}' exposes a mutable '{2}' of '{3}', so code outside '{0}' can add and remove them — keep the "
        + "collection in a private field, expose it as 'IReadOnlyCollection<{3}>', and change it through the "
        + "methods of '{0}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A private setter does not stop callers from calling Add or Remove on a List<T> an entity "
                     + "exposes. Keep the collection in a private readonly field and expose it as "
                     + "IReadOnlyCollection<T>, IReadOnlyList<T> or IEnumerable<T>; EF Core maps the navigation "
                     + "through the backing field by convention.",
        helpLinkUri: DiagnosticHelp.Link("RASK085"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask085);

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
        if (!types.IsEntity(type))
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
                } property
                || MutableCollection.ElementOf(property.Type) is not { } element
                || !IsEntityOrModel(types, element)
                || types.IsChildOfAggregate(type, element))
            {
                continue;
            }

            var location = property.DeclaringSyntaxReferences.Length > 0
                           && property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken)
                               is PropertyDeclarationSyntax declaration
                ? declaration.Type.GetLocation()
                : property.Locations[0];

            context.ReportDiagnostic(Diagnostic.Create(
                Rask085,
                location,
                type.Name,
                property.Name,
                property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                element.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static bool IsEntityOrModel(ModelTypes types, ITypeSymbol element) =>
        types.IsEntity(element) || types.IsEntityOrAggregateBase(element);
}
