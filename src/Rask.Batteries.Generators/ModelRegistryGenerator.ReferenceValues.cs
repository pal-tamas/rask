using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// RASK105: a value object that compares by reference. EF Core compares it by value either way, so the save is
// right — but the app's own code would find two equal amounts different. A record (or record struct) compares by
// value as written; a plain class does not.
public sealed partial class ModelRegistryGenerator
{
    /// <summary>RASK105: A value object compares by reference.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Money   // RASK105
    /// {
    ///     public decimal Amount { get; private set; }
    ///
    ///     public string Currency { get; private set; } = "";
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public Money Total { get; private set; }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record Money(decimal Amount, string Currency);
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public Money Total { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask105 = new(
        "RASK105",
        "A value object compares by reference",
        "'{0}' is held as a value object on '{1}' but compares by reference; make it a record (or a record struct)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "What an aggregate holds that is not an entity is a value object: it is its values, so two with "
                     + "the same values are the same. A record or a record struct already compares that way; a "
                     + "plain class compares by reference.",
        helpLinkUri: DiagnosticHelp.Link("RASK105"));

    // A record compares by value as written; a class compares by reference.
    private static bool ComparesByValue(INamedTypeSymbol valueObject) => valueObject.IsRecord;

    // Once per value object, however many entities and paths reach it. A strongly-typed id another entity is keyed
    // by is a converted column, not a value object, so it is left alone.
    private static void ReportReferenceValues(SourceProductionContext context, List<Candidate> entities, HashSet<string> idTypes)
    {
        var reported = new HashSet<string>(System.StringComparer.Ordinal);

        foreach (var entity in entities)
        {
            foreach (var value in entity.ReferenceValues.Where(v => !idTypes.Contains(v.TypeName) && reported.Add(v.TypeName)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask105, (value.Location ?? entity.Location)?.ToLocation(), value.Name, entity.SimpleName));
            }
        }
    }

    /// <summary>A value object that compares by reference: its type, its name, and the property that holds it.</summary>
    private sealed record ReferenceValue(string TypeName, string Name, SymbolLocation? Location);
}
