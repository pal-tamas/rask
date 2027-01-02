using System.Diagnostics.CodeAnalysis;
using Rask.Core.Components;
using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

/// <summary>A field of a type nothing can read from text says so as it is first drawn: it took what was typed, kept the old value and said nothing.</summary>
public sealed class UnreadableFieldTests
{
    [Fact]
    public void A_bound_field_names_the_member_the_type_and_the_line_to_write()
    {
        var order = new Order();

        var refused = Assert.Throws<InvalidOperationException>(() => Rendered.Render(() => Form.Model(order)[Input.Bind(() => order.Crate)]));

        Assert.Contains("Order.Crate", refused.Message, StringComparison.Ordinal);
        Assert.Contains("RaskBinding.RegisterParsable<Crate>();", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void One_that_may_be_missing_and_a_text_area_and_a_choice_do_too()
    {
        var order = new Order();

        Assert.Throws<InvalidOperationException>(() => Rendered.Render(() => Form.Model(order)[Input.Bind(() => order.Spare)]));
        Assert.Throws<InvalidOperationException>(() => Rendered.Render(() => Form.Model(order)[Textarea.Bind(() => order.Crate)]));
        Assert.Throws<InvalidOperationException>(() => Rendered.Render(() => Form.Model(order)[Select.Bind(() => order.Crate)[Option.Value("a")["a"]]]));
    }

    [Fact]
    public void A_control_with_a_callback_does_too()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Rendered.Render(() => Input.Value(new Crate("a")).OnChange(static (Crate _) => { })));

        Assert.Contains("RaskBinding.RegisterParsable<Crate>();", refused.Message, StringComparison.Ordinal);
    }

    // Nobody can write it, so there is nothing to read.
    [Fact]
    public void One_drawn_read_only_shows_such_a_value_all_the_same()
    {
        var order = new Order { Crate = new Crate("a-7") };

        var page = Rendered.Render(() => Form.Model(order)[Input.Bind(() => order.Crate).ReadOnly()]);

        Assert.Contains("a-7", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_type_of_the_app_s_own_that_is_parsable_is_read_registered_or_not()
    {
        var order = new Order();
        var page = Rendered.Render(() => Form.Model(order)[Input.Bind(() => order.Label)]);

        await page.On("input").Change("b-2");

        Assert.Equal(new Label("b-2"), order.Label);
    }

    private sealed class Order
    {
        public Crate Crate { get; set; } = new("a");
        public Size? Spare { get; set; }
        public Label Label { get; set; }
    }

    private sealed record Crate(string Code)
    {
        public override string ToString() => Code;
    }

    private readonly record struct Size(int Wide);

    private readonly record struct Label(string Code) : IParsable<Label>
    {
        public static Label Parse(string s, IFormatProvider? provider) => new(s);

        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Label result)
        {
            result = new Label(s ?? "");
            return s is not null;
        }
    }
}
