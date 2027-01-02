using Rask.Core;
using Rask.Core.Components;

namespace Rask.Server.Tests.Infrastructure;

/// <summary>Its press succeeds, and the drawing after it fails.</summary>
public sealed partial class FailsToDrawApp : Component
{
    private bool _pressed;

    protected override Component? HeadAssets => Markup.Title["draw"];

    protected override Component? Render() =>
        _pressed
            ? throw new InvalidOperationException("boom")
            : [Markup.P["the page as it was"], Button.OnClick(() => _pressed = true)["press"]];
}

/// <summary>A boundary of the app's own around its pages, as <c>ErrorBoundary[Router]</c> is: it takes a failing press, and the page is replaced.</summary>
public sealed partial class BoundedThrowingApp : Component
{
    protected override Component? HeadAssets => Markup.Title["bounded"];

    protected override Component? Render() => ErrorBoundary[FailingPart];
}

/// <summary>A part whose press fails.</summary>
public sealed partial class FailingPart : Component
{
    protected override Component? Render() =>
        [Markup.P["the page as it was"], Button.OnClick(() => throw new InvalidOperationException("boom"))["throw"]];
}
