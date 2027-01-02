namespace Rask.Site.Kit;

/// <summary>What an app needs of a page of the kit to lay it out itself: the examples, which run from the start, and the page drawn in parts where the app has the text.</summary>
internal sealed partial class KitLayout : Component
{
    protected override Component? Render() => null;

    /// <summary>The page <paramref name="name" /> drawn in its parts, from the Markdown the kit carries.</summary>
    internal static KitWritten Write(string name, Func<string, RouteUrl> address, Func<string, RouteUrl> view) =>
        KitDocument.Name(name).Markdown(KitPages.Body(name)).Address(address).View(view).Write();

    /// <summary>Example <paramref name="at" /> of the page, running, with <paramref name="under" /> as a child, in its folded part where its code stands.</summary>
    internal static Component Example(string name, int at, Func<string, RouteUrl> view, Component under)
    {
        var live = KitPages.Find(name)!.Examples[at];
        return KitExample.Key($"{live.Name}-{at}").Name(live.Name).Room(live.Room).View(live.IsBlock ? view.Invoke(live.Name).ToString() : null)[under];
    }

    /// <summary>The folded code under <paramref name="live" />.</summary>
    internal static Component Code(KitLive live) => CodePane.Source(live.Code).IsUnder();

    /// <summary>How many examples the page has: the text between them is one piece more.</summary>
    internal static int Examples(string name) => KitPages.Find(name)?.Examples.Count ?? 0;
}
