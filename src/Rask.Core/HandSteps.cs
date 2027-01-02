using System.ComponentModel;

namespace Rask.Core;

/// <summary>
///     What the steps a component writes by hand, a method or an indexer that keeps what it is told in a field, had said of one instance: before any of them
///     ran, and as this render's chain began. Generated beside such a component; nothing for an app to write.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class HandSteps
{
    // Three lists for the life of the instance, filled again by every render: a form or a table is drawn on every key.
    private object?[]? _now;

    internal object?[] First { get; private set; } = [];

    internal object?[] Last { get; private set; } = [];

    /// <summary>Whether this render's chain is the first the instance was built by: nothing was said before it.</summary>
    internal bool IsNew => ReferenceEquals(First, Last);

    /// <summary>A list as long as the others, for what the chain says now.</summary>
    internal object?[] Now => _now ??= new object?[Last.Length];

    /// <summary><paramref name="held" /> as the type of <paramref name="field" />, for generated code that cannot name it.</summary>
    /// <param name="field">The field it goes back to.</param>
    /// <param name="held">What was read from that field.</param>
    /// <typeparam name="T">The field's type.</typeparam>
    public static T As<T>(T field, object? held) => (T)held!;

    /// <summary>The list to read the instance into as a chain begins, <paramref name="count" /> long.</summary>
    internal object?[] Began(int count)
    {
        if (First.Length == 0)
        {
            First = new object?[count];
            Last = First;
        }
        else if (IsNew)
        {
            Last = new object?[count];
        }

        return Last;
    }
}
