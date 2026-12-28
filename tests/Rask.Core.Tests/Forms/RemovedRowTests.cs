using Rask.Core.Forms;
using Rask.Testing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// TA, 2026-12-28: a row added to a driver's permits and deleted again kept its rule, "required" of a name nobody could see any
// more, and every save was refused without a word. What a removed row's fields were asked, said and waited for goes with it; and
// a refusal is always on the page: under its field, or in the form's own alert where no part of the page draws it.
public sealed class RemovedRowTests
{
    private const string Empty = """{"form":{}}""";
    private const string Alert = "[data-rask-form-refused]";

    [Fact]
    public async Task A_row_added_and_removed_again_is_asked_nothing_and_the_form_is_saved()
    {
        var driver = new Driver();
        var page = Drawn(driver);
        await page.Click("Add");
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal(1, driver.Saves);
    }

    [Fact]
    public async Task A_stored_row_that_was_emptied_and_removed_does_not_refuse_the_save()
    {
        var driver = new Driver { Permits = { new Permit { Name = "B" }, new Permit { Name = "C" } } };
        var page = Drawn(driver);
        await page.On("#permit-1").Change("");
        var refused = page.TextOf("p.permit-1");
        await page.Click("Remove 1");

        await page.On("form").Submit(Empty);

        Assert.Equal("Name it.", refused);
        Assert.Equal((1, "B"), (driver.Saves, Assert.Single(driver.Permits).Name));
    }

    [Fact]
    public async Task A_refused_row_that_is_removed_takes_its_refusal_with_it()
    {
        var driver = new Driver();
        var page = Drawn(driver);
        await page.Click("Add");
        await page.On("form").Submit(Empty);
        var refused = (driver.Saves, page.TextOf("p.permit-0"));
        await page.Click("Remove 0");
        var said = page.Exists("p.count");

        await page.On("form").Submit(Empty);

        Assert.Equal((0, "Name it."), refused);
        Assert.False(said);
        Assert.Equal(1, driver.Saves);
    }

    [Fact]
    public async Task Rows_put_in_another_order_are_each_still_asked()
    {
        var driver = new Driver { Permits = { new Permit { Name = "B" }, new Permit { Name = "" } } };
        var page = Drawn(driver);
        await page.Click("Turn");

        await page.On("form").Submit(Empty);

        Assert.Equal((0, "Name it."), (driver.Saves, page.TextOf("p.permit-0")));
        Assert.False(page.Exists("p.permit-1"));
    }

    [Fact]
    public async Task A_row_inside_a_removed_row_goes_with_it()
    {
        var driver = new Driver { Permits = { new Permit { Name = "B", Stamps = { new Stamp() } } } };
        var page = Drawn(driver);
        await page.On("form").Submit(Empty);
        var refused = (driver.Saves, page.TextOf("p.stamp"));
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal((0, "Stamp it."), refused);
        Assert.Equal(1, driver.Saves);
    }

    [Fact]
    public async Task A_number_that_could_not_be_read_in_a_removed_row_is_forgotten()
    {
        var driver = new Driver { Permits = { new Permit { Name = "B" } } };
        var page = Drawn(driver);
        await page.On("#points-0").Change("ten");
        await page.On("form").Submit(Empty);
        var before = driver.Saves;
        await page.Click("Remove 0");

        await page.On("form").Submit(Empty);

        Assert.Equal((0, 1), (before, driver.Saves));
    }

    [Fact]
    public async Task A_check_on_its_way_for_a_removed_row_is_called_off()
    {
        var driver = new Driver { Permits = { new Permit { Name = "B" } } };
        var form = new EditContext(driver);
        var asked = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var row = new FieldIdentifier(driver.Permits[0], nameof(Permit.Name));
        form.ForgetRemoved();
        form.RegisterFieldValidator(row, (Func<string?, ValueTask<IEnumerable<string>>>)(async _ =>
        {
            var own = Current.Cancellation;
            asked.SetResult(own);
            await Task.Delay(Timeout.InfiniteTimeSpan, own);
            return [];
        }), () => "B");
        var checking = form.ValidateField(row, TestContext.Current.CancellationToken).AsTask();
        var token = await asked.Task;
        driver.Permits.Clear();

        form.ForgetRemoved();
        await checking;

        Assert.True(token.IsCancellationRequested);
        Assert.False(form.IsValidatingAny);
        Assert.False(form.HasValidationMessages());
    }

    // Merely not drawn, the row is the model's still: it is asked, and what it says is on the page.
    [Fact]
    public async Task A_row_the_page_hid_is_still_asked_and_the_form_says_what_it_refuses()
    {
        var driver = new Driver { Permits = { new Permit { Name = "" } } };
        var page = Drawn(driver);
        await page.Click("Hide");

        await page.On("form").Submit(Empty);
        var said = page.TextOf(Alert);
        await page.Click("Hide");

        Assert.Equal((0, "Name: Name it."), (driver.Saves, said));
        Assert.Equal("Name it.", page.TextOf("p.permit-0"));
        Assert.False(page.Exists(Alert));
    }

    [Fact]
    public async Task A_field_with_no_message_of_its_own_has_its_refusal_said_by_the_form_until_it_is_corrected()
    {
        var saves = 0;
        var permit = new Permit();
        var page = Rendered.Render(() => Form.Model(permit).OnSubmit(_ => { saves++; })[
            Input.Bind(() => permit.Name).Validate(NameIt)]);
        await page.On("form").Submit(Empty);
        var said = page.TextOf(Alert);

        await page.On("input").Change("B");
        var after = page.Exists(Alert);
        await page.On("form").Submit(Empty);

        Assert.Equal("Name: Name it.", said);
        Assert.Equal((false, 1), (after, saves));
    }

    [Fact]
    public async Task A_refusal_a_summary_draws_is_not_said_twice()
    {
        var permit = new Permit();
        var page = Rendered.Render(() => Form.Model(permit).OnSubmit(_ => { })[
            Input.Bind(() => permit.Name).Validate(NameIt),
            Validation.Summary.Template(entries => Ul[entries.Select(e => Li.Key(e.Message)[e.Message])])]);

        await page.On("form").Submit(Empty);

        Assert.Equal("Name it.", page.TextOf("li"));
        Assert.False(page.Exists(Alert));
    }

    private static IEnumerable<string> NameIt(string? name) => string.IsNullOrEmpty(name) ? ["Name it."] : [];

    private static Rendered<DriverPage> Drawn(Driver driver) => Rendered.Render(new DriverPage(driver));

    private sealed class Driver
    {
        public List<Permit> Permits { get; } = [];

        internal int Saves { get; set; }
    }

    private sealed class Permit
    {
        public string? Name { get; set; }

        public int Points { get; set; }

        public List<Stamp> Stamps { get; } = [];
    }

    private sealed class Stamp
    {
        public string? Office { get; set; }
    }

    private sealed class DriverPage(Driver driver) : Component
    {
        private bool _hidden;

        protected override Component? Render() =>
            Form.Model(driver).OnSubmit(_ => { driver.Saves++; })[
                Button.Type(ButtonType.Button).OnClick(() => driver.Permits.Add(new Permit()))["Add"],
                Button.Type(ButtonType.Button).OnClick(() => driver.Permits.Reverse())["Turn"],
                Button.Type(ButtonType.Button).OnClick(() => { _hidden = !_hidden; })["Hide"],
                Div[_hidden ? [] : driver.Permits.Select(Row)]
            ];

        private Component Row(Permit permit, int at) =>
            Div.Key(permit)[
                Input.Bind(() => permit.Name).Validate(NameIt).Id($"permit-{at}"),
                Validation.Message.Template(messages => P.Class($"permit-{at}")[messages[0]]).For(() => permit.Name),
                Input.Bind(() => permit.Points).Id($"points-{at}"),
                permit.Stamps.Select(stamp => Div.Key(stamp)[
                    Input.Bind(() => stamp.Office).Validate(office => string.IsNullOrEmpty(office) ? ["Stamp it."] : []),
                    Validation.Message.Template(messages => P.Class("stamp")[messages[0]]).For(() => stamp.Office)
                ]),
                Button.Type(ButtonType.Button).OnClick(() => driver.Permits.Remove(permit))[$"Remove {at}"]
            ];
    }
}
