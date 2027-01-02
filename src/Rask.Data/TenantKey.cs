namespace Rask.Data;

/// <summary>
///     A tenant, by the key its aggregate is keyed by — a number, a <see cref="Guid" />, or a string holding one — as a
///     test database takes it: <c>TestDatabase.Start&lt;AppDbContext&gt;(tenant: acme)</c>, <c>database.InTenant(globex)</c>.
/// </summary>
/// <remarks>
///     Written as the key itself; the conversion is implicit, as the generated <c>Tenant.Use(id)</c> takes it. A typed id
///     is passed as its value (<c>tenant: shop.Value</c>). A number is carried the way <c>Tenant.Use(42)</c> carries it.
/// </remarks>
public readonly struct TenantKey : IEquatable<TenantKey>
{
    private readonly Guid _guid;
    private readonly string? _text;

    private TenantKey(Guid guid, string? text)
    {
        _guid = guid;
        _text = text;
    }

    // The key is the one way to write a tenant here, as it is in Tenant.Use(id): a FromInt32 beside it would be a second.
#pragma warning disable CA2225
    /// <summary>The tenant keyed by <paramref name="tenant" />.</summary>
    /// <param name="tenant">The tenant's key.</param>
    public static implicit operator TenantKey(Guid tenant) => new(tenant, text: null);

    /// <summary>The tenant numbered <paramref name="tenant" />.</summary>
    /// <param name="tenant">The tenant's number — the value its rows hold in <c>TenantId</c>.</param>
    public static implicit operator TenantKey(int tenant) => new(TenantNumber.ToGuid(tenant), text: null);

    /// <summary>The tenant numbered <paramref name="tenant" />.</summary>
    /// <param name="tenant">The tenant's number — the value its rows hold in <c>TenantId</c>.</param>
    public static implicit operator TenantKey(long tenant) => new(TenantNumber.ToGuid(tenant), text: null);

    /// <summary>The tenant keyed by <paramref name="tenant" />, a <see cref="Guid" /> written out.</summary>
    /// <param name="tenant">The tenant's key; read when the tenant is opened, which refuses one that holds no <see cref="Guid" />.</param>
    public static implicit operator TenantKey(string tenant) => new(Guid.Empty, tenant ?? "");
#pragma warning restore CA2225

    /// <summary>Whether two keys name the same tenant.</summary>
    /// <param name="left">One key.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(TenantKey left, TenantKey right) => left.Equals(right);

    /// <summary>Whether two keys name different tenants.</summary>
    /// <param name="left">One key.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(TenantKey left, TenantKey right) => !left.Equals(right);

    /// <inheritdoc />
    public bool Equals(TenantKey other) => _guid == other._guid && string.Equals(_text, other._text, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TenantKey other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_guid, _text is null ? 0 : StringComparer.Ordinal.GetHashCode(_text));

    /// <inheritdoc />
    public override string ToString() => _text ?? _guid.ToString("D");

    /// <summary>The <see cref="Guid" /> the framework carries the tenant in.</summary>
    /// <exception cref="FormatException">The key is a string that holds no <see cref="Guid" />.</exception>
    internal Guid ToGuid()
    {
        if (_text is null)
        {
            return _guid;
        }

        return Guid.TryParse(_text, out var parsed)
            ? parsed
            : throw new FormatException(
                $"\"{_text}\" is not a tenant's key: a string key holds a Guid written out, as the tenant's own rows hold it.");
    }
}
