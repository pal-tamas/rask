namespace Rask.Data;

/// <inheritdoc />
/// <typeparam name="TKey">The referenced row's key: <c>CompanyId</c>.</typeparam>
internal sealed class MissingNamer<TKey>(Func<TKey, string> message) : IMissingNamer
{
    public string? Say(object? id) => id is TKey key ? message(key) : null;
}
