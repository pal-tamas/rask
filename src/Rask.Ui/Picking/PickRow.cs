namespace Rask;

/// <summary>One row a list offers: the value it stands for, the words it is found and named by, and what draws it otherwise: the part written for it, or what the app draws in its row.</summary>
internal sealed record PickRow(object? Value, string Text, string? Detail = null, bool Off = false, UiPickItem? Written = null, Func<IEnumerable<Component?>>? Draw = null)
{
    /// <summary>What it shows where nothing is written in it.</summary>
    internal IEnumerable<Component?> Faces => Draw?.Invoke() ?? [Detail is null ? Markup.Span.Class("ui-row")[Text] : Markup.Span.Class("ui-row")[Text, Markup.Span.Class("ui-row-detail")[Detail]]];

    /// <summary>Whether the kit draws it on two lines.</summary>
    internal bool IsTall => Detail is not null && Draw is null && Written is null;

    /// <summary>What a windowed row says whole of the words it cuts short.</summary>
    internal string Title => Detail is null ? Text : Text + "\n" + Detail;
}
