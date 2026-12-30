using System.Text.RegularExpressions;
using Rask.Core.Routing;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     Flux's button: what each prop writes, its two tags, its parts, and Rask's own behaviour on top.
/// </summary>
/// <remarks>
///     How it LOOKS is held to fluxui.dev by <c>flux parity button</c>; these hold the markup
///     contract. <c>Ui.Button</c> is reached through its group class, here as in a component.
/// </remarks>
public partial class UiButtonTests
{
    [Fact]
    public void A_plain_button_is_the_outline_at_the_base_size_and_shows_its_children()
    {
        var html = Ui.Button["Save"].ToHtml();

        Assert.StartsWith("<button class=\"relative [:where(&amp;)]:inline-flex ", html, StringComparison.Ordinal);
        Assert.Contains(" h-10 [:where(&amp;)]:px-4 [:where(&amp;)]:text-sm [:where(&amp;)]:rounded-lg [:where(&amp;)]:gap-2 ", html, StringComparison.Ordinal);
        Assert.Contains(" bg-white ", html, StringComparison.Ordinal);
        Assert.EndsWith(" data-ui-button data-ui-group-target type=\"button\">Save</button>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.ButtonVariant.Outline, "border-b-zinc-300/80")]
    [InlineData(Ui.ButtonVariant.Primary, "bg-old-accent")]
    [InlineData(Ui.ButtonVariant.Filled, "bg-zinc-800/5")]
    [InlineData(Ui.ButtonVariant.Danger, "bg-red-500")]
    [InlineData(Ui.ButtonVariant.Ghost, "hover:bg-zinc-800/5")]
    [InlineData(Ui.ButtonVariant.Subtle, "text-zinc-500")]
    public void Every_variant_draws_its_own_surface(Ui.ButtonVariant variant, string expected) =>
        Assert.Contains(expected, Ui.Button.Variant(variant)["Save"].ToHtml(), StringComparison.Ordinal);

    [Theory]
    [InlineData(Ui.ButtonSize.Base, "h-10 [:where(&amp;)]:px-4 [:where(&amp;)]:text-sm [:where(&amp;)]:rounded-lg [:where(&amp;)]:gap-2")]
    [InlineData(Ui.ButtonSize.Sm, "h-8 [:where(&amp;)]:px-3 [:where(&amp;)]:text-sm [:where(&amp;)]:rounded-md [:where(&amp;)]:gap-2")]
    [InlineData(Ui.ButtonSize.Xs, "h-6 [:where(&amp;)]:px-2 [:where(&amp;)]:text-xs [:where(&amp;)]:rounded-md [:where(&amp;)]:gap-1")]
    public void Every_size_sets_its_height_padding_and_type(Ui.ButtonSize size, string expected) =>
        Assert.Contains(expected, Ui.Button.Size(size)["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_variant_a_size_and_a_colour_are_steps_that_compose()
    {
        var html = Ui.Button.Filled.Sm.Blue["Save"].ToHtml();

        Assert.Contains("h-8 [:where(&amp;)]:px-3", html, StringComparison.Ordinal);
        Assert.Contains("bg-(--ui-hue-400)/20", html, StringComparison.Ordinal);
        Assert.Contains("[--ui-hue-400:var(--color-blue-400)]", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_smallest_outline_casts_no_shadow()
    {
        var small = Ui.Button.Xs["Save"].ToHtml();
        var regular = Ui.Button["Save"].ToHtml();

        Assert.Contains("shadow-none", small, StringComparison.Ordinal);
        Assert.Contains("shadow-xs", regular, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hue_on_the_outline_keeps_the_white_surface_and_mixes_into_text_and_border()
    {
        var html = Ui.Button.Color(Ui.Color.Green)["Approve"].ToHtml();

        Assert.Contains(" bg-white ", html, StringComparison.Ordinal);
        Assert.Contains("text-(color:--ui-hue-700)", html, StringComparison.Ordinal);
        Assert.Contains("border-[color:color-mix(in_oklab,var(--ui-hue-500)_18%,var(--color-zinc-200))]", html, StringComparison.Ordinal);
        Assert.Contains("[--ui-hue-500:var(--color-green-500)]", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.Color.Blue, "var(--color-blue-400)")]
    [InlineData(Ui.Color.Indigo, "var(--color-indigo-300)")]
    [InlineData(Ui.Color.Purple, "var(--color-purple-300)")]
    public void The_shade_that_reads_on_a_dark_surface_is_400_and_300_for_indigo_and_purple(Ui.Color hue, string shade) =>
        Assert.Contains("[--ui-hue-accent:" + shade + "]", Ui.Button.Color(hue)["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_primary_of_a_colour_repoints_the_accent_for_that_one_button()
    {
        var blue = Ui.Button.Primary.Blue["Save"].ToHtml();
        var amber = Ui.Button.Primary.Amber["Save"].ToHtml();

        Assert.Contains("[--color-old-accent:var(--color-blue-500)] [--color-old-accent-foreground:var(--color-white)]", blue, StringComparison.Ordinal);
        Assert.Contains("[--color-old-accent:var(--color-amber-400)] [--color-old-accent-foreground:var(--color-amber-950)]", amber, StringComparison.Ordinal);
        Assert.DoesNotContain("--ui-hue-", blue, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gray_changes_a_primary_button_and_no_other()
    {
        var primary = Ui.Button.Primary.Slate["Save"].ToHtml();
        var outline = Ui.Button.Slate["Save"].ToHtml();

        Assert.Contains("[--color-old-accent:var(--color-slate-800)]", primary, StringComparison.Ordinal);
        Assert.Equal(Ui.Button["Save"].ToHtml(), outline);
    }

    [Fact]
    public void Danger_is_red_whatever_colour_it_is_given() =>
        Assert.Equal(Ui.Button.Danger["Delete"].ToHtml(), Ui.Button.Danger.Blue["Delete"].ToHtml());

    [Fact]
    public void An_icon_sits_before_the_label_which_is_wrapped_and_the_button_pads_less_on_its_side()
    {
        var html = Ui.Button.Icon(Ui.IconName.ArrowDownTray)["Export"].ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:ps-3 [:where(&amp;)]:pe-4", html, StringComparison.Ordinal);
        Assert.Matches("<svg class=\"shrink-0 [^\"]*size-4\"[^>]*viewBox=\"0 0 16 16\"", html);
        Assert.EndsWith("</svg><span>Export</span></button>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_trailing_icon_sits_after_the_label()
    {
        var html = Ui.Button.IconTrailing(Ui.IconName.ChevronDown)["Open"].ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:ps-4 [:where(&amp;)]:pe-3", html, StringComparison.Ordinal);
        Assert.Contains("<span>Open</span><svg", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Trailing_content_stands_where_the_trailing_icon_would_with_nothing_around_it()
    {
        var button = Ui.Button.IconTrailing(Ui.Badge.Sm["3"])["Categories"];

        var html = button.ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:ps-4 [:where(&amp;)]:pe-3", html, StringComparison.Ordinal);
        Assert.Matches("<span>Categories</span><div class=\"[^\"]*\" data-ui-badge", html);
        Assert.EndsWith(">3</div></button>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_trailing_step_handed_no_content_leaves_the_button_plain()
    {
        Rask.Core.Component? nothing = null;

        var html = Ui.Button.IconTrailing(nothing!)["Open"].ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:px-4", html, StringComparison.Ordinal);
        Assert.EndsWith(">Open</button>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_icon_on_each_side_pads_both_sides_alike() =>
        Assert.Contains(
            "h-10 [:where(&amp;)]:px-3",
            Ui.Button.Icon(Ui.IconName.Funnel).IconTrailing(Ui.IconName.ChevronDown)["Filter"].ToHtml(),
            StringComparison.Ordinal);

    [Fact]
    public void An_icon_with_no_children_is_a_square_holding_the_20px_drawing()
    {
        var html = Ui.Button.Icon(Ui.IconName.XMark).ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:w-10", html, StringComparison.Ordinal);
        Assert.Matches("<svg class=\"shrink-0 [^\"]*size-5\"[^>]*viewBox=\"0 0 20 20\"", html);
        Assert.DoesNotContain("<span", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_smallest_square_holds_the_16px_drawing() =>
        Assert.Matches(
            "<svg class=\"shrink-0 [^\"]*size-4\"[^>]*viewBox=\"0 0 16 16\"",
            Ui.Button.Xs.Icon(Ui.IconName.XMark).ToHtml());

    [Fact]
    public void An_icon_variant_picks_the_drawing_and_the_button_still_sizes_it() =>
        Assert.Matches(
            "<svg class=\"shrink-0 [^\"]*size-5\"[^>]*viewBox=\"0 0 24 24\"",
            Ui.Button.Icon(Ui.IconName.Cog6Tooth).IconVariant(Ui.IconVariant.Outline).ToHtml());

    [Fact]
    public void Square_makes_a_labelled_button_square_and_false_keeps_an_icon_only_one_padded()
    {
        var square = Ui.Button.Square()["..."].ToHtml();
        var padded = Ui.Button.Icon(Ui.IconName.XMark).Square(false).ToHtml();

        Assert.Contains("h-10 [:where(&amp;)]:w-10", square, StringComparison.Ordinal);
        Assert.Contains("h-10 [:where(&amp;)]:ps-3 [:where(&amp;)]:pe-4", padded, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.Align.Start, "justify-start")]
    [InlineData(Ui.Align.Center, "justify-center")]
    [InlineData(Ui.Align.End, "justify-end")]
    public void Align_places_the_content_in_a_wide_button(Ui.Align align, string expected) =>
        Assert.Contains(expected, Ui.Button.Align(align).Class("w-full")["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void Inset_pulls_only_the_named_sides_out_by_what_the_size_pads_and_the_sides_by_the_padding_there()
    {
        var html = Ui.Button.Ghost.Sm.Inset(Ui.Inset.Top | Ui.Inset.Bottom)["Edit"].ToHtml();
        var all = Ui.Button.Ghost.Inset(Ui.Inset.All)["Edit"].ToHtml();

        Assert.Contains("[:where(&amp;)]:-mt-1.5 [:where(&amp;)]:-mb-1.5", html, StringComparison.Ordinal);
        Assert.DoesNotContain("-ms-", html, StringComparison.Ordinal);
        Assert.Contains("[:where(&amp;)]:-mt-2.5 [:where(&amp;)]:-mb-2.5 [:where(&amp;)]:-ms-4 [:where(&amp;)]:-me-4", all, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_with_nothing_to_wait_on_carries_no_spinner() =>
        Assert.DoesNotContain("data-ui-loading-indicator", Ui.Button["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_button_with_a_click_handler_carries_the_spinner_the_runtime_will_show()
    {
        var html = Ui.Button.OnClick(() => { })["Save"].ToHtml();

        Assert.Contains("<div class=\"absolute inset-0 flex items-center justify-center opacity-0 ", html, StringComparison.Ordinal);
        Assert.Contains("data-ui-loading-indicator><svg class=\"shrink-0 [:where(&amp;)]:size-4 animate-spin\"", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"transition-opacity [[data-loading]&gt;&amp;]:opacity-0\">Save</span>", html, StringComparison.Ordinal);
        Assert.DoesNotMatch(" data-loading[ >]", html);
    }

    [Fact]
    public void A_submit_button_carries_the_spinner_too() =>
        Assert.Contains(
            "data-ui-loading-indicator",
            Ui.Button.Type(Ui.ButtonType.Submit)["Save"].ToHtml(),
            StringComparison.Ordinal);

    [Fact]
    public void Loading_true_marks_it_from_the_render_with_the_one_attribute_and_no_aria()
    {
        var html = Ui.Button.Id("save").Data("testid", "save").AriaLabel("Save").Loading(true)["Save"].ToHtml();

        Assert.StartsWith("<button id=\"save\" class=\"", html, StringComparison.Ordinal);
        Assert.Contains(
            "\" data-ui-button data-ui-group-target data-ui-loading data-loading data-testid=\"save\" aria-label=\"Save\" type=\"button\"><div ",
            html,
            StringComparison.Ordinal);
        Assert.DoesNotContain("aria-busy", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Loading_false_opts_out_of_the_runtimes_mark_and_keeps_the_markup_loading_true_has()
    {
        var off = Ui.Button.Loading(false)["+"].ToHtml();
        var on = Ui.Button.Loading(true)["+"].ToHtml();

        Assert.Contains("data-rask-loading=\"off\"", off, StringComparison.Ordinal);
        Assert.DoesNotMatch(" data-loading[ >]", off);
        Assert.Equal(Regex.Replace(on, "<button[^>]*>", ""), Regex.Replace(off, "<button[^>]*>", ""));
    }

    [Fact]
    public void A_link_waits_on_nothing()
    {
        var html = Ui.Button.Href("/orders").Loading(true)["Orders"].ToHtml();

        Assert.DoesNotMatch(" data-loading[ >]", html);
        Assert.DoesNotContain("aria-busy", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ui-loading-indicator", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Rendering_twice_gives_the_same_markup_and_leaves_the_call_sites_data_untouched()
    {
        var own = new Dictionary<string, string?> { ["testid"] = "save" };
        var button = Ui.Button.Data(own).Icon(Ui.IconName.Check).Loading(true)["Save"];

        var first = button.ToHtml();
        var second = button.ToHtml();

        Assert.Equal(first, second);
        Assert.Same(own, ((UiButton)button).Data);
        Assert.Single(own);
    }

    [Fact]
    public void A_button_with_a_tooltip_is_wrapped_in_the_tooltip_as_Flux_wraps_it()
    {
        var html = Ui.Button.Id("save").Class("w-28").Tooltip("Saves the draft")["Save"].ToHtml();

        var id = TooltipId(html);
        Assert.StartsWith($"<div class=\"inline-flex\" data-ui-tooltip data-rask-tooltip=\"{id}\"><button id=\"save\" class=\"", html, StringComparison.Ordinal);
        Assert.Matches($" w-28\" data-ui-button data-ui-group-target aria-describedby=\"{id}\" type=\"button\">Save</button><div id=\"{id}\" ", html);
        Assert.EndsWith(" popover=\"manual\" data-ui-tooltip-content data-rask-place=\"top center 5 0\" role=\"tooltip\" aria-hidden=\"true\">Saves the draft</div></div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tooltip_names_a_button_that_shows_only_an_icon_by_reference_not_by_a_label()
    {
        var html = Ui.Button.Icon(Ui.IconName.Cog6Tooth).Tooltip("Settings").ToHtml();

        Assert.Contains($" aria-labelledby=\"{TooltipId(html)}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-describedby", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_label_the_call_site_wrote_stays_beside_the_tooltips_reference()
    {
        var html = Ui.Button.Icon(Ui.IconName.XMark).Tooltip("Close").AriaLabel("Close the dialog").ToHtml();

        Assert.Contains("aria-label=\"Close the dialog\"", html, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(html, "aria-label="));
        Assert.Contains($"aria-labelledby=\"{TooltipId(html)}\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.TooltipPosition.Top, "[position-area:top]")]
    [InlineData(Ui.TooltipPosition.Bottom, "[position-area:bottom]")]
    [InlineData(Ui.TooltipPosition.Left, "[position-area:left]")]
    [InlineData(Ui.TooltipPosition.Right, "[position-area:right]")]
    public void The_tooltip_opens_on_the_side_it_is_given(Ui.TooltipPosition position, string expected) =>
        Assert.Contains(
            expected,
            Ui.Button.Tooltip("Settings").TooltipPosition(position)["Open"].ToHtml(),
            StringComparison.Ordinal);

    [Fact]
    public void A_tooltips_shortcut_ends_the_tooltip_and_a_buttons_own_shortcut_is_drawn_inside_the_button()
    {
        var tipped = Ui.Button.Tooltip("Save").TooltipKbd("⌘S")["Save"].ToHtml();
        var inline = Ui.Button.Kbd("esc")["Cancel"].ToHtml();

        // Measured on Flux: `kbd` alone is no tooltip, it is 12px of zinc-400 after the label — and the label
        // beside it is bare, where one beside an icon is wrapped.
        Assert.EndsWith(">Save <span class=\"ps-1 text-zinc-300\">&#x2318;S</span></div></div>", tipped, StringComparison.Ordinal);
        Assert.EndsWith(">Cancel<div class=\"text-xs text-zinc-400\">esc</div></button>", inline, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ui-tooltip", inline, StringComparison.Ordinal);
    }

    [Fact]
    public void A_buttons_parts_and_its_handler_stay_inside_the_button_when_a_tooltip_wraps_it()
    {
        var html = Ui.Button.Icon(Ui.IconName.Plus).Tooltip("Add").OnClick(() => { })["Add"].ToHtml();

        var button = html[html.IndexOf("<button", StringComparison.Ordinal)..html.IndexOf("</button>", StringComparison.Ordinal)];
        Assert.Contains("data-ui-loading-indicator", button, StringComparison.Ordinal);
        Assert.Contains("<svg", button, StringComparison.Ordinal);
        Assert.Contains(">Add</span>", button, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ui-tooltip-content", button, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_button_with_a_tooltip_keeps_its_tooltip_and_its_handler_across_renders()
    {
        var count = 0;
        var page = Rask.Testing.Rendered.Render(() => [Ui.Button.Icon(Ui.IconName.Plus).Tooltip("Add").OnClick(() => count++)[$"Added {count}"]]);
        var before = page.Html;

        await page.Click("Added 0");
        await page.Click("Added 1");

        // The label is baked into what the wrapped button renders, so it has to be rendered again; the tooltip
        // it is wired to must be the same one, or the trigger would collect an id per render.
        Assert.Equal(2, count);
        Assert.Contains(">Added 2</span>", page.Html, StringComparison.Ordinal);
        Assert.Equal(TooltipId(before), TooltipId(page.Html));
        Assert.Contains($" aria-describedby=\"{TooltipId(before)}\" ", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_inside_a_tooltip_inside_a_group_fuses_by_where_its_tooltip_stands()
    {
        var own = Ui.Button.Tooltip("Bold")["B"].ToHtml();
        var wrapped = Ui.Tooltip.Content("Bold")[Ui.Button["B"]].ToHtml();
        var small = Ui.Button.Sm.Tooltip("Bold")["B"].ToHtml();

        const string fused =
            "[[data-ui-button-group]&gt;[data-ui-tooltip]:not(:first-child)&gt;&amp;]:rounded-s-none "
            + "[[data-ui-button-group]&gt;[data-ui-tooltip]:not(:first-child)&gt;&amp;]:border-s-0 "
            + "[[data-ui-button-group]&gt;[data-ui-tooltip]:last-child&gt;&amp;]:rounded-e-";
        Assert.Contains(fused + "lg", own, StringComparison.Ordinal);
        Assert.Contains(fused + "lg", wrapped, StringComparison.Ordinal);
        Assert.Contains(fused + "md", small, StringComparison.Ordinal);
        Assert.DoesNotContain("[data-ui-tooltip]", Ui.Button["B"].ToHtml(), StringComparison.Ordinal);
        Assert.DoesNotContain("[data-ui-button-group]", Ui.Button.Ghost.Tooltip("Bold")["B"].ToHtml(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_disabled_button_is_disabled_by_attribute() =>
        Assert.Contains(" disabled>", Ui.Button.Disabled(true)["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void Call_site_classes_are_added_after_the_kits_own() =>
        Assert.Contains(" mt-2\" data-ui-button", Ui.Button.Class("mt-2")["Save"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void Every_element_step_reaches_the_button_in_the_documented_order()
    {
        var html = Ui.Button
            .Id("save")
            .Data("testid", "save")
            .Role("switch")
            .TabIndex(0)
            .AriaLabel("Save the draft")
            .Type(Ui.ButtonType.Submit)["Save"]
            .ToHtml();

        Assert.Matches(
            "^<button id=\"save\" class=\"[^\"]*\" data-ui-button data-ui-group-target data-testid=\"save\" role=\"switch\" tabindex=\"0\" "
            + "aria-label=\"Save the draft\" type=\"submit\">",
            html);
    }

    [Fact]
    public void Command_and_command_for_make_it_an_invoker()
    {
        var html = Ui.Button.Command("show-modal").CommandFor("confirm")["Delete"].ToHtml();

        Assert.Contains("command=\"show-modal\"", html, StringComparison.Ordinal);
        Assert.Contains("commandfor=\"confirm\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void With_an_href_it_is_an_anchor_that_looks_the_same()
    {
        var link = Ui.Button.Href("/docs")["Read the guide"].ToHtml();
        var button = Ui.Button["Read the guide"].ToHtml();

        Assert.StartsWith("<a class=\"", link, StringComparison.Ordinal);
        Assert.EndsWith(" data-ui-button data-ui-group-target href=\"/docs\">Read the guide</a>", link, StringComparison.Ordinal);
        Assert.Equal(Regex.Match(button, "class=\"[^\"]*\"").Value, Regex.Match(link, "class=\"[^\"]*\"").Value);
    }

    [Fact]
    public void An_anchor_href_is_sanitised_as_cores_own_anchor_sanitises_it()
    {
        var html = Ui.Button.Href("javascript:alert(1)")["Go"].ToHtml();

        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            Regex.Match(A.Href("javascript:alert(1)").ToHtml(), "href=\"[^\"]*\"").Value,
            Regex.Match(html, "href=\"[^\"]*\"").Value);
    }

    [Fact]
    public void An_anchor_is_never_disabled_never_typed_and_never_an_invoker()
    {
        var html = Ui.Button.Href("/x").Disabled(true).Type(Ui.ButtonType.Submit).Command("close")["Go"].ToHtml();

        Assert.DoesNotMatch(" disabled[ >]", html);
        Assert.DoesNotContain("type=", html, StringComparison.Ordinal);
        Assert.DoesNotContain("command", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.ButtonVariant.Outline, true)]
    [InlineData(Ui.ButtonVariant.Primary, true)]
    [InlineData(Ui.ButtonVariant.Filled, true)]
    [InlineData(Ui.ButtonVariant.Danger, true)]
    [InlineData(Ui.ButtonVariant.Ghost, false)]
    [InlineData(Ui.ButtonVariant.Subtle, false)]
    public void A_group_reaches_every_button_but_a_ghost_or_a_subtle_one_as_in_Flux(Ui.ButtonVariant variant, bool marked)
    {
        var button = Ui.Button.Variant(variant)["Save"];

        var html = button.ToHtml();

        Assert.Equal(marked, html.Contains(" data-ui-group-target", StringComparison.Ordinal));
    }

    [Fact]
    public void A_new_tab_is_the_anchors_own_target_and_nothing_is_added_to_it()
    {
        var html = Ui.Button.Href("https://example.test").Attributes(("target", "_blank"))["Docs"].ToHtml();

        Assert.Contains("target=\"_blank\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_generated_route_navigates_inside_the_app() =>
        Assert.EndsWith(
            " href=\"/orders\" data-rask-nav>Orders</a>",
            Ui.Button.Href(new RouteUrl("/orders", null, typeof(UiButtonTests)))["Orders"].ToHtml(),
            StringComparison.Ordinal);

    [Fact]
    public void A_string_stays_an_ordinary_link_even_to_an_in_app_path() =>
        Assert.DoesNotContain("data-rask-nav", Ui.Button.Href("/orders")["Orders"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_null_string_destination_leaves_it_a_button() =>
        Assert.Equal(Ui.Button["Save"].ToHtml(), Ui.Button.Href((string)null!)["Save"].ToHtml());

    [Fact]
    public void As_a_div_it_keeps_the_look_and_drops_what_only_a_button_has()
    {
        var html = Ui.Button.As(Ui.ButtonAs.Div).Disabled(true).OnClick(() => { })["Drop a file"].ToHtml();

        Assert.StartsWith("<div class=\"relative [:where(&amp;)]:inline-flex ", html, StringComparison.Ordinal);
        Assert.EndsWith(" data-ui-button data-ui-group-target>Drop a file</div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void As_an_anchor_without_an_href_it_is_an_anchor_with_none() =>
        Assert.EndsWith(" data-ui-button data-ui-group-target>Top</a>", Ui.Button.As(Ui.ButtonAs.A)["Top"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_group_is_a_flex_row_its_buttons_fuse_inside()
    {
        var html = Ui.ButtonGroup[Ui.Button["Oldest"], Ui.Button["Newest"]].ToHtml();

        Assert.StartsWith("<div class=\"[:where(&amp;)]:flex\" data-ui-button-group><button ", html, StringComparison.Ordinal);
        Assert.Contains("in-data-ui-button-group:not-first:border-s-0", html, StringComparison.Ordinal);
        Assert.Contains("in-data-ui-button-group:first:rounded-s-lg", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ghost_button_has_no_surface_to_fuse_so_a_group_leaves_it_alone() =>
        Assert.DoesNotContain("in-data-ui-button-group", Ui.Button.Ghost["More"].ToHtml(), StringComparison.Ordinal);

    [Fact]
    public void A_group_keeps_the_call_sites_classes_and_data() =>
        Assert.StartsWith(
            "<div class=\"[:where(&amp;)]:flex w-full\" data-ui-button-group data-testid=\"sort\">",
            Ui.ButtonGroup.Class("w-full").Data("testid", "sort")[Ui.Button["Top"]].ToHtml(),
            StringComparison.Ordinal);

    [Fact]
    public void Every_class_a_button_can_write_is_in_the_shipped_stylesheet()
    {
        var buttons = new List<string>();
        foreach (var variant in Enum.GetValues<Ui.ButtonVariant>())
        {
            foreach (var size in Enum.GetValues<Ui.ButtonSize>())
            {
                buttons.Add(Ui.Button.Variant(variant).Size(size).Inset(Ui.Inset.All).Loading(true).Tooltip("t").Kbd("k")["x"].ToHtml());
                buttons.Add(Ui.Button.Variant(variant).Size(size).Icon(Ui.IconName.Check).IconTrailing(Ui.IconName.Check)["x"].ToHtml());
                buttons.Add(Ui.Button.Variant(variant).Size(size).Icon(Ui.IconName.Check).ToHtml());
                buttons.Add(Ui.Button.Variant(variant).Size(size).IconTrailing(Ui.IconName.Check)["x"].ToHtml());
            }

            buttons.AddRange(Enum.GetValues<Ui.Color>().Select(color => Ui.Button.Variant(variant).Color(color)["x"].ToHtml()));
        }

        var written = buttons
            .SelectMany(html => Regex.Matches(html, "class=\"([^\"]*)\"").Select(match => match.Groups[1].Value))
            .SelectMany(classes => System.Net.WebUtility.HtmlDecode(classes).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.All(written, name => Assert.Contains("." + CssEscaped(name), UiStylesheet.Css, StringComparison.Ordinal));
    }

    private static string TooltipId(string html) => Regex.Match(html, "<div id=\"(ui-tooltip-\\d+)\"").Groups[1].Value;

    // A class name as a stylesheet spells it: everything but letters, digits, `-` and `_` behind a backslash.
    private static string CssEscaped(string name) =>
        Regex.Replace(name, "[^A-Za-z0-9_-]", match => "\\" + match.Value);
}
