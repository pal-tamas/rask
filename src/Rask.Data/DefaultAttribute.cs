namespace Rask.Data;

/// <summary>
///     What the database puts in this member's column for a row written without it: <c>[Default(10000)] public Limit Limit
///     { get; private set; }</c>, as Laravel's <c>$attributes</c> — the attribute form of <c>b.Default(x =&gt; x.Limit,
///     Limit.Create(10000))</c>.
/// </summary>
/// <remarks>
///     The constant is converted to the member's type: through the value object's own <c>Create</c> for a value object over
///     one value, so a default the value object refuses fails the model's build; to the type itself for a number, a text, a
///     flag or an enum. The column's default is the same <c>Default(…)</c> writes, so a model moving to the attribute
///     changes no migration. The database's clock (<c>() =&gt; Clock.Now</c>) stays in <c>Configure</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class DefaultAttribute : Attribute
{
    /// <summary>The column's default, <paramref name="value" />.</summary>
    /// <param name="value">The default, as C# writes the constant: <c>10000</c>, <c>"HU"</c>, <c>true</c>.</param>
    public DefaultAttribute(object value) => Value = value;

    /// <summary>The constant as it was written.</summary>
    public object Value { get; }
}
