using Rask.OldTests;
using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;
using Rask.Values;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

public sealed partial class FloatingLabelsDemoTests : ComponentTest
{
    // A valid submit must re-render the consumer (FloatingLabelsDemo) so its success alert — which
    // lives OUTSIDE the Form — appears. OnSubmit sets the demo's _submission; the Form must
    // re-render the callback's owner. Regression guard for the submit-success-not-shown bug.
    [Fact]
    public async Task A_valid_submit_shows_the_success_alert()
    {
        var page = Rendered.Render(() => FloatingLabelsDemo, TestServices.Default());
        var html = page.Render();
        // Populate the model through the live field handlers (the submit bridge validates/invokes
        // against the live-bound model, not the event payload).
        await Fill(page, html, "ff-FullName", "Ada Lovelace");
        await Fill(page, html, "ff-Email", "ada@example.com");
        await Fill(page, html, "ff-Age", "30");
        // The select holds its pick in the browser until the next action, as the submit is (HeldList).
        await page.On("form [popovertarget]").Click();
        await HeldList.Pick(page, "Pro");

        await page.Invoke(SubmitHandler(page.Render()));

        var final = page.Render();
        Assert.Contains("Created account for Ada Lovelace", final);
        Assert.Contains("data-ui-callout role=\"status\"", final, StringComparison.Ordinal);
    }

    private static async Task Fill(Rendered page, string html, string id, string value)
    {
        foreach (var attr in new[] { "data-rask-on-input", "data-rask-on-change" })
        {
            var hid = TryAttrOnTagWith(html, $"id=\"{id}\"", attr);
            if (hid is not null)
            {
                await page.Invoke(hid, $"{{\"value\":\"{value}\"}}");
            }
        }
    }

    private static string SubmitHandler(string html)
    {
        const string marker = "data-rask-on-submit=\"";
        var i = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(i >= 0, "no form submit handler");
        i += marker.Length;
        return html[i..html.IndexOf('"', i)];
    }

    private static string? TryAttrOnTagWith(string html, string anchor, string attr)
    {
        var marker = attr + "=\"";
        foreach (var tag in html.Split('<'))
        {
            if (!tag.Contains(anchor, StringComparison.Ordinal) || !tag.Contains(marker, StringComparison.Ordinal))
            {
                continue;
            }

            var s = tag.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            return tag[s..tag.IndexOf('"', s)];
        }

        return null;
    }

    [Fact]
    public void The_FloatingLabelsDemo_links_every_label_to_its_control()
    {
        var html = Rendered.Render(() => FloatingLabelsDemo, TestServices.Default()).Html;

        // All three controls render. The assertion is on the TAGS, which a restyle is not entitled to change.
        Assert.Contains("<input ", html);
        Assert.Contains("<textarea ", html);
        Assert.Contains("data-ui-select-button", html);

        // The input, the textarea and the select — its listbox — are Flux's, with the label over the field:
        // nothing floats any more. Each label is linked to its control by for/id. The ff-* ids are the browser journey's selectors.
        Assert.DoesNotContain("class=\"floating-label\"", html);
        foreach (var prop in new[] { "FullName", "Email", "Age", "Plan", "Bio" })
        {
            Assert.Contains($"id=\"ff-{prop}\"", html);
            Assert.Contains($"for=\"ff-{prop}\"", html);
        }

        Assert.Contains("<label id=\"ff-FullName-label\"", html);
        Assert.Contains("<label id=\"ff-Bio-label\"", html);

        Assert.Contains(">Create account<", html);
        // No messages until a failed submit.
        Assert.DoesNotContain("is required", html);
    }

    [Fact]
    public async Task An_empty_AccountModel_names_its_required_fields()
    {
        var model = new AccountModel();

        var problems = await Problems.Of(model);

        Assert.Equal(["FullName", "Email", "Plan"], problems.Select(static p => p.Field));
    }

    [Fact]
    public async Task An_AccountModel_with_valid_values_has_no_problems()
    {
        var model = new AccountModel { FullName = "Pat Lee", Email = "pat@example.com", Age = 30, Plan = "pro", Bio = "Hello" };

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData(17, "Age must be between 18 and 120.")]
    [InlineData(121, "Age must be between 18 and 120.")]
    public async Task An_AccountModel_age_outside_18_to_120_is_refused_and_none_is_let_through(int age, string said)
    {
        var refused = new AccountModel { FullName = "Pat Lee", Email = "pat@example.com", Age = age, Plan = "pro" };
        var none = new AccountModel { FullName = "Pat Lee", Email = "pat@example.com", Plan = "pro" };

        var problems = await Problems.Of(refused);
        var left = await Problems.Of(none);

        Assert.Equal([new Problem("Age", said)], problems);
        Assert.Empty(left);
    }

    [Fact]
    public async Task An_AccountModel_bio_over_200_characters_is_refused()
    {
        var model = new AccountModel { FullName = "Pat Lee", Email = "pat@example.com", Plan = "pro", Bio = new string('x', 201) };

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Bio", "Bio must be 200 characters or fewer.")], problems);
    }
}
