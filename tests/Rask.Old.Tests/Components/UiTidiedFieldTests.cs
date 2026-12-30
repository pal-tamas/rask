using Rask.Core.Forms;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>A package card's number: its quotes and equals signs dropped, kept in capitals.</summary>
/// <param name="Value">The number.</param>
public sealed partial record PackageCardNumber(string Value) : Text(Value, MaxLength: 50, Upper: true)
{
    protected override string Normalize(string text) => text.Replace("=", "").Replace("\"", "").Replace("'", "");
}

/// <summary>An address kept in small letters.</summary>
/// <param name="Value">The address.</param>
public sealed partial record LowerAddress(string Value) : Email(Value, Lower: true);

/// <summary>
///     A field bound to a text value object that tidies itself shows the text as the value object keeps it once the
///     reader leaves it — the record's C# runs where the handler does, never in the browser — and one kept in small
///     letters draws what is typed in them.
/// </summary>
public sealed partial class UiTidiedFieldTests
{
    static UiTidiedFieldTests() =>
        RaskValidation.RegisterFieldShapes(typeof(TypedCardForm), static name => name == nameof(TypedCardForm.Number)
            ? PackageCardNumber.__Field
            : null);

    private sealed class CardForm
    {
        public PackageCardNumber? Number { get; set; }

        public LowerAddress? Email { get; set; }
    }

    private sealed class TypedCardForm
    {
        public string? Number { get; set; }
    }

    [Fact]
    public async Task A_field_holding_the_value_object_shows_the_tidied_text_after_the_round_trip()
    {
        var m = new CardForm();
        var page = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Number).Label("Number").Blur()]);

        await page.Type(" ='ab12' ").Into("Number");

        Assert.Equal(PackageCardNumber.Create("AB12"), m.Number);
        Assert.Equal("AB12", page.Find("input[name=\"Number\"]").Attribute("value"));
    }

    [Fact]
    public async Task A_text_field_shaped_by_the_value_object_holds_the_tidied_text_once_left()
    {
        var m = new TypedCardForm();
        var page = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Number).Label("Number").Blur()]);

        await page.Type("\"=ab12=\"").Into("Number");

        Assert.Equal("AB12", m.Number);
        Assert.Equal("AB12", page.Find("input[name=\"Number\"]").Attribute("value"));
    }

    [Fact]
    public async Task A_text_field_tidied_to_nothing_is_emptied()
    {
        var m = new TypedCardForm();
        var page = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Number).Label("Number").Blur()]);

        await page.Type("'='").Into("Number");

        Assert.Null(m.Number);
    }

    [Fact]
    public void A_field_kept_in_small_letters_draws_its_text_in_them()
    {
        var m = new CardForm();

        var page = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Email).Label("Email"), Ui.Input.Bind(() => m.Number).Label("Number")]);

        Assert.Contains("lowercase", page.Find("input[name=\"Email\"]").Attribute("class"), StringComparison.Ordinal);
        Assert.Contains("uppercase", page.Find("input[name=\"Number\"]").Attribute("class"), StringComparison.Ordinal);
    }
}
