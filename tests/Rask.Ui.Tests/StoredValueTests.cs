using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Runtime.CompilerServices;
using Rask.Core.Forms;
using Rask.Testing;

namespace UiTests;

/// <summary>A driver's change as generated code writes it: two values it never shows, each of which may be taken away, and one that may only be set.</summary>
public sealed class DriverChange
{
    [Display(Name = "Card number", Description = "Printed on its front.")] public string? Card { get; set; }

    public bool CardCleared { get; set; }

    public bool CardStored { get; set; }

    [Display(Name = "Nation")] public Kind? Nation { get; set; }

    public bool NationCleared { get; set; }

    public bool NationStored { get; set; }

    [Display(Name = "PIN")] public string? Pin { get; set; }

#pragma warning disable CA2255 // as the generator writes it
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() =>
        RaskValidation.RegisterClearing(typeof(DriverChange), static property => property is nameof(Card) or nameof(Nation) ? property + "Cleared" : null);
}

/// <summary>A value a form keeps, sets or takes away, and never shows: <c>Change&lt;T?&gt;</c>, a <c>Secret?</c>, an <c>Attachment?</c>.</summary>
public sealed partial class StoredValueTests : MarkupTest
{
    private readonly DriverChange _change = new() { CardStored = true };

    [Fact]
    public void Where_one_is_stored_the_field_says_so_and_offers_to_take_it_away()
    {
        var page = Render(() => Ui.Field.Bind(() => _change.Card));

        Assert.Equal("Clear Card number", FieldNamed(page, "checkbox"));
        Assert.Contains("Stored. Left empty, it stays.", page.Html, StringComparison.Ordinal);
        Assert.Equal("Printed on its front.", page.Find("#" + page.Find("input[name=\"Card\"]").Attribute("aria-describedby")).TextContent);
    }

    [Fact]
    public void Where_none_is_stored_or_it_can_only_be_set_there_is_nothing_to_take_away()
    {
        var page = Render(() => Form.Model(_change)[Ui.Field.Bind(() => _change.Nation), Ui.Field.Bind(() => _change.Pin)]);

        Assert.False(page.Exists("input[type=\"checkbox\"]"));
        Assert.DoesNotContain("Stored", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ticked_the_control_takes_nothing_and_the_form_says_what_a_save_does_and_unticked_it_is_as_it_was()
    {
        var page = Render(() => Form.Model(_change)[Ui.Field.Bind(() => _change.Card)[Ui.Input.Placeholder("A1")]]);

        await page.Check("Clear Card number");
        var (cleared, ticked, off) = (_change.CardCleared, page.Html, page.Find("input[name=\"Card\"]").Attributes.ContainsKey("disabled"));
        var dimmed = page.Exists("[data-disabled] input[type=\"checkbox\"]");
        await page.Uncheck("Clear Card number");

        Assert.True(cleared);
        Assert.True(off);
        Assert.Contains("Taken away when you save.", ticked, StringComparison.Ordinal);
        Assert.False(dimmed); // shadcn's field dims all it holds once its control is disabled, and the tick is what opens it again
        Assert.False(_change.CardCleared);
        Assert.False(page.Find("input[name=\"Card\"]").Attributes.ContainsKey("disabled"));
        Assert.Contains("Stored. Left empty, it stays.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_is_shut_as_an_input_is()
    {
        _change.NationStored = true;
        var page = Render(() => Form.Model(_change)[Ui.Field.Bind(() => _change.Nation)]);

        await page.Check("Clear Nation");

        Assert.True(page.Find("[data-slot=\"select-trigger\"]").Attributes.ContainsKey("disabled"));
    }

    [Fact]
    public void In_hungarian_it_is_said_in_hungarian()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");
        using var back = new Back(before);
        var page = Render(() => Ui.Field.Bind(() => _change.Card));

        Assert.Equal("Card number törlése", FieldNamed(page, "checkbox"));
        Assert.Contains("Tárolva. Ha üresen hagyja, megmarad.", page.FindAll("[data-slot=\"field-description\"]").Select(static said => said.TextContent));
    }

    private sealed class Back(CultureInfo before) : IDisposable
    {
        public void Dispose() => CultureInfo.CurrentUICulture = before;
    }

    private static string FieldNamed(Rendered page, string type) =>
        page.Find($"label[for=\"{page.Find($"input[type=\"{type}\"]").Attribute("id")}\"]").TextContent;
}
