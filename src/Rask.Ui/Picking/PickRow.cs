namespace Rask;

/// <summary>One row a list offers: the value it stands for, the words it is found and named by, and the part that draws it when one is written.</summary>
internal sealed record PickRow(object? Value, string Text, string? Detail = null, bool Off = false, UiPickItem? Written = null)
{
    /// <summary>What a windowed row says whole of the words it cuts short.</summary>
    internal string Title => Detail is null ? Text : Text + "\n" + Detail;
}
