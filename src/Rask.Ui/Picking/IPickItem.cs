namespace Rask;

/// <summary>One row, as the page wrote it: the package's own part or one of an app's.</summary>
internal interface IPickItem
{
    object? Value { get; }

    bool? None { get; }

    string? Text { get; }

    bool? Disabled { get; }

    IEnumerable<Component?>? Written { get; }

    PickRow AsRow()
    {
        var words = Text ?? UiPickItem.WordsIn(Written).Trim();
        return new PickRow(None == true ? null : Value ?? words, words, null, Disabled == true, this);
    }
}
