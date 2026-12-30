using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK212 — an event carries an aggregate or an entity: it is stored as JSON in the outbox and read back after the row
///     has moved on, so it carries the id and the small facts a handler needs, never the row itself.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventPayloadAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK212: An event carries an aggregate or an entity.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public sealed record OrderPlaced(Order Order) : IEvent;   // RASK212
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///
    /// public sealed record OrderPlaced(OrderId Order, decimal Total) : IEvent;
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask212 = new(
        "RASK212",
        "An event carries an aggregate or an entity",
        "'{0}.{1}' is the {2} '{3}' — an event carries its id and the small facts a handler needs, not the {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An event is stored as JSON in the outbox, in the transaction that raised it, and handed to its handlers "
                     + "later — retried, perhaps after the row has changed again. An aggregate or entity in it is a copy "
                     + "frozen at the raise, serialized with whatever it holds (children, secrets), and too large to store "
                     + "per handler. Carry its id, and the facts the handler needs that the row will not hold any more; the "
                     + "handler loads the rest. An aggregate's XDeleted carries its read row, since the row is gone.",
        helpLinkUri: DiagnosticHelp.Link("RASK212"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask212);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.IEvent") is not { } eventInterface ||
                start.Compilation.GetTypeByMetadataName("Rask.Data.IEntity") is not { } entity)
            {
                return;
            }

            var aggregate = start.Compilation.GetTypeByMetadataName("Rask.Data.IAggregate");
            start.RegisterSymbolAction(symbol => Analyze(symbol, eventInterface, entity, aggregate), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol eventInterface, INamedTypeSymbol entity, INamedTypeSymbol? aggregate)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || !Implements(type, eventInterface))
        {
            return;
        }

        foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsStatic || Carried(property.Type) is not { } carried || !Implements(carried, entity))
            {
                continue;
            }

            var kind = aggregate is not null && Implements(carried, aggregate) ? "aggregate" : "entity";
            context.ReportDiagnostic(Diagnostic.Create(
                Rask212, property.Locations.FirstOrDefault(), type.Name, property.Name, kind, carried.Name));
        }
    }

    // The type a property holds a row of: itself, or the element of an array or a sequence.
    private static ITypeSymbol? Carried(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return array.ElementType;
        }

        if (type is INamedTypeSymbol { IsGenericType: true } generic &&
            generic.AllInterfaces.Concat([generic]).Any(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) &&
            generic.TypeArguments.Length == 1)
        {
            return generic.TypeArguments[0];
        }

        return type;
    }

    private static bool Implements(ITypeSymbol type, INamedTypeSymbol contract) =>
        type.AllInterfaces.Contains(contract, SymbolEqualityComparer.Default) ||
        SymbolEqualityComparer.Default.Equals(type, contract);
}
