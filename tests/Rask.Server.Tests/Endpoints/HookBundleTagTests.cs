using Rask.Server.Http;

namespace Rask.Server.Tests.Endpoints;

/// <summary>
///     The behaviour hooks' <c>&lt;script&gt;</c> goes into a first response only when the page asks for a hook.
/// </summary>
public sealed class HookBundleTagTests
{
    private const string Version = "?v=0123456789abcdef";

    private static readonly string[] Urls = [.. HookBundleTag.Scripts.Select(script => Url(script.Name))];

    private const string Runtime = "<script src=\"/rask/rask.js?v=0123456789abcdef\"></script>";

    private static string Url(string script) => "/rask/rask-hooks" + (script.Length == 0 ? "" : "/" + script) + ".js" + Version;

    private static string Tag(string script) => $"<script src=\"{Url(script)}\" data-rask-hooks=\"{script}\" data-rask-managed></script>";

    [Fact]
    public void A_page_with_no_hooked_attribute_is_sent_as_it_was_rendered()
    {
        var html = $"<html><head></head><body><button data-rask-on-click=\"h0\" data-rask-focus-trap>go</button>{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, string.Empty, Urls);

        Assert.Same(html, sent);
    }

    [Theory]
    [InlineData("<span data-rask-tooltip=\"tip\"></span>")]
    [InlineData("<dialog data-rask-modal-open=\"true\"></dialog>")]
    [InlineData("<div popover id=\"menu\"></div>")]
    [InlineData("<input type=\"checkbox\" role=\"switch\">")]
    [InlineData("<div role=\"tablist\"></div>")]
    [InlineData("<div role=\"menu\"></div>")]
    [InlineData("<div role=\"listbox\" aria-activedescendant=\"o1\"></div>")]
    public void A_page_that_asks_for_a_hook_gets_the_bundle_after_the_runtime(string hooked)
    {
        var html = $"<html><head></head><body>{hooked}{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, string.Empty, Urls);

        Assert.Equal(
            $"<html><head></head><body>{hooked}{Runtime}{Tag("")}</body></html>",
            sent);
    }

    [Theory]
    [InlineData("<div data-rask-calendar=\"{}\"></div>", "calendar")]
    [InlineData("<div data-rask-list=\"\"></div>", "list")]
    [InlineData("<form data-rask-confirm-leave=\"\"></form>", "leave")]
    public void A_component_with_a_script_of_its_own_gets_it_after_the_hooks_it_leans_on(string drawn, string script)
    {
        var html = $"<html><head></head><body>{drawn}{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, string.Empty, Urls);

        Assert.Equal($"<html><head></head><body>{drawn}{Runtime}{Tag("")}{Tag(script)}</body></html>", sent);
    }

    [Fact]
    public void A_page_that_draws_everything_gets_every_script_once_in_the_order_they_run_in()
    {
        var drawn = string.Concat(HookBundleTag.Scripts.Reverse().SelectMany(script => script.Attributes).Select(name => $"<div {name}=\"menu\"></div>"));
        var html = $"<html><body>{drawn}{drawn}{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, "/shop", Urls);

        // One script no attribute asks for: the browser fetches it when a row goes that held focus.
        var tags = string.Concat(HookBundleTag.Scripts.Where(static script => script.Attributes.Length > 0).Select(script => Tag(script.Name).Replace("src=\"", "src=\"/shop", StringComparison.Ordinal)));
        Assert.Equal($"<html><body>{drawn}{drawn}{Runtime}{tags}</body></html>", sent);
    }

    [Fact]
    public void A_role_that_asks_for_no_hook_and_a_longer_name_that_starts_like_a_hooks_ask_for_nothing()
    {
        var html = $"<html><head></head><body><p role=\"status\" data-rask-focus-trap><button role=\"menuitem\"></button></p><p data-rask-popover-open=\"true\">(data-rask-tooltip)</p>{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, string.Empty, Urls);

        Assert.Same(html, sent);
    }

    [Fact]
    public void The_tag_goes_before_the_last_body_end_tag_when_a_script_spells_one_out()
    {
        var html = $"<html><body><div data-rask-lock></div><script>var s = \"</body>\";</script>{Runtime}</body></html>";

        var sent = HookBundleTag.AddTo(html, string.Empty, Urls);

        Assert.EndsWith($"{Runtime}{Tag("")}</body></html>", sent, StringComparison.Ordinal);
    }
}
