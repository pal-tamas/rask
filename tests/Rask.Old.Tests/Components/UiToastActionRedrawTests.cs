using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Testing;

#pragma warning disable RASK014 // the root of the page under test

namespace Rask.OldTests.Components;

/// <summary>The button of a toast the kit draws shows what it changed on the page that said it.</summary>
public sealed class UiToastActionRedrawTests
{
    [Fact]
    public async Task A_toasts_button_redraws_the_page_that_said_it()
    {
        var toasted = new ToastedPage();
        var page = Rendered.Render(() => toasted, new ServiceCollection().AddSingleton<IToaster, Toaster>().BuildServiceProvider());

        await page.On("#say").Click();
        await page.On("[data-ui-toast-action-button]").Click();

        Assert.Equal("saved 1", page.Find("#saved").Text);
    }
}

/// <summary>That page beside the kit's toasts.</summary>
public sealed partial class ToastedPage : Component
{
    protected override Component? Render() => Div[RefusedOnce, Ui.Toast];
}

/// <summary>A page that is refused, and saves when its toast's button says so.</summary>
public sealed partial class RefusedOnce : Component
{
    private int _saved;

    protected override Component? Render() =>
        Div[P.Id("saved")[$"saved {_saved}"], Button.Id("say").OnClick(() => Toast.Error("Not saved.").Action("Save anyway", () => _saved++))["Say"]];
}
