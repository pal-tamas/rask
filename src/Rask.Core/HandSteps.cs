using System.ComponentModel;

namespace Rask.Core;

/// <summary>
///     What the steps a component writes by hand, a method or an indexer that keeps what it is told in a field, had said of one instance: before any of them
///     ran, and as this render's chain began. Generated beside such a component; nothing for an app to write.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class HandSteps
{
    internal object?[]? First { get; private set; }

    internal object?[] Last { get; private set; } = [];

    /// <summary><paramref name="held" /> as the type of <paramref name="field" />, for generated code that cannot name it.</summary>
    /// <param name="field">The field it goes back to.</param>
    /// <param name="held">What was read from that field.</param>
    /// <typeparam name="T">The field's type.</typeparam>
    public static T As<T>(T field, object? held) => (T)held!;

    internal void Began(object?[] now)
    {
        First ??= now;
        Last = now;
    }
}
