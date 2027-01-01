/*
<page title="Getting started" group="Start here" order="1" groups="Start here, Tutorial, Data, Auth, Backend services, Realtime, Frontend, Forms, Languages, Command line, Deploy &amp; operate, Testing, Browser &amp; devices, Advanced"
      search="Getting started: a full-stack C# web app in .NET" files="CounterPage Rating CounterPageTests" />

From nothing to a page of your own that answers a click, and a test that proves it. You need to know C#, and nothing else yet.

## Make an app and run it

```bash
curl -sSL https://rask.sh/rask.sh | sh
rask new Shop
cd Shop
rask dev
```

The first line installs the .NET SDK, when there is none, and the `rask` tool ([on Windows, and by
hand](https://rask.sh/docs/installation/)). `rask dev` prints the address of the running app. Leave it running: what you save in
the editor shows in the open page.

## A page

A page is a class with a `[Route]`. What it shows is C#, tag by tag, and what it remembers is a field.
*/

namespace Shop.Features.Counter;

[Route("/counter")]
public sealed partial class CounterPage : Component
{
    private int _count;
    private int _stars;

    protected override string? PageTitle => "Counter";

    protected override Component? Render() =>
    [
        H1["Counter"],
        P[$"Pressed {_count} times."],
        Button.OnClick(() => _count++)["Press me"],
        Rating.Stars(_stars).OnRate(stars => _stars = stars)
    ];
}

/*
Open `/counter` and press. The handler runs in your C#, the page is drawn again and only what changed is sent to the browser. There
is no JavaScript to write and nothing to call for an update.

Another page links to it with `A.Href(Routes.CounterPage())["Counter"]`. Rename the page and the compiler shows every link.
*/
