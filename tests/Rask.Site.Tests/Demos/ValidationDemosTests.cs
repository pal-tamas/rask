using Rask.Core.Forms;
using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;
using Rask.Values;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

public sealed partial class ValidationDemosTests : ComponentTest
{
    // --- Render smoke: every demo renders the expected field/button identifiers ---

    [Fact]
    public void ValidationFieldsDemo_renders_all_its_inputs()
    {
        var html = new LiveHost(() => ValidationFieldsDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v1-name", html);
        Assert.Contains("v1-email", html);
        Assert.Contains("v1-age", html);
        Assert.Contains("v1-plan", html);
        Assert.Contains(">Register<", html);
    }

    [Fact]
    public void ValidationSummaryDemo_renders_the_form_buttons_with_no_summary_by_default()
    {
        var html = new LiveHost(() => ValidationSummaryDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v2-name", html);
        // Summary alert is only emitted after a failed submit.
        Assert.DoesNotContain("Please fix", html);
    }

    [Fact]
    public void InlineValidateDemo_renders_the_email_password_and_confirm_form_fields()
    {
        var html = new LiveHost(() => InlineValidateDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v4-email", html);
        Assert.Contains("v4-password", html);
        Assert.Contains("v4-confirm", html);
    }

    [Fact]
    public void ValueObjectValidateDemo_leaves_a_long_name_to_the_value_objects_message()
    {
        var html = new LiveHost(() => ValueObjectValidateDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v-vo-name", html);
        Assert.DoesNotContain("maxlength", html);
    }

    [Fact]
    public void BindTimingDemo_shows_a_field_that_waits_beside_a_live_one_and_one_bound_on_blur()
    {
        var html = new LiveHost(() => BindTimingDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Matches("<input[^>]*id=\"bt-traveller\"[^>]*data-rask-bind-on=\"action\"", html);
        Assert.Matches("<input[^>]*id=\"bt-name\"[^>]*data-rask-debounce=\"150\"", html);
        Assert.Matches("<textarea[^>]*id=\"bt-notes\"[^>]*data-rask-bind-on=\"blur\"", html);
    }

    [Fact]
    public async Task BindTimingDemo_says_what_its_whole_number_field_could_not_read_and_does_not_save()
    {
        var page = Rask.Testing.Rendered.Render(() => BindTimingDemo);

        await page.On("#bt-travellers").Change("1.5");
        await page.On("form").Submit();

        Assert.Equal("Enter a whole number.", page.TextOf("#bt-travellers-error"));
        Assert.Matches("<input[^>]*id=\"bt-travellers\"[^>]*type=\"number\"", page.Html);
        Assert.DoesNotContain("Saved:", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void BindTimingDemo_shows_a_list_that_waits_beside_a_switch_that_writes_as_it_is_flipped()
    {
        var html = new LiveHost(() => BindTimingDemo, TestServices.Default()).RenderAsLiveRoot();

        var flip = System.Text.RegularExpressions.Regex.Match(html, "<input[^>]*id=\"bt-insured\"[^>]*>").Value;

        Assert.Matches("<button[^>]*id=\"bt-cabin\"[^>]*data-ui-select-button", html);
        Assert.Contains("data-rask-on-change", flip, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-bind-on", flip, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "This field is required.")]
    [InlineData("9 lives", "A name starts with a letter.")]
    public void DestinationName_rejects_a_name_with_the_reason(string name, string reason)
    {
        var messages = DestinationName.Check(name);

        Assert.Equal([reason], messages);
    }

    [Fact]
    public void DestinationName_accepts_a_name_that_starts_with_a_letter()
    {
        var name = DestinationName.Create("  Lisbon ");

        Assert.Equal("Lisbon", name.Value);
    }

    [Fact]
    public void NestedAsyncWithLiveTotalsDemo_renders_the_item_rows_and_the_totals_block()
    {
        var html = new LiveHost(() => NestedAsyncWithLiveTotalsDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v-nlive-name", html);
        Assert.Contains("v-nlive-postal", html);
        Assert.Contains("v-nlive-item0-name", html);
        Assert.Contains("v-nlive-item1-name", html);
        Assert.Contains("v-nlive-promo", html);
        Assert.Contains("v-nlive-totals", html);
        // Initial subtotal = 1*9.99 + 2*14.99 = 39.97. Tax 8% on 39.97 = 3.20 (rounded). Total 43.17.
        Assert.Contains("$39.97", html);
        Assert.Contains("$3.20", html);
        Assert.Contains("$43.17", html);
    }

    [Fact]
    public void InlineAsyncValidateDemo_renders_the_promo_input()
    {
        var html = new LiveHost(() => InlineAsyncValidateDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v10-code", html);
        Assert.Contains(">Redeem<", html);
    }

    [Fact]
    public void AsyncValidationDemo_renders_the_username_input()
    {
        var html = new LiveHost(() => AsyncValidationDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v3-username", html);
    }

    [Fact]
    public void CrossFieldSummaryDemo_renders_the_depart_and_return_inputs_and_the_book_button()
    {
        var html = new LiveHost(() => CrossFieldSummaryDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v5-depart", html);
        Assert.Contains("v5-return", html);
        Assert.Contains(">Book<", html);
    }

    [Fact]
    public void ModelRulesDemo_renders_the_booking_fields()
    {
        var html = new LiveHost(() => ModelRulesDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v11-name", html);
        Assert.Contains("v11-departure", html);
        Assert.Contains("v11-arrival", html);
    }

    [Fact]
    public void ProgrammaticValidateDemo_renders_the_validate_now_and_submit_buttons()
    {
        var html = new LiveHost(() => ProgrammaticValidateDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v6-title", html);
        Assert.Contains("v6-validate-now", html);
        Assert.Contains("v6-submit", html);
    }

    [Fact]
    public void FirstErrorWinsDemo_renders_the_license_input()
    {
        var html = new LiveHost(() => FirstErrorWinsDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("v8-code", html);
    }

    // --- Models ---

    [Fact]
    public void A_default_TripModel_is_the_edge_case_where_return_equals_depart()
    {
        // The default model values are intentionally equal — used to demonstrate the
        // form-level inline Validate rule firing on submit.
        var m = new TripModel();

        Assert.Equal(m.Depart, m.Return);
    }

    // --- The models' own rules (IRules) ---

    [Fact]
    public async Task An_empty_RegistrationModel_names_its_name_email_age_and_plan()
    {
        var model = new RegistrationModel();

        var problems = await Problems.Of(model);

        Assert.Equal(["Name", "Email", "Age", "Plan"], problems.Select(static p => p.Field));
    }

    [Fact]
    public async Task A_RegistrationModel_with_valid_values_has_no_problems()
    {
        var model = new RegistrationModel { Name = "Pat", Email = "a@b.co", Age = 30, Plan = "pro" };

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("P", "Name must be 2–40 characters.")]
    [InlineData("Pat", null)]
    public async Task A_RegistrationModel_name_is_held_to_its_length(string name, string? said)
    {
        var model = new RegistrationModel { Name = name, Email = "a@b.co", Age = 30, Plan = "pro" };

        var problems = await Problems.Of(model);

        string[] expected = said is null ? [] : [said];
        Assert.Equal(expected, problems.Select(static p => p.Message));
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("@b.co")]
    [InlineData("a@")]
    [InlineData("a@b@c")]
    public async Task A_RegistrationModel_with_an_address_that_is_not_one_says_so_under_email(string email)
    {
        var model = new RegistrationModel { Name = "Pat", Email = email, Age = 30, Plan = "pro" };

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Email", "Enter a valid email address.")], problems);
    }

    [Theory]
    [InlineData(12, true)]
    [InlineData(13, false)]
    [InlineData(120, false)]
    [InlineData(121, true)]
    public async Task A_RegistrationModel_age_is_held_between_13_and_120(int age, bool refused)
    {
        var model = new RegistrationModel { Name = "Pat", Email = "a@b.co", Age = age, Plan = "pro" };

        var problems = await Problems.Of(model);

        Assert.Equal(refused, problems.Any(static p => p.Field == "Age"));
    }

    [Theory]
    [InlineData("", "Username is required.")]
    [InlineData("ab", "Username must be 3–20 characters.")]
    [InlineData("abcdefghijklmnopqrstu", "Username must be 3–20 characters.")]
    public async Task A_SignupModel_says_what_is_wrong_with_its_username(string username, string said)
    {
        var model = new SignupModel { Username = username };

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Username", said)], problems);
    }

    [Fact]
    public async Task A_SignupModel_with_a_fitting_username_has_no_problems()
    {
        var model = new SignupModel { Username = "pat" };

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    [Fact]
    public async Task A_TaskModel_with_an_empty_title_says_it_is_required()
    {
        var model = new TaskModel { Title = " " };

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Title", "Title is required.")], problems);
    }

    [Fact]
    public async Task A_LicenseModel_code_in_a_bad_format_is_refused_but_an_empty_one_is_left_to_the_field()
    {
        var empty = new LicenseModel { Code = "" };
        var lower = new LicenseModel { Code = "abc-123" };

        var none = await Problems.Of(empty);
        var refused = await Problems.Of(lower);

        Assert.Empty(none);
        Assert.Equal([new Problem("Code", "Use the ABC-123 format.")], refused);
    }

    [Fact]
    public async Task A_LicenseModel_with_a_valid_code_has_no_problems()
    {
        var model = new LicenseModel { Code = "RAS-001" };

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    [Fact]
    public async Task A_BookingModel_with_a_past_departure_names_the_departure()
    {
        var m = new BookingModel { Name = "X", Departure = new DateOnly(2020, 1, 1), Arrival = new DateOnly(2020, 1, 5) };

        var problems = await Problems.Of(m);

        Assert.Equal([new Problem("Departure", "Departure cannot be in the past.")], problems);
    }

    [Fact]
    public async Task A_BookingModel_arriving_on_or_before_departure_is_refused_as_a_whole()
    {
        var m = new BookingModel { Name = "X", Departure = new DateOnly(2026, 8, 1), Arrival = new DateOnly(2026, 8, 1) };

        var problems = await Problems.Of(m);

        Assert.Equal([Problem.Whole("Arrival must be after departure.")], problems);
    }

    [Fact]
    public async Task An_empty_BookingModel_name_is_said_with_every_other_problem_at_once()
    {
        var m = new BookingModel { Name = "", Departure = new DateOnly(2020, 1, 1), Arrival = new DateOnly(2020, 1, 1) };

        var problems = await Problems.Of(m);

        Assert.Equal(["Name", "Departure", null], problems.Select(static p => p.Field));
    }

    [Fact]
    public async Task ModelRulesDemo_refuses_an_empty_name_under_its_field_and_books_nothing()
    {
        var page = Rask.Testing.Rendered.Render(() => ModelRulesDemo);

        await page.On("form").Submit();

        Assert.Contains("Name is required.", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Booked:", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ModelRulesDemo_books_a_named_trip_that_arrives_after_it_departs()
    {
        var page = Rask.Testing.Rendered.Render(() => ModelRulesDemo);

        await page.On("#v11-name").Change("Ada");
        await page.On("form").Submit();

        Assert.Contains("Booked: Ada 2026-07-01", page.Html, StringComparison.Ordinal);
    }

    // --- IAsyncFieldValidator tests ---

    [Fact]
    public async Task UniqueUsernameValidator_adds_a_message_for_a_taken_name()
    {
        var v = new UniqueUsernameValidator();
        var model = new SignupModel { Username = "admin" };
        var ctx = new EditContext(model);

        await v.Validate(ctx, CancellationToken.None);

        var messages = ctx.GetValidationMessages(new FieldIdentifier(model, "Username")).ToList();
        Assert.Contains(messages, m => m.Contains("already taken"));
    }

    [Fact]
    public async Task UniqueUsernameValidator_adds_no_message_for_an_available_name()
    {
        var v = new UniqueUsernameValidator();
        var model = new SignupModel { Username = "pat" };
        var ctx = new EditContext(model);

        await v.Validate(ctx, CancellationToken.None);

        var messages = ctx.GetValidationMessages(new FieldIdentifier(model, "Username")).ToList();
        Assert.Empty(messages);
    }

    [Fact]
    public async Task UniqueUsernameValidator_short_circuits_an_empty_name()
    {
        var v = new UniqueUsernameValidator();
        var model = new SignupModel { Username = "" };
        var ctx = new EditContext(model);

        var validation = v.Validate(ctx, CancellationToken.None);

        // Completed on return means the 400 ms delay was never awaited — see the SlowTitleValidator twin below.
        Assert.True(validation.IsCompletedSuccessfully, "empty input should short-circuit before the 400ms delay");
        await validation;
    }

    [Fact]
    public async Task UniqueUsernameValidator_throws_InvalidOperationException_on_the_explode_keyword()
    {
        var v = new UniqueUsernameValidator();
        var ctx = new EditContext(new SignupModel { Username = "explode" });

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await v.Validate(ctx, CancellationToken.None));
    }

    [Fact]
    public async Task SlowTitleValidator_adds_a_message_for_a_duplicate_title()
    {
        var v = new SlowTitleValidator();
        var model = new TaskModel { Title = "duplicate" };
        var ctx = new EditContext(model);

        await v.Validate(ctx, CancellationToken.None);

        var messages = ctx.GetValidationMessages(new FieldIdentifier(model, "Title")).ToList();
        Assert.Contains(messages, m => m.Contains("already used"));
    }

    [Fact]
    public async Task SlowTitleValidator_short_circuits_an_empty_title()
    {
        var v = new SlowTitleValidator();
        var ctx = new EditContext(new TaskModel { Title = "" });

        var validation = v.Validate(ctx, CancellationToken.None);

        // Completed on return means the 600 ms delay was never awaited — the short circuit itself, with no
        // wall-clock bound to miss on a loaded machine (the < 200 ms this used to assert did).
        Assert.True(validation.IsCompletedSuccessfully);
        await validation;
    }
}
