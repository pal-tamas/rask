using Rask.Core.Forms;
using Rask.Values;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     Every control in the kit's Data input category is an <c>IFormControl&lt;T&gt;</c>, so every one
///     of them binds.
/// </summary>
/// <remarks>
///     The assertion that matters in each case is that the MODEL, not a separate <c>Value</c>, is what
///     the markup draws — a bound control with a second source of truth is the bug this shape exists to
///     make impossible.
/// </remarks>
public partial class UiFormBindingTests
{
    private static readonly DateOnly March = new(2026, 3, 1);

    [Fact]
    public void A_bound_input_draws_the_model()
    {
        var model = new Profile { Email = "ada@example.com" };

        Assert.Contains("value=\"ada@example.com\"",
            Ui.Input.Bind(() => model.Email).Label("Email").ToHtml());
    }

    [Fact]
    public void A_bound_input_names_the_field_so_a_plain_form_posts_it()
    {
        // The framework derives it from the expression: a bound control needs no Name of its own.
        var model = new Profile();

        Assert.Contains("name=\"Email\"", Ui.Input.Bind(() => model.Email).Label("Email").ToHtml());
    }

    [Fact]
    public void A_bound_input_of_a_non_string_picks_its_own_input_type()
    {
        // T comes off the expression, and the type attribute comes off T — which is the whole point of
        // making these generic rather than string-only.
        var model = new Profile { Age = 36 };
        var html = Ui.Input.Bind(() => model.Age).Label("Age").ToHtml();

        Assert.Contains("type=\"number\"", html);
        Assert.Contains("value=\"36\"", html);
    }

    [Fact]
    public void A_bound_textarea_draws_the_model()
    {
        var model = new Profile { Notes = "Anything else" };

        Assert.Contains("Anything else", Ui.Textarea.Bind(() => model.Notes).Label("Notes").ToHtml());
    }

    [Fact]
    public void A_bound_select_marks_the_models_option_as_the_chosen_one()
    {
        var model = new Profile { Country = "gb" };
        var html = Ui.Select.Bind(() => model.Country).Label("Country")[
            Ui.SelectOption.Value("hu")["Hungary"],
            Ui.SelectOption.Value("gb")["United Kingdom"]
        ].ToHtml();

        Assert.Contains("selected value=\"gb\"", html, StringComparison.Ordinal);
    }

    private sealed class Seat
    {
        public Country? Country { get; set; }
    }

    [Fact]
    public async Task A_select_bound_to_a_country_shows_its_name_and_writes_the_one_picked()
    {
        var seat = new Seat { Country = Country.AT };
        var page = Rask.Testing.Rendered.Render(() => Ui.Select.Bind(() => seat.Country).Label("Country")[
            Ui.SelectOption.Value(Country.AT)["Austria"], Ui.SelectOption.Value(Country.DE)["Germany"]]);

        var shown = page.On("option[selected]").Element.Attribute("value");
        await page.On("select").Change("DE");

        Assert.Equal("AT", shown);
        Assert.Equal(Country.DE, seat.Country);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_bound_checkbox_takes_its_checked_state_from_the_model(bool agreed)
    {
        var model = new Profile { Agreed = agreed };
        var html = Ui.Checkbox.Bind(() => model.Agreed).Label("I agree").ToHtml();

        Assert.Equal(agreed, html.Contains(" checked", StringComparison.Ordinal));
    }

    [Fact]
    public void A_bound_switch_takes_its_checked_state_from_the_model() =>
        Assert.Contains(" checked", Switch(alerts: true));

    [Fact]
    public void A_bound_switch_that_is_off_writes_no_checked_attribute() =>
        Assert.DoesNotContain(" checked", Switch(alerts: false));

    [Fact]
    public void A_bound_slider_draws_the_model()
    {
        var model = new Profile { Volume = 40 };

        Assert.Contains("value=\"40\"", Ui.Slider.Bind(() => model.Volume).ToHtml());
    }

    [Fact]
    public void A_bound_otp_draws_the_model()
    {
        var model = new Profile { Code = "1234" };

        var html = Ui.Otp.Bind(() => model.Code).Length(6).Label("Verification code").ToHtml();

        // The code is the one hidden field's; the runtime shares it out over the cells, which carry no value.
        Assert.Contains("type=\"hidden\"", html, StringComparison.Ordinal);
        Assert.Equal(1, Occurrences(html, "value=\"1234\""));
        Assert.Equal(1, Occurrences(html, " value="));
    }

    [Fact]
    public void A_bound_calendar_marks_the_models_day()
    {
        var model = new Profile { Delivery = new DateOnly(2026, 3, 14) };
        var html = Ui.Calendar.Bind(() => model.Delivery).OpenTo(March).ToHtml();

        Assert.Contains("aria-selected=\"true\"", html);
        Assert.Equal(1, Occurrences(html, "aria-selected=\"true\""));
    }

    [Fact]
    public void An_unset_bound_calendar_still_shows_a_month_a_reader_recognises()
    {
        // default(DateOnly) is 1 January year 1. Letting it choose the view would open the grid on a
        // month nobody meant to look at, so an unset value falls back to today.
        var model = new Profile();
        var html = Ui.Calendar.Bind(() => model.Delivery).ToHtml();

        Assert.Contains(
            DateOnly.FromDateTime(DateTime.Today).ToString("Y",
                System.Globalization.CultureInfo.CurrentCulture),
            html);
        Assert.DoesNotContain("aria-selected=\"true\"", html);
    }

    // Of<T>() exists on these because a form control's openings are its MODE pins, so its required
    // steps never get to pin the type. Without it a controlled field with no starting value would have
    // to invent one to compile.
    [Fact]
    public void A_field_with_no_value_yet_opens_on_its_type_alone()
    {
        var html = Ui.Input.Of<string>().Placeholder("Ghost").ToHtml();

        Assert.Contains("placeholder=\"Ghost\"", html);
        Assert.DoesNotContain("value=", html);
    }

    [Fact]
    public async Task Of_opens_controlled_mode_so_the_parent_still_owns_the_value()
    {
        var seen = "";
        var control = Ui.Input.Of<string>().Label("Search").OnChange(v => seen = v);

        Assert.Null(control.Bind);

        await control.OnChange.Invoke("typed");

        Assert.Equal("typed", seen);
    }

    [Fact]
    public void Resolve_reads_the_model_when_bound_and_the_property_when_not()
    {
        var model = new Profile { Code = "docs" };
        var bound = new UiOtp { Bind = () => model.Code };
        var controlled = new UiOtp { Value = "bug" };

        Assert.Equal("docs", FormCommit.Resolve<string>(bound).Current);
        Assert.Equal("bug", FormCommit.Resolve<string>(controlled).Current);
    }

    [Fact]
    public async Task CommitAsync_writes_the_model_back_and_then_runs_AfterBind()
    {
        var model = new Profile { Code = "bug" };
        var after = "";
        var control = new UiOtp
        {
            Bind = () => model.Code,
            AfterBind = new Rask.Core.Callback<string>(v => after = v),
        };

        var (acc, ctx, _) = FormCommit.Resolve<string>(control);
        await FormCommit.CommitAsync(control, acc, ctx, "docs");

        Assert.Equal("docs", model.Code);
        Assert.Equal("docs", after);
    }

    [Fact]
    public async Task CommitAsync_reports_to_the_parent_when_the_control_is_controlled()
    {
        var seen = "";
        var control = new UiOtp { Value = "bug", OnChange = new Rask.Core.Callback<string>(v => seen = v) };

        var (acc, ctx, _) = FormCommit.Resolve<string>(control);
        await FormCommit.CommitAsync(control, acc, ctx, "docs");

        // Controlled means the parent owns it: nothing here writes Value, it only reports.
        Assert.Equal("docs", seen);
        Assert.Equal("bug", control.Value);
    }

    private static string Switch(bool alerts)
    {
        var model = new Profile { Alerts = alerts };

        return Ui.Switch.Bind(() => model.Alerts).Label("Email alerts").ToHtml();
    }

    private static int Occurrences(string haystack, string needle)
    {
        var count = 0;
        var at = 0;
        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }

    private sealed class Profile
    {
        public string Email { get; set; } = "";

        public int Age { get; set; }

        public string Notes { get; set; } = "";

        public string Country { get; set; } = "";

        public string Code { get; set; } = "";

        public bool Agreed { get; set; }

        public bool Alerts { get; set; }

        public bool Express { get; set; }

        public double Volume { get; set; }

        public DateOnly Delivery { get; set; }
    }
}
