using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>shadcn's blocks in C#, as its own page has them: some of every kind, or all of one.</summary>
public sealed partial class BlocksView : Component
{
    // shadcn's choice for its first page; one the generator can't read yet is not there.
    private static readonly string[] Featured = ["dashboard-01", "sidebar-07", "sidebar-03", "login-03", "login-04", "signup-04"];

    /// <summary>What they are for; unset, the featured ones.</summary>
    public string? Kind { get; set; }

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The address of the blocks of a kind; of the featured ones for none.</summary>
    public required Func<string?, RouteUrl> Of { get; set; }

    /// <summary>The address a block has the window to itself at.</summary>
    public required Func<string, RouteUrl> Alone { get; set; }

    /// <summary>The kinds there are; the sidebars first, as shadcn has them.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [.. KitBlocks.All.Select(static block => block.Kind).Distinct(StringComparer.Ordinal).OrderBy(static kind => kind is not "sidebar")];

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("flex min-h-dvh flex-col bg-background text-foreground")[
            SiteBar.Address(Address).Menu(false).Current(SiteAddress.Blocks),
            Main.Class("flex-1")[
                Div.Class("mx-auto flex max-w-[1400px] flex-col items-center gap-2 px-6 py-8 text-center md:py-16 lg:py-20 xl:gap-4")[
                    H1.Class("max-w-3xl font-sans! text-3xl leading-tight font-semibold tracking-tight text-balance text-primary xl:text-5xl xl:tracking-tighter")["Building blocks for your app"],
                    P.Class("max-w-2xl text-base text-balance sm:text-lg")["shadcn's blocks in C#, whole pages to start from. Copy one into your app and make it your own."]],
                Div.Class("mx-auto w-full max-w-[1400px] px-4 pb-16 md:px-6")[
                    Nav.Class("mb-8 flex gap-1 overflow-x-auto border-b pb-3").Aria("label", "Blocks")[Kinds.Select(static kind => (string?)kind).Prepend(null).Select(Way)],
                    Div.Class("flex flex-col gap-12 md:gap-24")[Shown.Select(block => BlockView.Key(block.Name).Block(block).Among(Of.Invoke(block.Kind)).Alone(Alone))]]],
            SiteFoot.Address(Address)];

    private IEnumerable<KitBlock> Shown => Kind is { } kind
        ? KitBlocks.All.Where(block => string.Equals(block.Kind, kind, StringComparison.Ordinal))
        : Featured.SelectMany(static name => KitBlocks.All.Where(block => string.Equals(block.Name, name, StringComparison.Ordinal)));

    private Component Way(string? kind)
    {
        var name = kind is null ? "Featured" : char.ToUpperInvariant(kind[0]) + kind[1..];
        var way = Ui.Button.Ghost.Sm.Key(name).Href(Of.Invoke(kind));
        return string.Equals(kind, Kind, StringComparison.Ordinal) ? way.Class("bg-muted").Aria("current", "page")[name] : way.Class("text-muted-foreground")[name];
    }
}
