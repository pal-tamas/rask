#pragma warning disable RASK014 // test-defined components constructed directly

using System.Runtime.CompilerServices;

namespace Rask.Testing.Tests;

using static Rask.Markup;

/// <summary>What a run left untouched, by the file and line a reader opens. After the others: the record is the process's.</summary>
[Collection(AfterAll.Name)]
public sealed partial class PressedTests
{
    // What Rask.Testing's build adds to a project that references the package.
    [ModuleInitializer]
    internal static void Load() => TestRun.Load();

    [Fact]
    public async Task A_handler_is_listed_by_its_line_until_a_test_presses_it()
    {
        var page = Rendered.Render(new Orders());

        Assert.Contains($"PressedTests.cs:{Orders.RemoveLine} Orders.Render", Listed());
        Assert.Contains($"PressedTests.cs:{Orders.SaveLine} Orders.Save", Listed());

        await page.Click("Remove");
        Assert.DoesNotContain($"PressedTests.cs:{Orders.RemoveLine} Orders.Render", Listed());
        Assert.Contains($"PressedTests.cs:{Orders.SaveLine} Orders.Save", Listed());

        await page.Click("Save");
        Assert.DoesNotContain($"PressedTests.cs:{Orders.SaveLine} Orders.Save", Listed());
    }

    // Its page is in no test: the app's code alone says that it is there.
    [Fact]
    public void A_handler_no_test_drew_is_listed_as_such()
    {
        var never = Listed().Where(line => line.Contains(" Unseen.", StringComparison.Ordinal)).ToList();

        Assert.Equal(
            [
                $"PressedTests.cs:{Unseen.FirstLine} Unseen.Render (never drawn)",
                $"PressedTests.cs:{Unseen.FirstLine + 1} Unseen.Render (never drawn)",
                $"PressedTests.cs:{Unseen.FirstLine + 2} Unseen.Render (never drawn)",
                $"PressedTests.cs:{Unseen.FirstLine + 7} Unseen.Clear (never drawn)",
            ],
            never);
    }

    // What a component is handed runs when it calls it, however it calls it: handed on to a button, or called in a handler of its own.
    [Fact]
    public async Task A_handler_given_to_a_component_counts_when_the_component_runs_it()
    {
        var page = Rendered.Render(new Host());
        Assert.Equal(3, Listed().Count(line => line.EndsWith(" Host.Render", StringComparison.Ordinal)));

        await page.Click("Plain");
        Assert.Equal(2, Listed().Count(line => line.EndsWith(" Host.Render", StringComparison.Ordinal)));

        await page.Click("Carried");
        var left = Assert.Single(Listed(), line => line.EndsWith(" Host.Render", StringComparison.Ordinal));
        Assert.Equal($"PressedTests.cs:{Host.NeverLine} Host.Render", left);
    }

    [Fact]
    public async Task A_forms_submit_and_what_a_field_does_after_it_count_when_they_ran()
    {
        var page = Rendered.Render(new Signup());
        Assert.Equal(3, Listed().Count(line => line.EndsWith(" Signup.Render", StringComparison.Ordinal)));

        await page.Type("Ann").Into("Name");
        await page.Click("Send");
        page.Shows("sent, bound");

        // The one left is what a refused submit would have run.
        Assert.Single(Listed(), line => line.EndsWith(" Signup.Render", StringComparison.Ordinal));
    }

    // A lambda written in a helper of any type, and one handed to a helper that calls it in a handler of its own.
    [Fact]
    public async Task What_a_generic_helper_writes_and_what_one_is_handed_count_when_they_ran()
    {
        var page = Rendered.Render(new Helpers());
        Assert.Equal(
            [
                $"PressedTests.cs:{Helpers.FirstLine} Helpers.Render", $"PressedTests.cs:{Helpers.FirstLine + 1} Helpers.Render", $"PressedTests.cs:{Helpers.FirstLine + 2} Helpers.Render",
                $"PressedTests.cs:{Helpers.FirstLine + 6} Helpers.Fold", $"PressedTests.cs:{Helpers.FirstLine + 8} Helpers.Tick", $"PressedTests.cs:{Helpers.FirstLine + 11} Helpers.Later",
            ],
            Mine());

        await page.Click("one");
        await page.Click("first");
        await page.Click("third");

        Assert.Equal([$"PressedTests.cs:{Helpers.FirstLine + 1} Helpers.Render"], Mine());

        static IEnumerable<string> Mine() => Listed().Where(static line => line.Contains(" Helpers.", StringComparison.Ordinal));
    }

    // Nobody can press it, and a press that arrives all the same runs nothing.
    [Fact]
    public void What_a_disabled_button_holds_stays_listed()
    {
        var page = Rendered.Render(new Shut());

        Assert.ThrowsAny<Exception>(() => page.Click("Shut").GetAwaiter().GetResult());

        Assert.Contains(Listed(), line => line.EndsWith(" Shut.Render", StringComparison.Ordinal));
    }

    [Fact]
    public void Another_assemblys_handlers_are_not_in_the_list()
    {
        Rendered.Render(new Orders());

        Assert.DoesNotContain(Pressed.Never(typeof(Component).Assembly), line => line.Contains("Orders", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => Pressed.Never(null!));
    }

    // A list asked for beside running tests would name what they are about to press.
    [Fact]
    public async Task Asked_beside_another_test_it_says_where_to_put_the_question()
    {
        var other = new TaskCompletionSource();
        var opened = new TaskCompletionSource();
        var beside = Task.Run(async () =>
        {
            TestRun.Begin();
            opened.SetResult();
            await other.Task;
            TestRun.End();
        }, TestContext.Current.CancellationToken);
        await opened.Task;

        var refused = Assert.Throws<InvalidOperationException>(() => Listed());
        other.SetResult();
        await beside;

        Assert.Contains("DisableParallelization", refused.Message, StringComparison.Ordinal);
        Listed();
    }

    private static IReadOnlyList<string> Listed() => Pressed.Never(typeof(PressedTests).Assembly);

    private static int Line([CallerLineNumber] int line = 0) => line;

    private sealed partial class Orders : Component
    {
        private string _said = "";

        internal static int RemoveLine { get; } = Line() + 5;

        protected override Component? Render() =>
        [
            Button.Type(ButtonType.Button)
                .OnClick(() => _said = "removed")["Remove"],
            Button.Type(ButtonType.Button).OnClick(Save)["Save"],
            P[_said]
        ];

        internal static int SaveLine { get; } = Line() + 2;

        private async Task Save() => _said = await Task.FromResult("saved");
    }

    private sealed partial class Unseen : Component
    {
        private readonly List<string> _names = ["Ann"];

        internal static int FirstLine { get; } = Line() + 4;

        protected override Component? Render() =>
        [
            Button.OnClick(() => _names.Add("Bob"))["Add"],
            Helped(() => _names.Sort(), _names.Count > 1 ? _names[0] ?? "nobody" : string.Join(", ", _names)),
            Form.Model(_names).OnSubmit(async names => await Task.FromResult(names.Remove("Ann")))[Button["Send"]],
            Button.OnClick(Clear)["Clear"],
            P[string.Join(", ", _names.Where(name => name.Length > 0).Select(name => name.Trim()))]
        ];

        private void Clear() => _names.ForEach(name => name.Trim());

        private static Component Helped(Action sort, string name) => Button.OnClick(sort)[name];
    }

    private sealed partial class Helpers : Component
    {
        private readonly HashSet<int> _open = [];
        private string _said = "";

        internal static int FirstLine { get; } = Line() + 3;

        protected override Component? Render() => [
            Tick("first", on => _said = "first " + on),
            Tick("second", on => _said = "second " + on),
            Later("third", async on => _said = await Task.FromResult("third " + on)), Fold(_open, 1, "one"), P[_said]
        ];

        private static Component Fold<T>(HashSet<T> open, T id, string name) =>
            Button.OnClick(() => open.Add(id))[name];

        private static Component Tick(string name, Action<bool> set) => Button.OnClick(() => set(true))[name];

        private static Component Later(string name, Func<bool, Task> set) =>
            Button.OnClick(async () => await set(true))[name];
    }

    private sealed partial class Host : Component
    {
        private string _said = "";

        internal static int NeverLine { get; } = Line() + 8;

        protected override Component? Render() =>
        [
            new Asks
            {
                OnPlain = new Callback(() => _said = "plain"),
                OnCarried = new Callback<int>(_ => _said = "carried"),
                OnNever = new Callback(() => _said = "never"),
            },
            P[_said]
        ];
    }

    private sealed partial class Asks : Component
    {
        public Callback OnPlain { get; set; }

        public Callback<int> OnCarried { get; set; }

        public Callback OnNever { get; set; }

        protected override Component? Render() =>
        [
            Button.Type(ButtonType.Button).OnClick(OnPlain)["Plain"],
            Button.Type(ButtonType.Button).OnClick(async () => await OnCarried.Invoke(1))["Carried"],
            P[OnNever.HasValue ? "here" : ""]
        ];
    }

    private sealed partial class Signup : Component
    {
        private readonly Person _person = new();
        private string _bound = "";
        private string _said = "";

        protected override Component? Render() =>
        [
            Form.Model(_person)
                .OnSubmit(_ => _said = "sent, ")
                .OnInvalidSubmit(_ => _said = "refused")[
                Label.For("name")["Name"],
                Input.Bind(() => _person.Name).Id("name")
                    .AfterBind(_ => _bound = "bound"),
                Button.Type(ButtonType.Submit)["Send"]
            ],
            P[_said + _bound]
        ];
    }

    private sealed class Person
    {
        public string Name { get; set; } = "";
    }

    private sealed partial class Shut : Component
    {
        private string _said = "";

        protected override Component? Render() =>
            [Button.Disabled(true).OnClick(() => _said = "run")["Shut"], P[_said]];
    }
}

/// <summary>Tests that ask what the run did, after every test that runs beside others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AfterAll
{
    public const string Name = "After all";
}
