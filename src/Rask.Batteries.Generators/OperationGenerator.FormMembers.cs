using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// One value a field of an operation's form holds — a parameter, a member of a value object of several values, a member
// of a row — and how it is made back into what the operation takes: held as it is, or a value object of one value held
// as that value and made through its Create, every refusal under the field's path.
public sealed partial class OperationGenerator
{
    private const string FieldShapeFqn = "global::Rask.Core.Forms.FieldShape";
    private const string FieldKindFqn = "global::Rask.Core.Forms.FieldKind";

    /// <summary>A value a field holds, or null for a type no field holds.</summary>
    /// <param name="property">The field's name.</param>
    /// <param name="type">What the operation takes for it.</param>
    /// <param name="optional">Whether it may be null.</param>
    /// <param name="held">The owner's property of that name, read to fill the field; null for none.</param>
    /// <param name="owner">The C# the owner is read off: <c>aggregate</c>, a row's child, a value object.</param>
    /// <param name="lift">
    ///     Whether a value type other than a <c>bool</c> is held as its nullable twin, so it starts
    ///     empty — a new row, an empty group, a parameter nothing prefills — and a field left so is refused as required
    ///     rather than taken as zero.
    /// </param>
    private static FormField? MemberField(string property, ITypeSymbol type, bool optional, IPropertySymbol? held, string owner, bool lift)
    {
        if (type is INamedTypeSymbol named && OneValueOf(named) is { } inner)
        {
            var text = inner.SpecialType == SpecialType.System_String;
            var valueObject = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return new FormField(
                property,
                text ? "string?" : inner.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(TypeFormat) + "?",
                valueObject,
                optional,
                !optional && !(text && AggregateShape.AllowsEmptyText(named)),
                text,
                AggregateShape.IsKeptUnread(named) ? null : FillOf(held, owner, named, inner, nullable: true))
            {
                Shape = DeclaresShape(named) ? valueObject + ".__Field" : null,
                Secret = AggregateShape.IsKeptUnread(named),
            };
        }

        if (!IsFormValue(type))
        {
            return null;
        }

        // One of a fixed set that is a reference: held empty until it is picked, and handed on as it is.
        if (IsCodeValue(type))
        {
            var empty = Optionally(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat));
            return new FormField(property, empty, null, optional, Required: !optional, Text: false, FillOf(held, owner, type, null, nullable: true))
            {
                Plain = true,
            };
        }

        // A bool is never empty — an unticked box is false — so it is held as it is.
        // An implied id is held lifted as a declared one is: it is a struct the error type cannot say it is.
        var lifted = lift && !optional && type.SpecialType != SpecialType.System_Boolean &&
                     ((type.IsValueType && type.TypeKind != TypeKind.Error) || TypedIdShape.IsImplied(type));
        var declared = type.ToDisplayString(TypeFormat);
        var fieldType = lifted ? declared + "?" : declared;
        // A plain value is the domain's to refuse (its Refuse, its attributes), told by the dry run: no required rule of
        // the form's own, unless it is held lifted and so may be left empty.
        return new FormField(
            property,
            fieldType,
            null,
            optional,
            Required: lifted,
            type.SpecialType == SpecialType.System_String,
            FillOf(held, owner, type, null, fieldType.EndsWith("?", System.StringComparison.Ordinal)))
        {
            Lifted = lifted,
        };
    }

    // What the owner holds alike, read for the field: the same type, a value object's one value (`.Value`) for a field
    // of that value object, or for a field of the plain value (`decimal? totalSum` read off `Amount? TotalSum`) — null
    // where it holds none, so a field that may not be empty is only filled off a value object it always holds.
    private static string? FillOf(IPropertySymbol? held, string owner, ITypeSymbol type, ITypeSymbol? inner, bool nullable)
    {
        if (held is null)
        {
            return null;
        }

        var path = owner + "." + held.Name;
        // A BelongsTo is filled as the id it holds, null for none: read off its Key, as the generated `Id` does, since that
        // extension lives in the referenced aggregate's namespace, which this form's file does not import.
        if (BelongsToShape.Is(held))
        {
            return BelongsToShape.KeyTypeOf(held) is { } key && inner is null && Same(Bare(type), key)
                ? KeyOf(held, key, path)
                : null;
        }

        var optional = held.NullableAnnotation == NullableAnnotation.Annotated ||
                       held.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        var valueOf = path + (optional ? "?." : ".") + (Bare(held.Type) is INamedTypeSymbol named ? OneValueMember(named) : "Value");
        if (inner is not null && Same(held.Type, type))
        {
            return valueOf;
        }

        var bare = Bare(inner ?? type);
        // A value object's field is held nullable, so it takes a plain value that may be null as well (`decimal? Paid`); so
        // does a lifted one (`DriverId? DriverId` read off `DriverId? DriverId` for an operation taking `DriverId`).
        if (Same(held.Type, inner ?? type) || Same(held.Type, bare) || ((inner is not null || nullable) && Same(Bare(held.Type), bare)))
        {
            // A field that may not be empty, read off a member that may be: a text starts empty, anything else unread.
            if (optional && !nullable && !TypedIdShape.IsValueType(type))
            {
                return type.SpecialType == SpecialType.System_String ? path + " ?? \"\"" : null;
            }

            return path;
        }

        return inner is null && Bare(held.Type) is INamedTypeSymbol heldType && OneValueOf(heldType) is { } heldValue &&
               Same(Bare(heldValue), bare) && (nullable || !optional)
            ? valueOf
            : null;
    }

    // Where a value object's one value is read: a moment's is its UTC instant, read through the public Utc.
    private static string OneValueMember(INamedTypeSymbol valueObject) =>
        string.Equals(AggregateShape.DeclaredValueBaseOf(valueObject), "Moment", System.StringComparison.Ordinal) ? "Utc.UtcDateTime" : "Value";

    // A nullable value type's underlying type; any other type as it is.
    // `(global::Fleet.VehicleId?)aggregate.Vehicle?.Key` for an optional reference, `(…)aggregate.Flatbed.Key!` for a
    // required one. An implied id is named bare: it is reachable so from the whole project.
    private static string KeyOf(IPropertySymbol held, ITypeSymbol key, string path)
    {
        var name = TypedIdShape.IsImplied(key) ? key.Name : key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return BelongsToShape.IsOptional(held)
            ? "(" + name + "?)" + path + "?.Key"
            : "(" + name + ")" + path + ".Key!";
    }

    private static ITypeSymbol Bare(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

    private static bool Same(ITypeSymbol left, ITypeSymbol right) =>
        SymbolEqualityComparer.Default.Equals(
            left.WithNullableAnnotation(NullableAnnotation.None),
            right.WithNullableAnnotation(NullableAnnotation.None));

    // An instance property of that name, declared on the type or a base of it: a child's Id is its Entity base's.
    private static IPropertySymbol? PropertyNamed(INamedTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic && !p.IsIndexer) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // What a plain member's field is told: its kind, with what its display attributes say. A value object of one value
    // tells its own (`X.__Field`).
    private static string? StatedShape(FormField field, ITypeSymbol type, string? owner, ISymbol? annotated)
    {
        if (field.Shape is { } own)
        {
            return own;
        }

        var shaped = owner is not null && FieldShapeHints.KnownKindOf(type) is { } kind
            ? "new " + FieldShapeFqn + "(" + FieldKindFqn + "." + kind + ")"
            : null;
        return annotated is null ? shaped : FieldShapeHints.Annotated(annotated, TypeOf(annotated), shaped);
    }

    /// <summary>The C# that makes what the operation takes from what the field holds, a refusal added to <c>failures</c>.</summary>
    /// <param name="field">The field.</param>
    /// <param name="given">The C# of what it holds: <c>input.Name</c>, <c>__row.Tonnes</c>.</param>
    /// <param name="name">The C# of its path, under which a refusal is shown: <c>"Name"</c>, <c>__at + ".Tonnes"</c>.</param>
    private static string MadeFrom(FormField field, string given, string name)
    {
        // Handed on as it is held; one that may not be null is refused while it is.
        if (field.Plain)
        {
            return field.Optional
                ? given
                : "global::Rask.Data.GeneratedOperations.Given(() => " + given + " ?? throw " + Missing(name) + ", failures)!";
        }

        // A picked file is handed on as an attachment the save stores; a refusal of the store comes back under this field.
        if (field.Attachment)
        {
            var picked = "__picked_" + field.Property;
            var made = given + " is { } " + picked + " ? " + AttachmentOf(picked, name) + " : ";
            return field.Optional
                ? made + "null"
                : "global::Rask.Data.GeneratedOperations.Given(() => " + made + "throw " + Missing(name) + ", failures)!";
        }

        if (field.Filled)
        {
            return "global::Rask.Data.GeneratedOperations.Given(() => string.IsNullOrWhiteSpace(" + given + ") ? throw " + Missing(name) + " : " + given + ", failures)!";
        }

        if (field.ValueObject is not { } valueObject)
        {
            return field.Lifted
                ? "global::Rask.Data.GeneratedOperations.Given(() => " + given + " is { } __given ? __given : throw " + Missing(name) + ", failures)"
                : given;
        }

        string make;
        if (field.Optional)
        {
            make = valueObject + ".CreateOptional(" + given + ", " + name + ")";
        }
        else if (field.Text)
        {
            make = valueObject + ".Create(" + given + " ?? \"\", " + name + ")";
        }
        else
        {
            make = given + " is { } __given ? " + valueObject + ".Create(__given, " + name + ") : throw " + Missing(name);
        }

        return "global::Rask.Data.GeneratedOperations.Given(() => " + make + ", failures)" + (field.Optional ? "" : "!");
    }

    // A refusal for a field left empty that may not be.
    private static string Missing(string name) =>
        "global::Rask.Data.GeneratedOperations.Refused(new " + FailureFqn + "[] { new " + FailureFqn + "(global::Rask.Rules.Required, new[] { " + name + " }) })";

    // Whether a field holds nothing: blank text, or null.
    private static string Empty(FormField field, string given)
    {
        if (field.Text)
        {
            return "string.IsNullOrWhiteSpace(" + given + ")";
        }

        return field.PropertyType.EndsWith("?", System.StringComparison.Ordinal) ? given + " is null" : "false";
    }
}
