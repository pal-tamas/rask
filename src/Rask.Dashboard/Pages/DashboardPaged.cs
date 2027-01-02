namespace Rask.Dashboard.Pages;

/// <summary>A table with its pager under it.</summary>
internal sealed partial class DashboardPaged : Component
{
    /// <summary>The page shown, from 0.</summary>
    public int Page { get; set; }

    /// <summary>How many rows a page has.</summary>
    public int PerPage { get; set; }

    /// <summary>How many rows there are.</summary>
    public int Total { get; set; }

    /// <summary>Raised with the page asked for, from 0.</summary>
    public Callback<int> OnPage { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("flex flex-col gap-4")[
            Children ?? [],
            DashboardPager.Page(Page).PerPage(PerPage).Total(Total).OnPage(OnPage)
        ];
}
