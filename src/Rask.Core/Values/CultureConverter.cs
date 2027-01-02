using System.ComponentModel;
using System.Globalization;

namespace Rask.Values;

/// <summary>
///     Reads a <see cref="Culture" /> from its tag where .NET converts text through a <see cref="TypeConverter" />: the
///     configuration binder, so <c>"Rask": { "Cultures": [ "hu", "en-GB" ] }</c> binds to <c>IList&lt;Culture&gt;</c>.
/// </summary>
internal sealed class CultureConverter : TypeConverter
{
    /// <inheritdoc />
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    /// <inheritdoc />
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    /// <inheritdoc />
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string tag ? Culture.Of(tag) : base.ConvertFrom(context, culture, value);

    /// <inheritdoc />
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        destinationType == typeof(string) && value is Culture named ? named.Tag : base.ConvertTo(context, culture, value, destinationType);
}
