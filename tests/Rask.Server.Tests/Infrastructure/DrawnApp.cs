using Rask.Core;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>What <see cref="DrawnApp" /> draws: said by the test.</summary>
public sealed class Drawing
{
    public Func<Component?> Draw { get; set; } = static () => null;

    public int Ran;
}

/// <summary>A page a test draws in a lambda.</summary>
public sealed partial class DrawnApp(Drawing drawing) : Component
{
    protected override Component? HeadAssets => Markup.Title["drawn"];

    protected override string? HtmlLang => null;

    protected override Component? Render() => Main[drawing.Draw()];
}
