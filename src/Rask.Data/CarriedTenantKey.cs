namespace Rask.Data;

/// <summary>A tenant row's own key, of whatever type its aggregate is keyed by, read as the <see cref="Guid" /> the framework carries.</summary>
internal static class CarriedTenantKey
{
    /// <summary>
    ///     <paramref name="key" /> as the <see cref="Guid" /> the framework carries it in: a <see cref="Guid" />, a number, a
    ///     typed id over one of them, or a <see cref="string" /> holding a <see cref="Guid" />.
    /// </summary>
    /// <param name="key">The tenant's key, as read off its row.</param>
    /// <exception cref="FormatException">A text key that holds no <see cref="Guid" />.</exception>
    /// <exception cref="NotSupportedException">A key of a type no tenant is keyed by.</exception>
    internal static Guid Of(object key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key is string text
            ? ((TenantKey)text).ToGuid()
            : TenantColumn.Carried(key) ?? throw new NotSupportedException(
                $"A {key.GetType().Name} is not a tenant's key; a tenant is keyed by a Guid, an int, a long, a typed id over one of them, or a string holding a Guid.");
    }
}
