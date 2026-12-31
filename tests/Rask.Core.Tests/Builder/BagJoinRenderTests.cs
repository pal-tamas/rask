using Rask.Testing;

namespace Rask.Core.Tests.Builder;

/// <summary>The names a chain says are those of this render: what an earlier one said and this one does not is gone, with or without a key.</summary>
public sealed partial class BagJoinRenderTests : ComponentTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_name_no_longer_said_is_gone_and_none_is_said_twice(bool keyed)
    {
        var page = Render(BagJoinPage.IsKeyed(keyed));
        Assert.Equal(("1", "true", "x"), Said(page));

        await page.On("#next").Click();
        Assert.Equal(("2", null, "x"), Said(page));

        await page.On("#next").Click();
        Assert.Equal(("3", "true", "x"), Said(page));
    }

    private static (string? Label, string? Pressed, string? Mark) Said(Rendered page)
    {
        var it = page.Find("#it");
        return (it.Attribute("aria-label"), it.Attributes.GetValueOrDefault("aria-pressed"), it.Attribute("data-mark"));
    }
}

public sealed partial class BagJoinPage : Component
{
    private int _step = 1;

    public bool IsKeyed { get; set; }

    protected override Component? Render()
    {
        var it = Span.Id("it").Aria("label", $"{_step}");
        it = IsKeyed ? it.Key(1) : it;
        return Div[_step % 2 == 1 ? it.Aria("pressed", "true").Data("mark", "x") : it.Data("mark", "x"), Button.Id("next").OnClick(() => _step++)["Next"]];
    }
}
