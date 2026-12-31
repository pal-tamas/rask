using Rask.Core;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>An image whose bytes are no picture. The browser host draws it too (Rask.Wasm.Fixture.Wasm).</summary>
public sealed partial class EarlyImagePage : Component
{
    private int _failed;
    private int _drawn;

    protected override Component? HeadAssets => Markup.Title["an image that is none"];

    protected override Component? Render() =>
        Div[
            Img.Src("data:image/gif;base64,AAAA").Alt("").OnError(() => _failed++),
            P.Id("said")["failed " + _failed],
            Button.Id("again").OnClick(() => _drawn++)["Draw again"],
            P.Id("drawn")[_drawn.ToString(System.Globalization.CultureInfo.InvariantCulture)]
        ];
}
