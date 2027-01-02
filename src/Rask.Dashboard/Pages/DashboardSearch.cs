namespace Rask.Dashboard.Pages;

/// <summary>The search box above a panel's table: an input with the magnifying glass, and its placeholder as its name.</summary>
internal sealed partial class DashboardSearch : Component
{
    public string? Value { get; set; }

    public required string Placeholder { get; set; }

    public Callback<string> OnChange { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.InputGroup[
            Ui.InputGroupInput
                .Value(Value ?? string.Empty)
                .Type(InputType.Search)
                .Placeholder(Placeholder)
                .Aria("label", Placeholder)
                .OnChange(ChangedAsync),
            Ui.InputGroupAddon[Lucide.Search]
        ];

    private Task ChangedAsync(string value) => OnChange.Invoke(value).AsTask();
}
