using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Maps one of the framework's stamps — <c>CreatedAt</c>, <c>UpdatedAt</c>, <c>ArchivedAt</c> — as the
///     <see cref="Moment" /> column it is: the UTC instant, on every provider.
/// </summary>
/// <remarks>
///     A class that declares the stamp itself with another type keeps it as declared — a <see cref="DateTime" /> written
///     before Rask held its stamps as moments, which RASK147 points at — and a stamp no class declares is a shadow
///     <see cref="Moment" />.
/// </remarks>
internal static class StampColumn
{
    /// <summary>
    ///     A stamp nothing wrote yet: <c>0001-01-01T00:00:00Z</c>, what an unstamped <c>DateTime</c> stamp held before —
    ///     a context without Rask's interceptors still saves a row, as it always did, rather than a NULL its column refuses.
    /// </summary>
    internal static readonly Moment Unset = new(DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc));

    /// <summary>Whether <paramref name="stamp" /> was never written: null, or <see cref="Unset" />'s instant.</summary>
    /// <param name="stamp">The stamp.</param>
    /// <returns>True when nothing stamped it.</returns>
    internal static bool IsUnset(Moment? stamp) => stamp is null || stamp.Utc.UtcTicks == 0;

    /// <summary>Maps <paramref name="column" /> on <paramref name="builder" />'s entity.</summary>
    /// <param name="builder">The entity's builder.</param>
    /// <param name="column">The stamp's column, one of <see cref="Columns" />.</param>
    internal static void Map(EntityTypeBuilder builder, string column)
    {
        var type = Declared(builder.Metadata.ClrType, column)?.PropertyType ?? typeof(Moment);
        var property = builder.Property(type, column);
        // Moment itself is mapped here; a moment of the app's own, declared from it, is mapped by its generated model.
        if (type == typeof(Moment))
        {
            ValueObjectColumn.MapMoment(property);
        }
    }

    /// <summary>
    ///     Whether <paramref name="clrType" /> declares the stamp <paramref name="column" />: an instance property of that
    ///     name, at any accessibility, holding a <see cref="Moment" /> (or a moment declared from it) or a
    ///     <see cref="DateTime" />. The declaration is what gives a table the column; nothing inherits one. A private or
    ///     protected stamp is stamped all the same — only code outside the aggregate cannot read it.
    /// </summary>
    /// <param name="clrType">The entity's type.</param>
    /// <param name="column"><see cref="Columns.CreatedAt" />, <see cref="Columns.UpdatedAt" /> or <see cref="Columns.ArchivedAt" />.</param>
    /// <returns>True when the class declares it.</returns>
    internal static bool IsDeclared(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties)] Type clrType,
        string column) =>
        Declared(clrType, column) is { } property &&
        (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is var type &&
        (typeof(Moment).IsAssignableFrom(type) || type == typeof(DateTime));

    // The property of that name the class or a base declares, at any accessibility — the most derived one. Read, never
    // set: a private stamp is the class's own declaration, which EF Core then writes through its backing field.
#pragma warning disable S3011 // reading a non-public declaration is the point: a stamp may be declared at any accessibility
    private static PropertyInfo? Declared(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties)] Type clrType,
        string column) =>
        clrType.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(p => string.Equals(p.Name, column, StringComparison.Ordinal));
#pragma warning restore S3011

    /// <summary>What <paramref name="column" />, a stamp, is set to at <paramref name="utcNow" />.</summary>
    /// <param name="column">
    ///     The stamp's column: a <see cref="Moment" />, a moment of the app's own declared from it, or a
    ///     <see cref="DateTime" /> a class declared.
    /// </param>
    /// <param name="utcNow">Now, in UTC.</param>
    /// <returns>The value to set.</returns>
    /// <exception cref="InvalidOperationException">The stamp is of a type no instant is made of.</exception>
    internal static object Of(IReadOnlyProperty column, DateTime utcNow)
    {
        var type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        if (type == typeof(DateTime))
        {
            return utcNow;
        }

        if (type == typeof(Moment))
        {
            return new Moment(utcNow);
        }

        // A moment of the app's own, declared from Moment: made by its column's converter, from the instant it stores.
        if (typeof(Moment).IsAssignableFrom(type) && column.GetValueConverter() is { } converter)
        {
            if (converter.ProviderClrType == typeof(DateTime))
            {
                return converter.ConvertFromProvider(utcNow)!;
            }

            if (converter.ProviderClrType == typeof(DateTimeOffset))
            {
                return converter.ConvertFromProvider(new DateTimeOffset(utcNow, TimeSpan.Zero))!;
            }
        }

        throw new InvalidOperationException(
            $"'{column.DeclaringType.ClrType.Name}.{column.Name}' is a stamp of {type.Name}: a stamp is a Moment, a moment declared from it, or a DateTime.");
    }
}
