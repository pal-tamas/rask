using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

public sealed partial class ModelInputGenerator
{
    internal static readonly DiagnosticDescriptor Rask087 = new(
        "RASK087",
        "Aggregate reaches across a boundary",
        "'{0}.{1}' is {3}, which is an aggregate of its own — a boundary {0} may not reach across, so Rask "
        + "never loads, carries, saves or deletes it with {0}; {4}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "An aggregate is a consistency boundary, and the border is what one aggregate can SEE of "
                     + "another: holding nothing but an id is what makes crossing a boundary by accident "
                     + "impossible. Another AGGREGATE has its own version, its own soft delete and its own "
                     + "reads and writes, so a form post on this one must never add to it and never delete "
                     + "from it. Nothing is lost by holding the id: the generated read face carries the "
                     + "navigation the write model is not allowed to have, so the join you wanted is still one "
                     + "expression — it just cannot be reached from the side that saves.",
        helpLinkUri: DiagnosticHelp.Link("RASK087"));

    // Retired with the form model and restored before any release saw it gone: a nested aggregate gets no writes at all.
    internal static readonly DiagnosticDescriptor Rask083 = new(
        "RASK083",
        "Nested aggregate gets no generated writes",
        "'{0}' is declared inside '{1}', so Rask generates none of its writes — no '{0}.Find', 'Save', 'Update', "
        + "'Delete' or 'id.Load', and no Create/Update entry or form; declare '{0}' at namespace level to get them",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "The generated writes and entries are emitted beside the aggregate, as members of classes in its "
                     + "namespace. An aggregate nested in another type has no such place, so it is mapped as usual — "
                     + "its table, its reads — but nothing can create, change or delete it through Rask, which would "
                     + "otherwise look exactly like an aggregate whose writes were never asked for.",
        helpLinkUri: DiagnosticHelp.Link("RASK083"));

    // RASK102 said a value object's Validate was not the shape of a rule while that convention was read; it is
    // retired with the convention, and this rule says the convention itself is gone.
    internal static readonly DiagnosticDescriptor Rask132 = new(
        "RASK132",
        "A value object's Validate is never asked: declare it from a base record",
        "'{0}' on value object '{1}' is never asked: no form and no generated write runs a value object's Validate, "
        + "only the rules of one declared from a Rask base record — declare it {2}, and make it with '{1}.Create(…)'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A value object's rule lives in its constructor: one declared from Text, Number, Integer, Day, Moment, Range or "
                     + "Value is checked as it is made, and a form asks the same rules with nothing written on the "
                     + "field. A public static Validate beside the value it holds was "
                     + "the earlier way to say it, and nothing reads it any more — a rule that is never asked looks "
                     + "exactly like one that was asked and passed.",
        helpLinkUri: DiagnosticHelp.Link("RASK132"));

    // Once per method, however many aggregates hold the value object.
    private static void ReportStaleRules(SourceProductionContext context, Entity entity, HashSet<StaleRule> reported)
    {
        foreach (var stale in entity.StaleRules.Where(reported.Add))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask132, stale.Location?.ToLocation(), stale.Signature, stale.ValueObject, stale.Declaration));
        }
    }

    private static void ReportShapeProblems(SourceProductionContext context, Entity entity)
    {
        foreach (var held in entity.AggregateReferences)
        {
            var parts = held.Split('|');
            var (property, target, idType, many) = (parts[0], parts[1], parts[2], parts[3] is "many");

            // The diagnosis is one rule; the fix is not. A single reference becomes an id on THIS side and
            // a collection becomes an id on the OTHER, so telling an author to add '{target}Id' to an
            // aggregate that needs the parent's id instead would name the wrong half of the relationship.
            context.ReportDiagnostic(Diagnostic.Create(
                Rask087,
                entity.Location?.ToLocation(),
                entity.Name,
                property,
                target,
                many ? $"a collection of '{target}'" : $"a reference to '{target}'",
                many
                    ? $"let each '{target}' hold {entity.Name}'s id and read them back through "
                      + $"{target}.Where(…), whose navigation those ids infer, or derive '{target}' from "
                      + $"Entity<TId> if they are genuinely part of {entity.Name}"
                    : $"hold its id instead — '{idType} {property}Id' — and read the join through "
                      + $"{entity.Name}.Where(…), where it is inferred back as '{property}', or derive "
                      + $"'{target}' from Entity<TId> if it is genuinely part of {entity.Name}"));
        }
    }
}
