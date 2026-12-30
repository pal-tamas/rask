using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK370 — a type that implements <c>IValidatableObject</c> or <c>IAsyncValidatableObject</c>, whose
///     <c>Validate(ValidationContext)</c> Rask no longer asks.
/// </summary>
/// <remarks>
///     A form, an entry, a save, a job's payload and an endpoint used to ask it; none does any more. A rule over several
///     members is the type's own <c>Rules()</c> — <c>IRules</c> (<c>Rask.Values</c>), asked by every one of them — or, on
///     an aggregate or an entity, its <c>Saving()</c>, asked by every save.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ValidatableObjectAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's property set when the type is an aggregate or an entity: its rules go in <c>Saving()</c>.</summary>
    public const string EntityKey = "Entity";

    private const string Annotations = "System.ComponentModel.DataAnnotations.";

    /// <summary>RASK370: IValidatableObject, which Rask no longer asks.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using System.ComponentModel.DataAnnotations;
    ///
    /// public sealed class Shipment : IValidatableObject   // RASK370
    /// {
    ///     public DateOnly Pickup { get; set; }
    ///
    ///     public DateOnly Delivery { get; set; }
    ///
    ///     public IEnumerable<ValidationResult> Validate(ValidationContext context)
    ///     {
    ///         if (Delivery <= Pickup) yield return new ValidationResult("Delivery is after pickup.", [nameof(Delivery)]);
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Shipment : IRules
    /// {
    ///     public DateOnly Pickup { get; set; }
    ///
    ///     public DateOnly Delivery { get; set; }
    ///
    ///     public async IAsyncEnumerable<Problem> Rules()
    ///     {
    ///         if (Delivery <= Pickup) yield return Problem.At(Delivery, "Delivery is after pickup.");
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask370 = new(
        "RASK370",
        "IValidatableObject, which Rask no longer asks",
        "'{0}' implements {1}, which Rask no longer asks — {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Rask asks no IValidatableObject or IAsyncValidatableObject any more: not a form, an entry, a save, a "
                     + "job's payload or an endpoint. A model's rules over several members are its Rules() — "
                     + "'public async IAsyncEnumerable<Problem> Rules()' of IRules (Rask.Values), each problem "
                     + "'Problem.At(Member, \"…\")' — asked wherever the model travels; an aggregate's or an entity's are its "
                     + "Saving() override, asked by every save.",
        helpLinkUri: DiagnosticHelp.Link("RASK370"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask370);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var contract in type.Interfaces)
        {
            if (!IsValidatable(contract))
            {
                continue;
            }

            var entity = AggregateShape.IsEntity(type);
            var properties = entity
                ? ImmutableDictionary<string, string?>.Empty.Add(EntityKey, "true")
                : ImmutableDictionary<string, string?>.Empty;
            var instead = entity
                ? "write its rules in an override of Saving(), asked by every save"
                : "write its rules in Rules() (IRules, Rask.Values), each problem Problem.At(Member, \"…\")";
            context.ReportDiagnostic(Diagnostic.Create(Rask370, Where(type, contract, context), properties, type.Name, contract.Name, instead));
        }
    }

    private static bool IsValidatable(INamedTypeSymbol contract) =>
        string.Equals(contract.ContainingNamespace?.ToDisplayString() + ".", Annotations, StringComparison.Ordinal)
        && contract.Name is "IValidatableObject" or "IAsyncValidatableObject";

    // The base-list entry that names the interface, else the type's name.
    private static Location Where(INamedTypeSymbol type, INamedTypeSymbol contract, SymbolAnalysisContext context)
    {
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(context.CancellationToken) is not TypeDeclarationSyntax { BaseList: { } list })
            {
                continue;
            }

            var named = list.Types.FirstOrDefault(entry => entry.Type.ToString().EndsWith(contract.Name, StringComparison.Ordinal));
            if (named is not null)
            {
                return named.GetLocation();
            }
        }

        return type.Locations.FirstOrDefault() ?? Location.None;
    }
}
