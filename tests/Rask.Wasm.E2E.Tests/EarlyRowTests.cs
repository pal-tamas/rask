using Microsoft.Playwright;
using Rask.Core.Live;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A form pressed early is sent only while it stands for what it stood for: the app's first frame may find other rows than the baked page shows, and in a
///     list without keys the same form then stands for another one. The script alone, with the frame's work done by hand.
/// </summary>
public sealed class EarlyRowTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Delete = "<form data-rask-on-submit=\"h1\"><button>Delete</button></form>";
    private const string Rename = "<form data-rask-on-submit=\"h1\"><input name=\"n\"><button>Save</button></form>";

    [Theory]
    [InlineData("<table><tbody><tr><td class=\"who\">Ada</td><td>" + Delete + "</td></tr></tbody></table>")]
    [InlineData("<ul><li><b class=\"who\">Ada</b><div>" + Delete + "</div></li></ul>")]
    [InlineData("<div><div><span class=\"who\">Ada</span><div>" + Delete + "</div></div></div>")]
    [InlineData("<table><tbody><tr><td class=\"who\">Ada</td><td><i>Actions</i>" + Delete + "</td></tr></tbody></table>")]
    public async Task A_rows_button_is_not_pressed_for_the_row_that_took_its_place(string rows)
    {
        Assert.Equal(1, await SentAsync(rows, change: ""));
        Assert.Equal(0, await SentAsync(rows, change: "document.querySelector('.who').textContent = 'Grace'"));
    }

    [Fact]
    public async Task What_was_typed_for_one_row_is_not_written_into_another()
    {
        const string rows = "<ul><li><b class=\"who\">Ada</b>" + Rename + "</li></ul>";
        var page = await PageAsync(rows);

        await page.FillAsync("input", "Ada Lovelace");
        await page.ClickAsync("button");
        await page.EvaluateAsync("() => { document.querySelector('.who').textContent = 'Grace'; document.querySelector('input').value = 'Grace'; window.__raskEarly(); }");

        Assert.Equal("Grace", await page.InputValueAsync("input"));
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.sent"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task A_change_elsewhere_on_the_page_keeps_no_form_back() =>
        Assert.Equal(1, await SentAsync(
            "<p id=\"news\">Loading</p><section><h1>Sign in</h1>" + Rename + "</section>", "document.querySelector('#news').textContent = 'Three new'"));

    [Fact]
    public async Task The_button_pressed_waits_as_it_does_while_a_live_submit_runs_and_no_other()
    {
        var page = await PageAsync("<form data-rask-on-submit=\"h1\"><button id=\"save\">Save</button><button id=\"next\">Save and next</button></form>");
        const string marks = "() => ['form', '#save', '#next'].map(s => document.querySelector(s)).map(e => e.getAttribute('aria-busy') + (e.hasAttribute('data-loading') ? ' loading' : '')).join()";

        await page.ClickAsync("#save");
        var first = await page.EvaluateAsync<string>(marks);
        await page.ClickAsync("#next");
        var second = await page.EvaluateAsync<string>(marks);
        await page.EvaluateAsync("() => window.__raskEarly()");

        Assert.Equal(("true,true loading,null", "true,null,true loading", "null,null,null"), (first, second, await page.EvaluateAsync<string>(marks)));
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.sent"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task A_form_that_shows_no_waiting_shows_none_early_either()
    {
        var page = await PageAsync("<form data-rask-on-submit=\"h1\" data-rask-loading=\"off\"><button>Save</button></form>");

        await page.ClickAsync("button");

        Assert.False(await page.Locator("button").EvaluateAsync<bool>("b => b.hasAttribute('data-loading') || b.hasAttribute('aria-busy')"));
        await page.Context.CloseAsync();
    }

    // How often the form was sent once the runtime took over, after the first frame made its change.
    private async Task<int> SentAsync(string body, string change)
    {
        var page = await PageAsync(body);
        await page.ClickAsync("button");
        var sent = await page.EvaluateAsync<int>("() => { " + change + "; window.__raskEarly(); return window.sent; }");
        await page.Context.CloseAsync();
        return sent;
    }

    // The app's own listener counts: it stands behind the script's, which lets nothing by until the runtime is there.
    private async Task<IPage> PageAsync(string body)
    {
        var context = await playwright.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        // A published page: its app is still on its way after the page has loaded, until the test calls it in.
        await page.SetContentAsync(EarlySubmit.AddTo("<html data-rask-prerendered><head></head><body>" + body + "</body></html>"));
        await page.EvaluateAsync("() => { window.sent = 0; document.addEventListener('submit', e => { e.preventDefault(); window.sent++; }); }");
        return page;
    }
}
