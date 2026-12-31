using Rask.Core.Virtualization;

namespace Rask;

/// <summary>One render's reading of a list: the rows on offer, which of them are drawn, and what is chosen.</summary>
internal sealed record PickerView(IReadOnlyList<PickRow> Rows, IReadOnlyList<object?> Picked, IReadOnlyList<PickRow> Faces, VirtualWindow? Window, int Found)
{
    /// <summary>Where the first chosen row is, or -1.</summary>
    internal int PickedAt { get; } = Rows.Index().Where(row => Picked.Contains(row.Item.Value)).Select(static row => row.Index).DefaultIfEmpty(-1).First();

    /// <summary>What opens the list says: the words of what is chosen, or null for nothing.</summary>
    internal string? Says => Faces.Count == 0 ? null : string.Join(", ", Faces.Select(static face => face.Text));

    internal bool IsPicked(PickRow row) => Picked.Contains(row.Value);
}
