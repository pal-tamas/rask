using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What a frozen call may carry beyond plain records: the value objects of Rask.Values that are no one-value
///     record (<c>Currency</c>, <c>Country</c>, <c>Pricing</c>), an aggregate's data face and the refusals nested in it, a
///     read face with the cut that keeps its navigations finite — and what it never carries, a secret.
/// </summary>
internal static partial class WireShape
{
    /// <summary>The id RASK reports a secret on a wire with.</summary>
    public const string SecretId = "RASK346";

    private const string RaskValuesNamespace = "Rask.Values";
    private const string RaskDataNamespace = "Rask.Data";
    private const string NotMappedAttribute = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    // The parts a Pricing travels as, in the order Pricing.Restore takes them. Its currency is its gross's, and its VAT is
    // what is left of the gross after the net, so neither is sent.
    private static readonly string[] PricingParts = ["Gross", "Net", "GrossUnit", "NetUnit"];

    // The refusals Rask derives an app's own from.
    private static readonly HashSet<string> RefusalBases = new(StringComparer.Ordinal)
    {
        "Conflict", "NotFound", "Forbidden", "UnprocessableContent",
    };

    // ---- tuples ---------------------------------------------------------------------------------

    /// <summary>The most items a tuple travels with; a longer one nests its rest and has no single wire shape.</summary>
    public const int MaxTupleItems = 7;

    // A ValueTuple of two to seven wire-capable items travels as an object of its items, {"item1":…,"item2":…} — the
    // names the tuple's own fields carry, whatever the elements are called — and is made again as the tuple literal.
    private static WireType ClassifyTuple(INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation, bool unwrapValues)
    {
        var result = new WireType
        {
            Kind = WireKind.Object,
            Fqn = Fqn(type, compilation),
            IsReference = false,
            Maker = TupleMaker,
            ConstructorParameters = [],
        };

        for (var i = 0; i < type.TupleElements.Length; i++)
        {
            var name = "Item" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var element = type.TupleElements[i];
            var member = Classify(element.Type, false, stack, compilation, unwrapValues);
            if (member.Kind == WireKind.Unsupported)
            {
                return new WireType
                {
                    Kind = WireKind.Unsupported,
                    Fqn = result.Fqn,
                    DiagnosticId = member.DiagnosticId,
                    Reason = $"'{name}' has type '{element.Type.ToDisplayString()}', which {member.Reason}",
                };
            }

            result.ConstructorParameters.Add(name);
            result.Members.Add(new WireMember(name, Identifiers.CamelCase(name), member, IsNullable(element.Type), IsRequired(element.Type)));
        }

        return result;
    }

    /// <summary>The <see cref="WireType.Maker" /> of a tuple: it is made as a tuple literal of its items.</summary>
    public const string TupleMaker = "()";

    // ---- what never travels -----------------------------------------------------------------------

    // A secret is stored and never read back, a password is input checked where it arrives: neither may be put on a wire
    // a page's call carries. Only for the codecs whose two ends are both generated (unwrapValues).
    private static WireType? SecretRefusal(ITypeSymbol type, Compilation? compilation)
    {
        string? what = null;
        if (AggregateShape.SecretValueOf(type) is not null)
        {
            what = "a Secret<T>, which is stored encrypted and never read back";
        }
        else if (AggregateShape.IsHashedValue(type))
        {
            what = "a stored hash of a password or a token, which never leaves the server";
        }

        return what is null
            ? null
            : new WireType
            {
                Kind = WireKind.Unsupported,
                Fqn = Fqn(type, compilation),
                DiagnosticId = SecretId,
                Reason = $"is never carried on a wire: it is {what} — keep it out of the message, and take it where the "
                         + "person signs in or changes it, not in a call",
            };
    }

    /// <summary>Why a result, an event or a face may not hold a <c>Password</c>, which may only come in.</summary>
    public const string OutwardPasswordReason =
        "holds a Password, which may come in as a call's argument (a sign-in, a password change) and is never written "
        + "outward — keep it out of results, events and faces";

    // ---- Rask.Values: the kinds that are no one-value record --------------------------------------

    // The extension point for a value object whose wire form is its own: add its name here with the way it is made
    // (a code kind such as Currency is its code through `Of`; a Phone, a TaxNumber or an Iban is its text through its own
    // maker). None of Phone, TaxNumber and Iban is on main yet.
    private static WireType? TryClassifyRaskValue(
        INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        if (type.Arity != 0 || !string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskValuesNamespace, StringComparison.Ordinal))
        {
            return null;
        }

        return type.Name switch
        {
            "Currency" or "Country" => ClassifyCode(type, compilation),
            "Pricing" => ClassifyPricing(type, stack, compilation),
            _ => null,
        };
    }

    // A currency or a country is its ISO code, "EUR" and "HU", made again through Of — which refuses a code that is none.
    private static WireType? ClassifyCode(INamedTypeSymbol type, Compilation? compilation)
    {
        if (type.GetMembers("Code").OfType<IPropertySymbol>().FirstOrDefault() is not { } code ||
            WireScalars.Of(code.Type) is not { } scalar ||
            !type.GetMembers("Of").OfType<IMethodSymbol>().Any(static m => m.IsStatic && m.Parameters.Length == 1))
        {
            return null;
        }

        var inner = Scalar(code.Type, scalar.Read, scalar.Write);
        var result = new WireType
        {
            Kind = WireKind.OneValue,
            Fqn = Fqn(type, compilation),
            IsReference = true,
            Inner = inner,
            ValueObject = true,
            Maker = "Of",
        };
        result.Members.Add(new WireMember("Code", WireName(code), inner));
        return result;
    }

    // A price is its four amounts; the receiver works the currency and the VAT out, and refuses amounts of two currencies.
    private static WireType? ClassifyPricing(INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        var result = new WireType
        {
            Kind = WireKind.Object,
            Fqn = Fqn(type, compilation),
            IsReference = true,
            ValueObject = true,
            Maker = "Restore",
            ConstructorParameters = [.. PricingParts],
        };

        foreach (var part in PricingParts)
        {
            if (type.GetMembers(part).OfType<IPropertySymbol>().FirstOrDefault() is not { } property)
            {
                return null;
            }

            var member = Classify(property.Type, false, stack, compilation, unwrapValues: true);
            if (member.Kind == WireKind.Unsupported)
            {
                return MemberUnsupported(property, member, compilation);
            }

            result.Members.Add(new WireMember(part, WireName(property), member, IsNullable(property.Type), IsRequired(property.Type)));
        }

        return result;
    }

    // ---- read faces and the cut -------------------------------------------------------------------

    // The read face of an entity of THIS compilation is generated after the codec and so unseen by it: a contract that
    // names it has to live where the face is a type, in a project the app references.
    private static WireType? UnresolvedReadFace(INamedTypeSymbol type, Compilation? compilation) =>
        compilation is not null && GeneratedModelShape.ReadEntityFor(type, compilation) is { } entity
            ? Unsupported(
                type,
                $"is the read face Rask generates for '{entity.Name}' in this same project, which a codec cannot see — "
                + "declare the contract in a project this one references, where the face is a type",
                compilation)
            : null;

    private static bool IsReadFace(ITypeSymbol type) =>
        type.AllInterfaces.Any(static i => string.Equals(i.Name, "IReadModel", StringComparison.Ordinal) &&
                                           string.Equals(i.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal));

    // A navigation of a row (or an entity) that points back at a row already being written is left out, not refused: the
    // row is on the wire once, where it first appears, and the member is the default on the other side. A plain class
    // that refers back to itself is still a cycle — it has no such rule to cut by.
    private static bool IsCutNavigation(ITypeSymbol memberType, INamedTypeSymbol owner, HashSet<ITypeSymbol> stack)
    {
        var target = NavigationTarget(memberType);
        return target is not null && stack.Contains(target) &&
               (IsReadFace(owner) || IsReadFace(target) || AggregateShape.IsEntity(owner) || AggregateShape.IsEntity(target));
    }

    // The type a member points at: itself, the element of a list or an array, the value of a map, the inside of a `?`.
    private static INamedTypeSymbol? NavigationTarget(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => NavigationTarget(array.ElementType),
            INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable => NavigationTarget(nullable.TypeArguments[0]),
            INamedTypeSymbol { TypeArguments.Length: 1 or 2 } generic => NavigationTarget(generic.TypeArguments.Last()),
            INamedTypeSymbol named => named,
            _ => null,
        };

    // ---- an aggregate's data face -----------------------------------------------------------------

    // An aggregate (or a child) travels as its data: what it stores, never what it does — a page reads it into the face
    // Rask makes there, which holds the same fields. A member that is a secret, a hash, a navigation or has no wire form is
    // left off, as the read face leaves it off. The face is written, never read: the aggregate has no public way in.
    private static WireType ClassifyDataFace(INamedTypeSymbol entity, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        if (!stack.Add(entity))
        {
            return Unsupported(entity, "refers back to itself, and a value that contains itself has no finite encoding", compilation);
        }

        try
        {
            var result = new WireType
            {
                Kind = WireKind.Object,
                Fqn = Fqn(entity, compilation),
                IsReference = true,
                WriteOnly = true,
            };

            AddKey(entity, result, stack, compilation);
            foreach (var property in FaceProperties(entity))
            {
                if (IsCutNavigation(property.Type, entity, stack))
                {
                    continue;
                }

                var member = Classify(property.Type, false, stack, compilation, unwrapValues: true);
                if (member.Kind != WireKind.Unsupported)
                {
                    result.Members.Add(new WireMember(property.Name, WireName(property), member, IsNullable(property.Type), IsRequired(property.Type)));
                }
                else
                {
                    // Left off, and said so: RASK347 names the member and why, where a deliberate exclusion stays silent.
                    result.Dropped.Add($"'{entity.Name}.{property.Name}' has type '{property.Type.ToDisplayString()}', which {member.Reason}");
                }
            }

            AddRefusals(entity, result, stack, compilation);
            return result;
        }
        finally
        {
            stack.Remove(entity);
        }
    }

    // The key, and the version a form sends back so a stale save is refused.
    private static void AddKey(INamedTypeSymbol entity, WireType result, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        if (AggregateShape.TryGetIdType(entity, out var idType) && idType is not null)
        {
            var id = Classify(idType, false, stack, compilation, unwrapValues: true);
            if (id.Kind != WireKind.Unsupported)
            {
                result.Members.Add(new WireMember("Id", Identifiers.CamelCase("Id"), id));
            }
        }

        if (AggregateShape.HasVersion(entity) && VersionOf(entity) is { } version)
        {
            var held = Classify(version.Type, false, stack, compilation, unwrapValues: true);
            if (held.Kind != WireKind.Unsupported)
            {
                result.Members.Add(new WireMember("Version", WireName(version), held));
            }
        }
    }

    private static IPropertySymbol? VersionOf(INamedTypeSymbol entity)
    {
        for (var current = entity.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", TypeArguments.Length: 1 } &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal))
            {
                return current.GetMembers("Version").OfType<IPropertySymbol>().FirstOrDefault();
            }
        }

        return null;
    }

    // What the entity stores and shows: public, read, mapped, not another entity and not a secret.
    private static IEnumerable<IPropertySymbol> FaceProperties(INamedTypeSymbol entity) =>
        GeneratedModelShape.Properties(entity).Where(property =>
            property is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod.DeclaredAccessibility: Accessibility.Public }
            && !GeneratedModelShape.HasAttribute(property, NotMappedAttribute)
            && !AggregateShape.IsSecret(property.Type) && !AggregateShape.IsHashedValue(property.Type)
            && !AggregateShape.HoldsSecret(property.Type) && !AggregateShape.IsPassword(property.Type)
            && !(property.Type is INamedTypeSymbol named && (AggregateShape.IsEntity(named) || IsRaskDataGeneric(named)))
            && IsStored(entity, property));

    // BelongsTo<T> and the other generic holders of Rask.Data are references and navigations the data face leaves off by design.
    private static bool IsRaskDataGeneric(INamedTypeSymbol type)
    {
        var held = type is { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } && type.TypeArguments[0] is INamedTypeSymbol inner ? inner : type;
        return held.IsGenericType && string.Equals(held.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal);
    }

    // A property with a setter is stored; a get-only one only when it is a list of children or of values the aggregate keeps.
    private static bool IsStored(INamedTypeSymbol entity, IPropertySymbol property) =>
        property.SetMethod is not null
        || GeneratedModelShape.DescribeChild(entity, property) is not null
        || GeneratedModelShape.DescribeValueCollection(entity, property) is not null;

    // ---- the refusals nested in an aggregate ------------------------------------------------------

    // `catch (NameTaken)` works in a page when the type is there, so each refusal an aggregate declares travels with its
    // face — when it can be built from the data it carries. One that cannot (its reason is only a sentence) travels as the
    // Rask refusal it derives, with the server's sentence.
    private static void AddRefusals(INamedTypeSymbol entity, WireType face, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        foreach (var nested in entity.GetTypeMembers().Where(IsNestedRefusal))
        {
            var shape = ClassifyObject(nested, stack, membersMayCarryFiles: false, compilation, unwrapValues: true);
            if (shape.Kind == WireKind.Object)
            {
                face.Refusals.Add(shape);
            }
        }
    }

    private static bool IsNestedRefusal(INamedTypeSymbol type)
    {
        if (type is not { DeclaredAccessibility: Accessibility.Public, IsAbstract: false, IsGenericType: false })
        {
            return false;
        }

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (RefusalBases.Contains(current.Name) &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), "Rask", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
