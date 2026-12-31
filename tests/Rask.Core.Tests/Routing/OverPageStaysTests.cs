using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Routing;

using static Rask.Markup;

/// <summary>
///     Every page of the address on screen stays the instance it is for as long as the address stands, whichever of them are drawn again and in
///     whatever order: what a reader typed into a page over a list lives in that page.
/// </summary>
[Collection("RouteRegistry")]
public sealed partial class OverPageStaysTests
{
    public static TheoryData<string> Shapes => ["list", "layout > list", "layout > section > list"];

    // The form was a child of the list, whose own draw emptied its child map: drawn once without the list and once with it, it was unmounted, and
    // the next draw made another, with what the database had in it.
    [Theory]
    [MemberData(nameof(Shapes))]
    public void What_was_typed_over_a_list_stays_when_the_list_is_drawn_again(string shape)
    {
        var seen = new Seen();
        using var page = new Shown(seen, Of(shape));
        page.Go("/things/1/update");
        var form = (ThingForm)seen.Made[typeof(ThingForm)].Single();

        form.Typed = "1200 kg";
        form.StateHasChanged();
        page.Draw();
        seen.Counted = 4;
        seen.Page<ThingsPage>().StateHasChanged();
        page.Draw();
        page.Draw();

        Assert.Same(form, seen.Page<ThingForm>());
        Assert.Contains("4 things", page.Html, StringComparison.Ordinal);
        Assert.Contains("1200 kg", page.Html, StringComparison.Ordinal);
    }

    // Every order of four draws, each of any of the pages, of none, or of all of them.
    [Theory]
    [MemberData(nameof(Shapes))]
    public void No_page_is_made_twice_while_its_address_stands(string shape)
    {
        Type[][] draws = [[], [typeof(ThingsPage)], [typeof(ThingForm)], [typeof(ThingsLayout)], [typeof(ThingsPage), typeof(ThingForm)], [.. Pages]];
        for (var order = 0; order < draws.Length * draws.Length * draws.Length * draws.Length; order++)
        {
            var seen = new Seen();
            using var page = new Shown(seen, Of(shape));
            page.Go("/things/1/update");

            for (var (step, left) = (0, order); step < 4; step++, left /= draws.Length)
            {
                foreach (var one in draws[left % draws.Length].Where(seen.Made.ContainsKey))
                {
                    seen.Made[one][^1].StateHasChanged();
                }

                page.Draw();
            }

            page.Draw();
            Assert.All(seen.Made, made => Assert.True(made.Value.Count == 1, $"{made.Key.Name} was made {made.Value.Count} times, in order {order}."));
            Assert.Empty(seen.Gone);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_page_over_a_list_goes_with_its_address_and_the_list_stays(string shape)
    {
        var seen = new Seen();
        using var page = new Shown(seen, Of(shape));
        page.Go("/things/1/update");
        page.Draw();

        page.Go("/things");

        Assert.Equal([typeof(ThingForm)], seen.Gone);
        Assert.DoesNotContain("form", page.Html, StringComparison.Ordinal);

        page.Go("/things/2/update");
        page.Go("/");

        Assert.Equal(2, seen.Made[typeof(ThingForm)].Count);
        Assert.Single(seen.Made[typeof(ThingsPage)]);
        Assert.Equal(1, seen.Gone.Count(gone => gone == typeof(ThingsPage)));
        Assert.Equal(2, seen.Gone.Count(gone => gone == typeof(ThingForm)));
    }

    // Its next page is the list's, `/things?page=2`: written off the address on screen it led into the form.
    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_link_a_list_writes_to_itself_under_an_open_page_is_the_lists_address(string shape)
    {
        using var routes = RouteTable.Isolate();
        routes.Replace(this, [new RouteRegistration(typeof(ThingForm), "{Id}/update", typeof(ThingsPage))]); // as the generator registers it
        var seen = new Seen();
        using var page = new Shown(seen, Of(shape));

        page.Go("/things/1/update");
        var under = page.Html;
        page.Go("/things");

        Assert.Contains("href=\"/things?page=2\"", under, StringComparison.Ordinal);
        Assert.Contains("its own /things/1/update?tab=2", under, StringComparison.Ordinal);
        Assert.Contains("href=\"/things?page=2\"", page.Html, StringComparison.Ordinal);
        Assert.Single(seen.Made[typeof(ThingsPage)]);
    }

    // A page served from the render cache is on the page as much as one just drawn: an address nothing answers said 200 when its not-found
    // page was drawn in the first of two walks.
    [Fact]
    public void A_page_the_last_walk_served_from_the_cache_stands_in_it()
    {
        var seen = new Seen();
        using var page = new Shown(seen, Of("layout > list"));
        page.Go("/things/1/update");

        page.Draw();
        page.Draw();
        Assert.True(page.Holds(typeof(ThingForm)));

        page.Go("/things");
        Assert.False(page.Holds(typeof(ThingForm)));
    }

    private static readonly Type[] Pages = [typeof(ThingsLayout), typeof(ThingsSection), typeof(ThingsPage), typeof(ThingForm)];

    private static Route Of(string shape)
    {
        IReadOnlyList<Route> form = [Route.To<ThingForm>("{Id}/update")];
        return shape switch
        {
            "layout > list" => Route.To<ThingsLayout>("/", [Route.To<ThingsPage>("things", form)]),
            "layout > section > list" => Route.To<ThingsLayout>("/", [Route.To<ThingsSection>("things", [Route.To<ThingsPage>("", form)])]),
            _ => Route.To<ThingsPage>("/things", form),
        };
    }

    public sealed class Seen
    {
        public int Counted { get; set; }

        public Dictionary<Type, List<Component>> Made { get; } = [];

        public List<Type> Gone { get; } = [];

        public T Page<T>()
            where T : Component => (T)Assert.Single(Made[typeof(T)]);

        public void Makes(Component page)
        {
            if (!Made.TryGetValue(page.GetType(), out var made))
            {
                Made[page.GetType()] = made = [];
            }

            made.Add(page);
        }
    }

    public abstract partial class SeenPage : Component
    {
        protected SeenPage(Seen seen)
        {
            Seen = seen;
            seen.Makes(this);
        }

        protected Seen Seen { get; }

        protected override Task OnUnmount()
        {
            Seen.Gone.Add(GetType());
            return Task.CompletedTask;
        }
    }

    public sealed partial class ThingsLayout(Seen seen) : SeenPage(seen)
    {
        protected override Component? Render() => Main["layout", Outlet];
    }

    public sealed partial class ThingsSection(Seen seen) : SeenPage(seen)
    {
        protected override Component? Render() => Section[Outlet];
    }

    public sealed partial class ThingsPage(Seen seen, RouteState route) : SeenPage(seen)
    {
        protected override Component? Render() => [P[$"{Seen.Counted} things"], A.Href(route.With("page", "2"))["Next"]];
    }

    [Over<ThingsPage>]
    public sealed partial class ThingForm(Seen seen, RouteState route) : SeenPage(seen)
    {
        public int Id { get; set; }

        public string Typed { get; set; } = "";

        protected override Component? Render() => P[$"form {Id}: {Typed}, its own {route.With("tab", "2")}"];
    }

    private sealed class Shown : IRenderHandle, IDisposable
    {
        private readonly ServiceProvider _services;
        private readonly RouteState _route = new();
        private readonly StubComponent _view;

        public Shown(Seen seen, Route route)
        {
            _services = new ServiceCollection().AddSingleton(_route).AddSingleton(new Navigator(_route)).AddSingleton(seen).BuildServiceProvider();
            _view = new StubComponent(() => Router.Routes([route])) { RenderHandle = this };
        }

        public string Html { get; private set; } = "";

        public void Go(string path)
        {
            _route.Path = path;
            Draw();
        }

        public void Draw() => Html = _view.RenderAsLiveRoot(_services);

        public bool Holds(Type component) => _view.MountedTypeInLastRender(component);

        public Task RequestRender() => Task.CompletedTask;

        Task IRenderHandle.RenderInScopeAsync() => Task.CompletedTask;

        public void Dispose() => _services.Dispose();
    }
}
