namespace Rask.Data;

/// <summary>
///     What the rows the new release adds hold in a column it no longer writes: a value the release before, which still
///     reads the column as never NULL, can read — of the column's type, as the column stores it.
/// </summary>
/// <remarks>
///     A moment is now and a day today, both UTC; a number 0, a <c>bool</c> false, a text empty, an id and bytes all
///     zeros or none, a list empty, an enum stored as text one of its names. The value is a placeholder, readable but not
///     true, which is why the migration says it beside the column. Where any value would be wrong — a foreign key, a unique key,
///     a discriminator, a column a check reads (<see cref="Retirement.HoldsNoOtherValue" />), a type Rask does not know —
///     there is none.
/// </remarks>
/// <param name="sql">The provider's dialect.</param>
internal sealed class RetiredDefaults(ModelSql sql)
{
    private static readonly Dictionary<Type, object> Nothing = new()
    {
        [typeof(bool)] = false,
        [typeof(byte)] = (byte)0,
        [typeof(sbyte)] = (sbyte)0,
        [typeof(short)] = (short)0,
        [typeof(ushort)] = (ushort)0,
        [typeof(int)] = 0,
        [typeof(uint)] = 0u,
        [typeof(long)] = 0L,
        [typeof(ulong)] = 0ul,
        [typeof(float)] = 0f,
        [typeof(double)] = 0d,
        [typeof(decimal)] = 0m,
        [typeof(Guid)] = Guid.Empty,
        [typeof(TimeOnly)] = TimeOnly.MinValue,
        [typeof(TimeSpan)] = TimeSpan.Zero,
        [typeof(byte[])] = Array.Empty<byte>(),
    };

    /// <summary>The default's SQL, or null where no value is safe.</summary>
    /// <param name="column">A column that takes no NULL and states no default of its own.</param>
    /// <returns>The SQL.</returns>
    internal string? For(RetiredColumn column)
    {
        if (sql.Provider is not (ProviderNames.SqlServer or ProviderNames.Postgres or ProviderNames.Sqlite) ||
            (column.Property is { } property && Retirement.HoldsNoOtherValue(property, column.Name) is not null))
        {
            return null;
        }

        if (column.HoldsList)
        {
            // PostgreSQL keeps a list of plain values as an array (text[]); everywhere else, and there too for value objects, it is JSON.
            return column.StoreType?.EndsWith("[]", StringComparison.Ordinal) == true ? "'{}'" : Literal(column with { ClrType = typeof(string) }, "[]");
        }

        if (column.ClrType == typeof(DateTime) || column.ClrType == typeof(DateTimeOffset))
        {
            return sql.Now(column.ClrType, column.StoreType);
        }

        if (column.ClrType == typeof(DateOnly))
        {
            return sql.Today();
        }

        if (column.ClrType == typeof(string))
        {
            return IsText(column) ? Literal(column, column.Property?.FindAnnotation(Retirement.Reads)?.Value as string ?? "") : null;
        }

        return Nothing.TryGetValue(column.ClrType, out var nothing) ? Literal(column, nothing) : null;
    }

    private string Literal(RetiredColumn column, object value) =>
        sql.Default(value, sql.Held(column.ClrType, column.StoreType, through: null), stored: false);

    // Text, and not a document or another type read as text: an empty text is no JSON and no uuid.
    private static bool IsText(RetiredColumn column) =>
        column.Property is not null &&
        (column.StoreType is not { } type || type.Contains("char", StringComparison.OrdinalIgnoreCase) || type.Contains("text", StringComparison.OrdinalIgnoreCase));
}
