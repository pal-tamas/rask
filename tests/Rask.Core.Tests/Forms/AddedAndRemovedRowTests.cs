using Rask.Core.Forms;
using Rask.Testing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// A press that draws a part of the form again and not the page the form's chain stands in: the form stands in a box and is written over its
// model (true). With the rows a component of their own the page is drawn each time, and it must hold there too. Nobody walks the model between a row's coming and its going then, and its rules went on refusing every save.
public sealed class AddedAndRemovedRowTests
{
    private const string Empty = """{"form":{}}""";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_added_and_removed_with_no_walk_of_the_form_between_is_asked_nothing(bool overTheModel)
    {
        var (order, page, form) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Remove 0");
        var drawn = form.Draws;

        await page.On("form").Submit(Empty);

        Assert.Equal((overTheModel, 1), (drawn == 1, order.Saves));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Of_two_rows_added_the_first_is_removed_and_only_the_second_is_asked(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Add");
        await page.On("#name-1").Change("B");
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal((1, "B"), (order.Saves, Assert.Single(order.Lines).Name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Of_two_rows_added_the_one_that_stays_is_still_asked(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Add");
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal((0, "Name it."), (order.Saves, page.TextOf("p.name-0")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_removed_and_added_again_is_asked_again(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Remove 0");
        await page.Click("Back");

        await page.On("form").Submit(Empty);
        var refused = (order.Saves, page.TextOf("p.name-0"));
        await page.Click("Remove 0");
        await page.On("form").Submit(Empty);

        Assert.Equal((0, "Name it."), refused);
        Assert.Equal(1, order.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_of_a_row_goes_by_itself_and_with_the_row_around_it(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.On("#name-0").Change("B");
        await page.Click("Split 0");
        await page.Click("Join 0");
        await page.On("form").Submit(Empty);
        var alone = order.Saves;
        await page.Click("Split 0");
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal((1, 2), (alone, order.Saves));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_written_before_it_joins_the_model_goes_with_it_too(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Draft");
        await page.Click("Take the draft");
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal(1, order.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_of_the_page_bound_inside_the_form_is_no_row_and_is_asked(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Draft");

        await page.On("form").Submit(Empty);

        Assert.Equal(0, order.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_that_is_only_hidden_is_still_asked(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Hide");

        await page.On("form").Submit(Empty);

        Assert.Equal(0, order.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_hidden_and_then_taken_away_is_asked_nothing(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Add");
        await page.Click("Hide");
        await page.Click("Clear");

        await page.On("form").Submit(Empty);

        Assert.Equal(1, order.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_could_not_be_read_in_a_row_without_rules_goes_with_it(bool overTheModel)
    {
        var (order, page, _) = Drawn(overTheModel);
        await page.Click("Weigh");
        await page.On("#weight-0").Change("ten");
        await page.Click("Unweigh");

        await page.On("form").Submit(Empty);

        Assert.Equal(1, order.Saves);
    }

    private static (Order Order, Rendered<StubComponent> Page, OrderForm Form) Drawn(bool overTheModel)
    {
        var order = new Order();
        var form = new OrderForm(order, overTheModel);
        return (order, Rendered.Render(new StubComponent(() => Div[form])), form);
    }

    private sealed class Order
    {
        public List<Line> Lines { get; } = [];

        public List<Weight> Weights { get; } = [];

        internal int Saves { get; set; }
    }

    private sealed class Line
    {
        public string? Name { get; set; }

        public Kind? Kind { get; set; }

        public DateOnly? Due { get; set; }

        public List<Part> Parts { get; } = [];
    }

    private sealed class Part
    {
        public string? Code { get; set; }
    }

    private sealed class Weight
    {
        public int Kilos { get; set; }
    }

    private enum Kind
    {
        Goods,
        Service,
    }

    private sealed class OrderForm(Order order, bool overTheModel) : Component
    {
        private readonly Desk _desk = new(order);

        internal int Draws { get; private set; }

        protected override Component? Render()
        {
            Draws++;
            var form = Form.Model(order).OnSubmit(_ => { order.Saves++; });
            var desk = _desk;
            return overTheModel ? new Box { Children = [form[_ => [Rows(desk)]]] } : form[new OrderLines(desk)];
        }
    }

    private sealed class Box : Component
    {
        protected override Component? Render() => Section[Children ?? []];
    }

    private sealed class OrderLines(Desk desk) : Component
    {
        protected override Component? Render() => Rows(desk);
    }

    // What the buttons write, apart from any component: a press then belongs to the part it is drawn in.
    private sealed class Desk(Order order)
    {
        internal Order Order => order;

        internal Line? Removed { get; set; }

        internal Line? Draft { get; set; }

        internal bool Hidden { get; set; }
    }

    private static Component Rows(Desk desk) => Div[
        Act("Add", () => desk.Order.Lines.Add(new Line())),
        Act("Back", () => desk.Order.Lines.Add(desk.Removed!)),
        Act("Draft", () => desk.Draft = new Line()),
        Act("Take the draft", () =>
        {
            desk.Order.Lines.Add(desk.Draft!);
            desk.Draft = null;
        }),
        Act("Hide", () => desk.Hidden = !desk.Hidden),
        Act("Clear", desk.Order.Lines.Clear),
        Act("Weigh", () => desk.Order.Weights.Add(new Weight())),
        Act("Unweigh", desk.Order.Weights.Clear),
        desk.Order.Weights.Select((weight, at) => Input.Bind(() => weight.Kilos).Key(weight).Id($"weight-{at}")),
        desk.Draft is { } draft ? Div.Key("draft")[Input.Bind(() => draft.Name).Validate(NameIt)] : null,
        (desk.Hidden ? [] : desk.Order.Lines).Select((line, at) => Div.Key(line)[
            Input.Bind(() => line.Name).Validate(NameIt).Id($"name-{at}"),
            Validation.Message.Template(messages => P.Class($"name-{at}")[messages[0]]).For(() => line.Name),
            Select.Bind(() => line.Kind).Validate(kind => line.Name is null && kind is null ? ["Say what it is."] : [])[Option.Value("Goods")["Goods"]],
            Input.Bind(() => line.Due).Validate(due => line.Name is null && due is null ? ["When?"] : []),
            line.Parts.Select(part => Div.Key(part)[Input.Bind(() => part.Code).Validate(NameIt)]),
            Act($"Split {at}", () => line.Parts.Add(new Part())),
            Act($"Join {at}", line.Parts.Clear),
            Act($"Remove {at}", () =>
            {
                desk.Removed = line;
                desk.Order.Lines.Remove(line);
            })
        ])
    ];

    private static Component Act(string words, Action act) => Button.Type(ButtonType.Button).Key(words).OnClick(act)[words];

    private static IEnumerable<string> NameIt(string? name) => string.IsNullOrEmpty(name) ? ["Name it."] : [];
}
