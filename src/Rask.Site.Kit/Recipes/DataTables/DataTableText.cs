using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Site.Kit;

/// <summary>A member of a row as people read it: its name from <c>[Display]</c>, its value in the reader's language.</summary>
internal sealed record DataTableText(PropertyInfo Property)
{
    public string Name => Property.Name;

    public string Label => Property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? Property.Name;

    public bool IsNumber => Type.GetTypeCode(Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType) is >= TypeCode.SByte and <= TypeCode.Decimal
        && !(Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType).IsEnum;

    public static DataTableText Of(LambdaExpression member) =>
        (member.Body is UnaryExpression { Operand: var inner } ? inner : member.Body) is MemberExpression { Member: PropertyInfo property }
            ? new DataTableText(property)
            : throw new ArgumentException($"A column needs a member of the row, p => p.Name, or a heading and a cell, t.Column(\"Name\", p => …). Got: {member}", nameof(member));

    public static string Of(object? value) => value switch
    {
        null => "–",
        bool yes => yes ? DataTableWords.Yes : DataTableWords.No,
        Enum choice => EnumOptions.Of(choice.GetType()).FirstOrDefault(option => Equals(option.Value, choice))?.Label ?? choice.ToString(),
        ICode code => code.Name,
        DateOnly day => Format.Day(day),
        DateTime moment => Format.Moment(moment),
        decimal number => Format.Number(number),
        double number => Format.Number(number),
        int or long or short or byte => Format.Number(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
        _ => value.ToString() ?? "",
    };
}
