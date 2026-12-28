namespace Rask.Core.Forms;

// What a form's model held at one moment, value by value, so it can be compared once the reader has typed into the model.
// Values are compared by their own equality: one that has none is another one each time it is read, and so counts as changed.
internal sealed class StoredFields
{
    private readonly List<object?> _shown = [];
    private readonly List<object?> _unread = [];

    private StoredFields(IStoredFields model) => model.Tell(_shown, _unread);

    /// <summary>What <paramref name="model" /> holds now, or null for a model that is not read from a versioned aggregate.</summary>
    internal static StoredFields? Of(object? model) => model is IStoredFields fields ? new StoredFields(fields) : null;

    /// <summary>Whether <paramref name="other" /> was read with every value this one was.</summary>
    internal bool ShowsAs(StoredFields other) => _shown.SequenceEqual(other._shown);

    /// <summary>Whether what <paramref name="other" /> gives for the values the form cannot read is what this one started with.</summary>
    internal bool GivesAs(StoredFields other) => _unread.SequenceEqual(other._unread);
}
