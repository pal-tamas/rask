using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Auth;

/// <summary>
/// The column a session or a passkey keeps a numbered account in: the account's number, as an <see cref="int" /> or a
/// <see cref="long" />, for the <see cref="Guid" /> Rask carries it as (<see cref="AccountNumber" />).
/// </summary>
internal static class AccountNumberColumn
{
    private static readonly ValueConverter<Guid, int> IntColumn =
        new(id => AccountNumber.Of<int>(id), number => AccountNumber.ToGuid(number));

    private static readonly ValueConverter<Guid, long> LongColumn =
        new(id => AccountNumber.Of<long>(id), number => AccountNumber.ToGuid(number));

    /// <summary>Keeps <paramref name="userId" /> as <paramref name="number" />: <see cref="int" /> or <see cref="long" />.</summary>
    /// <param name="userId">The session's or the passkey's <c>UserId</c>.</param>
    /// <param name="number">The number the account's key holds.</param>
    internal static void Map(PropertyBuilder<Guid> userId, Type number) =>
        userId.HasConversion(number == typeof(int) ? IntColumn : (ValueConverter)LongColumn);
}
