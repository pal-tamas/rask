using Rask.Core;

namespace Rask.DevTools.Panel;

/// <summary>What stands where a tab has nothing to show yet: what is missing, and how it comes.</summary>
internal sealed partial class DevToolsNothing : Component
{
    /// <summary>What there is none of.</summary>
    public required string Title { get; set; }

    /// <summary>How it comes, where that is not plain.</summary>
    public string? Text { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Empty.Class("border")[
            Ui.EmptyHeader[
                Ui.EmptyTitle[Title],
                Text is { } text ? Ui.EmptyDescription[text] : null
            ]
        ];
}
