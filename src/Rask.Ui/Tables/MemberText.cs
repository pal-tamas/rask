using System.Reflection;

namespace Rask;

/// <summary>A member of a row as people read it: its name from <c>[Display]</c>, its value in the reader's language.</summary>
internal sealed class MemberText
{
    private const string Nothing = "–";

    private readonly FieldShape? _shape;
    private readonly PropertyInfo _property;

    private MemberText(Type owner, PropertyInfo property) => (_property, _shape) = (property, RaskValidation.ShapeOf(owner, property));

    internal string Name => _property.Name;

    internal string Label => DisplayNames.Of(_property) ?? _property.Name;

    internal bool IsNumber => _shape is { Kind: FieldKind.Number or FieldKind.Integer } || HoldsNumber(_property.PropertyType);

    internal static MemberText Of(LambdaExpression member)
    {
        var body = member.Body is UnaryExpression { NodeType: ExpressionType.Convert, Operand: var inner } ? inner : member.Body;
        return body is MemberExpression { Member: PropertyInfo property, Expression: { } holder }
            ? new MemberText(holder.Type, property)
            : throw new ArgumentException($"A column needs a member of the row, p => p.Name, or a heading and a cell, t.Column(\"Name\", p => …). Got: {member}", nameof(member));
    }

    internal string Text(object? value)
    {
        var held = Unwrapped(value);
        if (held is null)
        {
            return _shape?.NullText ?? Nothing;
        }

        if (_shape?.Format is { } format)
        {
            return string.Format(RaskCulture.Current, format, held);
        }

        return held switch
        {
            bool yes => yes ? RaskStrings.Get(RaskString.TableCellYes, "Yes") : RaskStrings.Get(RaskString.TableCellNo, "No"),
            Enum choice => Labelled(choice),
            Rask.Values.ICode code => code.Name,
            DateOnly day => Format.Day(day),
            DateTime moment => _shape?.Kind == FieldKind.Day ? Format.Day(moment) : Format.Moment(moment),
            DateTimeOffset moment => _shape?.Kind == FieldKind.Day ? Format.Day(moment) : Format.Moment(moment),
            decimal number => _shape?.Scale is { } scale ? Format.Number(number, scale) : Format.Number(number),
            double or float => Format.Number(Convert.ToDouble(held, CultureInfo.InvariantCulture)),
            byte or sbyte or short or ushort or int or uint or long => Format.Number(Convert.ToInt64(held, CultureInfo.InvariantCulture)),
            IFormattable formattable => formattable.ToString(null, RaskCulture.Current),
            _ => held.ToString() ?? "",
        };
    }

    /// <summary>What a value object holds; anything else as it is.</summary>
    internal static object? Unwrapped(object? value) => value switch
    {
        Rask.Values.Text text => text.Value,
        Rask.Values.Number number => number.Value,
        Rask.Values.Integer whole => long.Parse(whole.ToString(), CultureInfo.InvariantCulture), // its derived record declares the Value
        Rask.Values.Day day => day.Value,
        Rask.Values.Moment moment => moment.Utc,
        _ => value,
    };

    private string Labelled(Enum choice) =>
        (_shape?.Options ?? EnumOptions.Of(choice.GetType())).FirstOrDefault(option => Equals(option.Value, choice))?.Label ?? choice.ToString();

    private static bool HoldsNumber(Type type) =>
        Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is >= TypeCode.SByte and <= TypeCode.Decimal && (Nullable.GetUnderlyingType(type) ?? type) is { IsEnum: false };
}
