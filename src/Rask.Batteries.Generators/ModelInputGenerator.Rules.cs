using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// RASK132: a value object's static Validate that nothing asks, now its rule lives in its constructor.
public sealed partial class ModelInputGenerator
{
    /// <summary>
    ///     Whether a one-value value object carries a rule its constructor checks: one declared from a Rask.Data base
    ///     record.
    /// </summary>
    private static bool DeclaresRules(ModelValueObject valueObject) =>
        valueObject.SingleValue && valueObject.Build == ModelValueObjectBuild.Factory;

    /// <summary>
    ///     The static <c>Validate</c> methods of a one-value value object that is NOT declared from a base record:
    ///     what RASK132 says nothing asks.
    /// </summary>
    /// <remarks>
    ///     An instance method, or one that implements an interface — <c>IValidatableObject.Validate</c> — is somebody
    ///     else's contract and is never taken for an attempt at the rule.
    /// </remarks>
    private static IEnumerable<StaleRule> StaleRulesOf(ModelValueObject valueObject)
    {
        if (!valueObject.SingleValue || DeclaresRules(valueObject))
        {
            yield break;
        }

        var held = valueObject.Members[0].Property.Type;

        foreach (var method in valueObject.Type.GetMembers("Validate").OfType<IMethodSymbol>())
        {
            if (method.MethodKind != MethodKind.Ordinary || !method.IsStatic || ImplementsAContract(method))
            {
                continue;
            }

            yield return new StaleRule(
                method.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat),
                valueObject.Type.Name,
                InsteadOf(valueObject.Type.Name, held),
                SymbolLocation.From(method));
        }
    }

    // What RASK132 tells the author to write instead: the base record that takes a value of this type, else Value.
    private static string InsteadOf(string name, ITypeSymbol held)
    {
        var declared = "'public sealed partial record " + name + "(" +
                       held.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " Value) : ";
        const string OwnRules = "'protected override IEnumerable<Problem> Creating()'";

        return BaseFor(held) is { } valueBase
            ? declared + valueBase + "(Value, …);' with its rules as the base's arguments, or ': Value' with them in " + OwnRules
            : declared + "Value;' with its rules in " + OwnRules;
    }

    // The base record whose constructor takes a value of exactly this type, if one does.
    private static string? BaseFor(ITypeSymbol held) =>
        held.SpecialType switch
        {
            SpecialType.System_String => "Text",
            SpecialType.System_Decimal => "Number",
            SpecialType.System_Int64 or SpecialType.System_Int32 => "Integer",
            _ when held is { Name: "DateOnly", ContainingNamespace.Name: "System" } => "Day",
            SpecialType.System_DateTime => "Moment",
            _ => null,
        };

    private static bool ImplementsAContract(IMethodSymbol method) =>
        method.ExplicitInterfaceImplementations.Length > 0 ||
        method.ContainingType.AllInterfaces
            .SelectMany(static contract => contract.GetMembers("Validate"))
            .Any(member => SymbolEqualityComparer.Default.Equals(
                method.ContainingType.FindImplementationForInterfaceMember(member), method));

    /// <summary>A <c>Validate</c> on a value object that nothing asks, and the declaration that would be.</summary>
    private sealed record StaleRule(string Signature, string ValueObject, string Declaration, SymbolLocation? Location);
}
