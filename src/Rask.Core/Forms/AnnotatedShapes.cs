using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Rask.Core.Forms;

// The shape a member's display attributes give it, for a model that registered none (a hand-written one): whether it is
// edited at all ([Editable]), whether an emptied text stays "" and how a list writes it ([DisplayFormat]), the control it
// names ([UIHint]) and whether a list shows it ([ScaffoldColumn]). A rule — a length, a pattern, the input a value is
// typed into — is its value object's, never an attribute's. A generated model or read face registers the same reading, made at compile time,
// so its members are not reflected over.
internal static class AnnotatedShapes
{
    // Per property, once. Bounded by the members of the models an app binds.
    private static readonly ConcurrentDictionary<PropertyInfo, FieldShape?> Read = new();

    /// <summary>What <paramref name="property" />'s attributes say about its field, or null when they say nothing.</summary>
    internal static FieldShape? Of(PropertyInfo property) => Read.GetOrAdd(property, Annotated);

    // What a member holds, by its type: what a generated model registers for a member of no value object.
    internal static FieldKind KindOf(Type type)
    {
        var held = Nullable.GetUnderlyingType(type) ?? type;
        if (held.IsEnum || Rask.Values.CodeKinds.Is(held))
        {
            return FieldKind.Choice;
        }

        if (held == typeof(DateOnly))
        {
            return FieldKind.Day;
        }

        if (held == typeof(DateTime) || held == typeof(DateTimeOffset))
        {
            return FieldKind.Moment;
        }

        return Type.GetTypeCode(held) switch
        {
            TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
                or TypeCode.Int64 or TypeCode.UInt64 => FieldKind.Integer,
            TypeCode.Single or TypeCode.Double or TypeCode.Decimal => FieldKind.Number,
            _ => FieldKind.Text,
        };
    }

    private static FieldShape? Annotated(PropertyInfo property)
    {
        var attributes = property.GetCustomAttributes(inherit: true);
        var readOnly = attributes.OfType<EditableAttribute>().Any(static e => !e.AllowEdit);
        var display = attributes.OfType<DisplayFormatAttribute>().FirstOrDefault();
        var keepEmpty = display is { ConvertEmptyStringToNull: false };
        var format = display?.DataFormatString is { Length: > 0 } written ? written : null;
        var nullText = display?.NullDisplayText;
        var listed = !attributes.OfType<ScaffoldColumnAttribute>().Any(static c => !c.Scaffold);
        var hint = attributes.OfType<UIHintAttribute>().FirstOrDefault()?.UIHint is { Length: > 0 } named ? named : null;
        if (!readOnly && !keepEmpty && hint is null && format is null && nullText is null && listed)
        {
            return null;
        }

        return new FieldShape(KindOf(property.PropertyType))
        {
            ReadOnly = readOnly,
            KeepEmpty = keepEmpty,
            Hint = hint,
            Format = format,
            NullText = nullText,
            Listed = listed,
        };
    }
}
