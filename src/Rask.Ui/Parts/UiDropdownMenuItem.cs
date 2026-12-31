namespace Rask;

/// <remarks>
///     <para><b>Delete a row</b></para>
///     <para>
///         <c>Ui.DropdownMenuItem.Delete(() =&gt; Remove(s.Id), s.Name)</c> is a menu row that deletes: a trash icon, the word "Delete", the destructive look, and
///         the question "Delete {name}?" asked before the handler runs, in the app's confirm dialog. The name goes into the question as text, never as markup,
///         and a long one wraps. Give the row a <c>Key</c> so that a yes acts on the row it was asked about.
///     </para>
/// </remarks>
public sealed partial class UiDropdownMenuItem
{
    /// <summary>A row that deletes, after asking: <c>Ui.DropdownMenuItem.Delete(() =&gt; Remove(s.Id), s.Name)</c>.</summary>
    /// <param name="remove">What deletes the row.</param>
    /// <param name="name">What the row is called, which the question names.</param>
    public UiDropdownMenuItem Delete(Func<Task> remove, string name)
    {
        ArgumentNullException.ThrowIfNull(remove);
        return Deleting(this.OnClick(remove), name);
    }

    /// <inheritdoc cref="Delete(Func{Task}, string)" />
    public UiDropdownMenuItem Delete(Action remove, string name)
    {
        ArgumentNullException.ThrowIfNull(remove);
        return Deleting(this.OnClick(remove), name);
    }

    private static UiDropdownMenuItem Deleting(UiDropdownMenuItem item, string name)
    {
        var destructive = item.Variant(Ui.DropdownMenuItemVariant.Destructive);
        destructive.Confirm(RaskStrings.Get(RaskString.DeleteQuestion, "Delete {0}?", name)).Children = [Lucide.Trash2, RaskStrings.Get(RaskString.ActionDelete, "Delete")];
        return destructive;
    }
}
