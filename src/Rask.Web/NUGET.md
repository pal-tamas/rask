<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Web

Every web API the browser ships, generated from MDN's own data for Rask: MDN's globals and interfaces in C# (await Navigator.Clipboard.WriteText("hi"), await Window.MatchMedia(query).Matches), each chain run in one round trip, on the server host over its socket and in WebAssembly in-process. Members are MDN's names with no Async suffix, their doc comments carry browser support and links to MDN, and an object you keep is a disposable handle.

Every web API the browser ships, in C#, as MDN names it: `await Navigator.Clipboard.WriteText("hi")`, `await LocalStorage.GetItem("theme")`. Rask.Web is made from MDN's own data, so an MDN example ports line by line.

```csharp
public sealed record CartState(int Items);

public sealed partial class Preferences : Component
{
    private IAsyncDisposable? _wide;
    private string _theme = "light";
    private int _items;
    private bool _isWide;

    protected override async Task OnFirstRender()
    {
        // The browser's own words: localStorage.getItem(...), matchMedia(...).matches.
        var saved = await LocalStorage.GetItem("theme");
        var dark = await Window.MatchMedia("(prefers-color-scheme: dark)").Matches;
        _theme = saved ?? (dark ? "dark" : "light");
        _items = (await History.State<CartState>())?.Items ?? 0;

        // An event: the handler runs here, and draws this component afterwards.
        _wide = await Window.MatchMedia("(min-width: 800px)").OnChange(e => _isWide = e.Matches);
    }

    private async Task Save()
    {
        await LocalStorage.SetItem("theme", _theme);
        await Navigator.Clipboard.WriteText(_theme);
    }

    protected override async Task OnUnmount()
    {
        if (_wide is not null)
        {
            await _wide.DisposeAsync();
        }
    }

    protected override Component? Render() => Button.OnClick(Save)[$"{_theme}, {_items}, {(_isWide ? "wide" : "narrow")}"];
}
```

```cs
using Microsoft.JSInterop;

public sealed class ClipboardTests
{
    [Fact]
    public async Task The_clipboard_is_faked()
    {
        using var clipboard = Navigator.Clipboard.Fake();
        clipboard.Returns(c => c.ReadText(), "pasted");

        var text = await Navigator.Clipboard.ReadText();       // "pasted": nothing reached a browser
        await Navigator.Clipboard.WriteText("hi");

        Assert.Equal("pasted", text);
        Assert.Single(clipboard.Calls, c => c.Member == "writeText");

        using var storage = Navigator.Storage.Fake();
        storage.Throws(s => s.Persist(), new JSException("denied"));
    }
}
```

The window's globals are bare names: `Window` for its own members (`MatchMedia`, `Fetch`), and one for each thing it holds, such as `Navigator`, `Document`, `Location`, `History`, `Screen`, `LocalStorage` and `Crypto`. Their interfaces are the types of `Rask.Web.Types`, which an app imports as `Types`: `private Types.IntersectionObserver? _io;`. Each member's comment says in which browsers it works and links to MDN.

## One round trip per await

A chain is a path, run in the browser once, when you `await` it: `Navigator.Clipboard` alone costs nothing. An object is the next step of the path, a value is read at the end of it (`await Navigator.Language`), a method runs there and its promise is awaited there. A write is `Set{Name}`: `await Window.SetName("checkout")`.

Awaiting an object keeps it: the browser holds it for you, and its members start from it. Dispose of it when you are done, which `await using` does. `new X(…)` is `X.Create(…)`, and a static member is on the class: `await URL.CanParse(link)`.

| MDN says | C# is |
|---|---|
| `BufferSource`, `ArrayBuffer`, `Uint8Array` | `byte[]` |
| `any` | your own type as a type argument: `await History.State<CartState>()` |
| an object that is only values | a record: `DOMRect`, an observer's entries |
| a list of live objects | an array of kept objects, each disposed on its own |
| `record<K, V>` | a `Dictionary<string, V>` |
| a boolean or a dictionary | the dictionary: `Video = new()` asks for `video: true` |

## Events and callbacks

The events of an object are `On{Event}`, with MDN's event name. Subscribing returns a handle to dispose of, and the handler, sync or async, takes the event or nothing. It runs in its component's order, and the component is drawn again afterwards. A method that takes a callback takes a C# handler, and an element it takes is your `ElementRef`. A sensor that fires sixty times a second is thinned in the browser with `every:`, which sends the first at once and then the latest of each interval.

<!-- demo:web-api -->

## Where to call it

From an event handler or `OnRendered`, where the page is live. A browser can still refuse a gated call (the clipboard, geolocation): that arrives as a `JSException`. A call the browser allows only during the click exists in a WebAssembly app only: `Navigator.Share(…)`, `Notification.RequestPermission()`, `MediaDevices.GetDisplayMedia(…)`, `ScreenOrientation.Lock(…)`. On a server it does not compile; write it as a [trigger](https://rask.sh/docs/sharing/#gesture-triggers).

The page is the render's, so nothing that returns or rewrites DOM nodes is generated: use an [element ref](https://rask.sh/docs/element-refs/). WebGL, WebGPU and WebXR are left out: write them in your component's [own script](https://rask.sh/docs/js-interop/).

## In a test

`Navigator.Clipboard.Fake()` answers every chain that starts at it, for the test's own flow and until it is disposed of, and nothing reaches a browser. `Returns` sets an answer, `Throws` a refusal, `Raise("change", …)` fires an event at the subscribed handlers, and `Calls` lists what the code did. Name a lock `Types.Lock`: `Lock` alone is `System.Threading.Lock`.

## The common mistake

Subscribing in `Render()`, or awaiting an object and forgetting it. Subscribe once from `OnFirstRender`, keep the handle in a field and dispose of it in `OnUnmount`: a second subscription is a second handler. Read through the path where you need no object kept.

## `JsObject`

| | |
|---|---|
| `.IsSupported` | Whether this browser has the object the path ends at: `await Navigator.Clipboard.IsSupported`, or `await EyeDropper.IsSupported` on a class, as the guard before `Create`. |
| `.DisposeAsync()` | Lets the browser drop an object you kept by awaiting it. A path holds nothing, so disposing of one does nothing. `await using` does it at the end of the block. |

## Install

```sh
dotnet add package Rask.Web
```

The whole guide: https://rask.sh/docs/web-apis/
