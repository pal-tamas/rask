using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;

#pragma warning disable RASK014 // the test owns the page it renders; there is no parent to build it

namespace Rask.Core.Tests.Components;

using static Rask.Markup;

/// <summary>
///     A gate in a keyed row asks its own rule, whichever instance the row's key gives it: a new one began at "anyone signed in", and showed a clerk what
///     only an administrator may see.
/// </summary>
public sealed partial class AuthorizeInRowsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_gates_of_rows_that_arrive_later_ask_their_role_at_every_draw_though_a_gate_without_a_key_stood_there_before(bool keyOnTheGate)
    {
        var page = Rendered.Render(new Orders { KeyOnTheGate = keyOnTheGate }, Somebody("clerk"));

        foreach (var rows in new string[][] { ["a", "b"], ["a", "b"], ["b", "c", "a"], ["c"], ["c"] })
        {
            page.Instance.Change(() => page.Instance.Rows = rows);
            page.Render();
            Assert.True(page.FindAll("button").Count == 0, page.Html);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void And_let_in_whom_they_name_at_once(bool keyOnTheGate)
    {
        var page = Rendered.Render(new Orders { KeyOnTheGate = keyOnTheGate }, Somebody("admin"));

        foreach (var rows in new string[][] { ["a", "b"], ["b", "c", "a"], ["c"] })
        {
            page.Instance.Change(() => page.Instance.Rows = rows);
            page.Render();
            Assert.Equal([.. rows.Select(static row => "Delete " + row), "Delete all"], page.FindAll("button").Select(static button => button.TextContent));
        }
    }

    // Two readers of one app draw one page at a time each: what one session's gate was told says nothing to the other's.
    [Fact]
    public void Another_readers_page_is_asked_for_itself()
    {
        var (admin, clerk) = (Rendered.Render(new Orders(), Somebody("admin")), Rendered.Render(new Orders(), Somebody("clerk")));

        foreach (var page in new[] { admin, clerk, admin, clerk })
        {
            page.Instance.Change(() => page.Instance.Rows = [.. page.Instance.Rows, "r" + page.Instance.Rows.Length]);
            page.Render();
        }

        Assert.Equal(3, admin.FindAll("button").Count);
        Assert.True(clerk.FindAll("button").Count == 0, clerk.Html);
    }

    [Fact]
    public void A_gate_that_was_told_no_rule_shows_nothing_to_anyone()
    {
        var page = Rendered.Render(() => Div[new Authorize { Children = [Button["Delete"]], NotAuthorized = P["No"] }], Somebody("admin"));

        Assert.DoesNotContain("Delete", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_type_that_told_no_rules_is_refused_and_never_taken_for_open()
    {
        var refused = Assert.Throws<ArgumentException>(() => Rendered.Render(() => Authorize<Uri>("Delete")[Button["Delete"]], Somebody("admin")));

        Assert.Contains("Uri has told no rule", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_kept_row_asks_the_role_the_page_names_now()
    {
        var page = Rendered.Render(new Orders { Rows = ["a"], Role = "clerk" }, Somebody("clerk"));
        Assert.Single(page.FindAll("button"));

        page.Instance.Change(() => page.Instance.Role = "admin");
        page.Render();

        Assert.True(page.FindAll("button").Count == 0, page.Html);
    }

    private static IServiceProvider Somebody(string role) =>
        new ServiceCollection().AddSingleton<IUserProvider>(new OneReader(role)).BuildServiceProvider();

    private sealed class OneReader(string role) : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ann"), new Claim(ClaimTypes.Role, role)], "test"));

        public bool IsLoading => false;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    public sealed partial class Orders : Component
    {
        public string[] Rows { get; set; } = [];

        public string Role { get; set; } = "admin";

        public bool KeyOnTheGate { get; init; }

        public void Change(Action change) => change();

        protected override bool BypassRenderCache => true;

        // The rows are made before the gate below them, which stood in their place while there were none.
        protected override Component? Render()
        {
            Component[] rows = [.. Rows.Select(row => KeyOnTheGate
                ? (Component)Authorize(new Role(Role)).Key(row)[Button["Delete " + row]]
                : Div.Key(row)[Authorize(new Role(Role))[Button["Delete " + row]]])];
            return Div[rows, Authorize(new Role("admin"))[Button["Delete all"]]];
        }
    }
}
