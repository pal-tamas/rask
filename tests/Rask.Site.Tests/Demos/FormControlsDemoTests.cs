using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

// The /form-controls showcase page demonstrates every control in both shapes — controlled (Value +
// OnChange) and bound (two-way Bind). These tests drive the live change/input/click handlers directly and
// assert the derived readout updates, proving the consumer re-renders for every (control × mode). The
// controlled cases are the regression guard for the controlled-OnChange dirty-mark fix; the bound cases
// pin two-way parity. The full browser walk is covered in SharedSmokeTests.
public sealed partial class FormControlsDemoTests : ComponentTest
{
    // ---- Select ----

    [Fact]
    public async Task A_controlled_Select_updates_the_readout_on_change()
    {
        var page = Rendered.Render(() => FormControlsSelectDemo, TestServices.Default());
        var html = page.Render();
        Assert.Contains("Picked: <strong>Rask</strong>", html);

        await page.On("div.col-span-12 > div.min-w-0 [popovertarget]").Click();
        await page.On("div.col-span-12 > div.min-w-0 [data-ui-option]:has-text(\"Blazor\")").Click();

        Assert.Contains("Picked: <strong>Blazor</strong>", page.Render());
    }

    [Fact]
    public async Task A_bound_Select_updates_the_readout_on_change()
    {
        var page = Rendered.Render(() => FormControlsSelectDemo, TestServices.Default());
        page.Render();

        await page.On("form [popovertarget]").Click();
        await page.On("form [data-ui-option]:has-text(\"htmx\")").Click();

        var html2 = page.Render();
        Assert.Contains("fc-select-bound-out", html2);
        Assert.Contains("Picked: <strong>htmx</strong>", html2);
    }

    // ---- Input (text) ----

    [Fact]
    public async Task A_controlled_Input_updates_the_readout_on_change()
    {
        var page = Rendered.Render(() => FormControlsInputDemo, TestServices.Default());
        var html = page.Render();
        Assert.Contains("Echo: <strong>(empty)</strong>", html);

        var id = HandlerIn(html, "id=\"fc-input-controlled\"", "data-rask-on-change");
        await page.Invoke(id, Value("hello"));

        Assert.Contains("Echo: <strong>hello</strong>", page.Render());
    }

    [Fact]
    public async Task A_bound_Input_updates_the_readout_on_input()
    {
        var page = Rendered.Render(() => FormControlsInputDemo, TestServices.Default());
        var html = page.Render();

        // A bound text Input streams via data-rask-on-input (per keystroke); the change handler only touches.
        var id = HandlerIn(html, "id=\"fc-input-bound\"", "data-rask-on-input");
        await page.Invoke(id, Value("world"));

        Assert.Contains("Echo: <strong>world</strong>", page.Render());
    }

    // ---- Textarea ----

    [Fact]
    public async Task A_controlled_Textarea_updates_the_readout_on_change()
    {
        var page = Rendered.Render(() => FormControlsTextareaDemo, TestServices.Default());
        var html = page.Render();
        Assert.Contains("Length: <strong>0</strong>", html);

        var id = HandlerIn(html, "id=\"fc-textarea-controlled\"", "data-rask-on-change");
        await page.Invoke(id, Value("abcd"));

        Assert.Contains("Length: <strong>4</strong>", page.Render());
    }

    [Fact]
    public async Task A_bound_Textarea_updates_the_readout_on_input()
    {
        var page = Rendered.Render(() => FormControlsTextareaDemo, TestServices.Default());
        var html = page.Render();

        var id = HandlerIn(html, "id=\"fc-textarea-bound\"", "data-rask-on-input");
        await page.Invoke(id, Value("abc"));

        var html2 = page.Render();
        Assert.Contains("fc-textarea-bound-out", html2);
        Assert.Contains("Length: <strong>3</strong>", html2);
    }

    // ---- BsRadioGroup ----



    // ---- BsCheckboxGroup ----



    // ---- BsMultiSelect ----



    // ---- Submit-state children ----

    // The demo's children are a FUNCTION of the submit state. This pins the not-submitting half — the
    // shape the page is in whenever a submit is not running, which is what a reader of the guide sees.
    // The flag flipping mid-submit is unit-tested at the source in Rask.Core.Tests' FormTests; this
    // harness cannot drive a form's async submit bridge (the stock fixed-children form does not route
    // through it here either), so the round trip is covered by the browser journey instead.
    [Fact]
    public void The_submit_state_children_render_the_idle_shape_while_no_submit_is_running()
    {
        var page = Rendered.Render(() => FormSubmitStateDemo, TestServices.Default());

        var html = page.Render();

        // The label is the button's children, in the span a button that can wait wraps them in. The
        // contract is unchanged: the idle button says "Sign up" and the submit is still a
        // submit, which is the part that would break silently (a submit button rendered type="button"
        // does nothing at all, on a form that looks finished).
        Assert.Contains(">Sign up</span></button>", html, StringComparison.Ordinal);
        Assert.Contains("type=\"submit\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Saving…", html, StringComparison.Ordinal);
        Assert.Contains("Saved: <strong>(nothing yet)</strong>", html, StringComparison.Ordinal);
    }

    // ---- helpers ----

    private static string Value(string v) => $"{{\"value\":\"{v}\"}}";

    // Returns the value of `attr` on the (skip-th) element tag that also contains `anchor`. Splitting on
    // '<' yields one element's attribute text per piece, so a match is scoped to a single tag.
    private static string HandlerIn(string html, string anchor, string attr, int skip = 0)
    {
        var marker = attr + "=\"";
        foreach (var tag in html.Split('<'))
        {
            if (!tag.Contains(anchor, StringComparison.Ordinal) ||
                !tag.Contains(marker, StringComparison.Ordinal))
            {
                continue;
            }

            if (skip-- > 0)
            {
                continue;
            }

            var s = tag.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            var e = tag.IndexOf('"', s);
            return tag.Substring(s, e - s);
        }

        throw new InvalidOperationException($"No '{attr}' handler on a tag containing '{anchor}'.");
    }

    // All data-rask-on-click ids on element tags carrying the given CSS class, in document order.
    private static List<string> ClickIds(string html, string cssClass)
    {
        var ids = new List<string>();
        const string marker = "data-rask-on-click=\"";
        foreach (var tag in html.Split('<'))
        {
            if (!tag.Contains(cssClass, StringComparison.Ordinal) ||
                !tag.Contains(marker, StringComparison.Ordinal))
            {
                continue;
            }

            var s = tag.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            var e = tag.IndexOf('"', s);
            ids.Add(tag.Substring(s, e - s));
        }

        return ids;
    }
}
