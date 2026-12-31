using Rask.Core.Messaging;
using Rask.Testing;

namespace UiTests;

public sealed partial class ToasterTests : ComponentTest
{
    private readonly List<string> _done = [];
    private readonly IServiceProvider _visit = new Visit();

    private Rendered Shown(Action say) => Render(() => Div[Ui.Button.Id("say").OnClick(say)["Say"], Ui.Toaster], _visit);

    private static string Words(Rendered page) => string.Join(" | ", page.FindAll("[data-slot=\"toast\"]").Select(static t => t.TextContent.Trim()));

    [Fact]
    public async Task A_toast_is_said_from_a_handler_the_newest_first()
    {
        var page = Shown(() =>
        {
            Toast.Show("Sunday, 9 o'clock").Heading("Event created");
            Toast.Success("Saved");
        });

        await page.On("#say").Click();

        Assert.Equal("Saved | Event createdSunday, 9 o'clock", Words(page));
        Assert.Equal(["Event created"], page.FindAll("[data-slot=\"toast-title\"]").Select(static t => t.TextContent));
        Assert.Single(page.FindAll("[data-slot=\"toast-icon\"]"));
    }

    [Fact]
    public async Task Its_name_is_its_title_and_its_words_tell_of_it()
    {
        var page = Shown(static () => Toast.Show("Sunday").Heading("Event created"));

        await page.On("#say").Click();
        var toast = page.Find("[data-slot=\"toast\"]");

        Assert.Equal(page.Find("[data-slot=\"toast-title\"]").Attribute("id"), toast.Attribute("aria-labelledby"));
        Assert.Equal(page.Find("[data-slot=\"toast-description\"]").Attribute("id"), toast.Attribute("aria-describedby"));
        Assert.Equal("dialog", toast.Attribute("role"));
        Assert.Equal("Notifications", page.Find("[data-slot=\"toast-viewport\"]").Attribute("aria-label"));
    }

    [Fact]
    public async Task What_went_wrong_is_said_at_once_by_a_line_that_is_only_heard()
    {
        var page = Shown(static () => Toast.Error("No connection"));

        await page.On("#say").Click();

        Assert.Equal("No connection", page.Find("[role=\"alert\"]").TextContent.Trim());
        Assert.Equal("true", page.Find("[role=\"alertdialog\"]").Attribute("aria-hidden"));
    }

    [Fact]
    public async Task Its_button_runs_what_it_is_for_and_puts_it_away()
    {
        var page = Shown(() => Toast.Info("Moved").Action("Undo", () => _done.Add("undone")));
        await page.On("#say").Click();

        await page.On("[data-slot=\"toast-action\"]").Click();

        Assert.Equal(["undone"], _done);
        Assert.Equal("", Words(page));
    }

    [Fact]
    public async Task Its_cross_puts_away_that_one_alone()
    {
        var page = Shown(static () =>
        {
            Toast.Info("one");
            Toast.Info("two");
        });
        await page.On("#say").Click();

        await page.Invoke(page.FindAll("[data-slot=\"toast-close\"]")[0].Attribute("data-rask-on-click")!);

        Assert.Equal("one", Words(page));
    }

    [Fact]
    public async Task An_action_that_goes_somewhere_is_a_link_and_so_is_the_next_step_in_its_words()
    {
        var page = Shown(static () => Toast.Success("Created.").Action("View", "/invoices/7").Link("All invoices", "/invoices"));

        await page.On("#say").Click();

        Assert.Equal("/invoices/7", page.Find("a[data-slot=\"toast-action\"]").Attribute("href"));
        Assert.Equal("/invoices", page.Find("[data-slot=\"toast-description\"] a").Attribute("href"));
    }

    // sonner's setting, name and values.
    [Theory]
    [InlineData(null, null)]
    [InlineData(Ui.ToasterPosition.BottomRight, null)]
    [InlineData(Ui.ToasterPosition.TopCenter, "top-center")]
    [InlineData(Ui.ToasterPosition.BottomLeft, "bottom-left")]
    public void It_stands_where_it_is_told(Ui.ToasterPosition? position, string? told)
    {
        var page = Render(() => Ui.Toaster.Position(position), _visit);

        Assert.Equal(told, page.Find("[data-slot=\"toast-viewport\"]").Attribute("data-position"));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "30000")]
    [InlineData(2, null)]
    [InlineData(3, "8000")]
    public async Task Its_time_is_its_own_or_the_toasters_and_work_going_on_has_none(int which, string? told)
    {
        var page = Render(() => Div[Ui.Button.Id("say").OnClick(Say)["Say"], Ui.Toaster.Timeout(TimeSpan.FromSeconds(8))], _visit);

        await page.On("#say").Click();

        Assert.Equal(told, page.Find("[data-slot=\"toast\"]").Attribute("data-rask-dismiss-after"));

        void Say()
        {
            _ = which switch
            {
                0 => Toast.Info("stays").UntilDismissed(),
                1 => Toast.Info("long").For(TimeSpan.FromSeconds(30)),
                3 => Toast.Info("as the toaster says"),
                _ => default,
            };
            if (which == 2)
            {
                _ = Toast.Promise(new TaskCompletionSource().Task, "Creating…", "Created.", "Not created.");
            }
        }
    }

    [Fact]
    public async Task One_toast_turns_from_work_to_what_came_of_it()
    {
        var work = new TaskCompletionSource<int>();
        Task? said = null;
        var page = Shown(() => said = Toast.Promise(work.Task, "Creating…", static number => $"Order {number} is created", "Not created"));
        await page.On("#say").Click();
        var meanwhile = (Words: Words(page), Id: page.Find("[data-slot=\"toast-description\"]").Attribute("id"));

        work.SetResult(42);
        await said!;
        page.Render();

        Assert.Equal("Creating…", meanwhile.Words);
        Assert.Equal("Order 42 is created", Words(page));
        Assert.Equal(meanwhile.Id, page.Find("[data-slot=\"toast-description\"]").Attribute("id"));
    }

    [Fact]
    public void With_nothing_to_say_its_place_is_kept()
    {
        var page = Render(() => Ui.Toaster.Limit(5), _visit);

        Assert.Equal("5", page.Find("[data-slot=\"toast-viewport\"]").Attribute("data-rask-toaster"));
        Assert.Equal("", Words(page));
    }

    private sealed class Visit : IServiceProvider
    {
        private readonly Toaster _toaster = new();

        public object? GetService(Type serviceType) => serviceType == typeof(IToaster) ? _toaster : null;
    }
}
