using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask;

/// <summary>What names a row from one drawing to the next: its <c>Id</c>, or its place where it has none.</summary>
internal static class RowKey
{
    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = "A trimmed Id is no Id: the row is then named by its place.")]
    internal static object Of<TRow>(TRow row, int at) => Named<TRow>.Id?.GetValue(row) ?? at;

    private static class Named<TRow>
    {
        [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = "As above.")]
        internal static readonly PropertyInfo? Id = typeof(TRow).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
    }
}
