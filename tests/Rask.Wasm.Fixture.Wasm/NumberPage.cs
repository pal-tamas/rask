using System.Numerics;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>
///     What a trimmed publish keeps because a page uses it: a <see cref="BigInteger" /> in an address and in a form, and an element's rectangle and options,
///     whose JSON each comes with its own type.
/// </summary>
[Route("/number/{Value}")]
public sealed partial class NumberPage : Component
{
    private readonly ElementRef<HTMLParagraphElement> _told = new();
    private readonly Amount _amount = new();
    private string _wide = "not asked";

    public required BigInteger Value { get; set; }

    protected override Component? Render() =>
    [
        P.Id("value").Ref(_told)[$"value={Value + 1}"],
        Form.Model(_amount)[Input.Bind(() => _amount.Value).Id("amount")],
        P.Id("amount-read")[$"amount={_amount.Value + 1}"],
        Button.Id("ask").OnClick(Ask)["How wide?"],
        P.Id("wide")[_wide]
    ];

    private async Task Ask()
    {
        await _told.ScrollIntoView(new ScrollIntoViewOptions { Block = ScrollLogicalPosition.Nearest });
        var rect = await _told.GetBoundingClientRect();
        _wide = $"wide={rect.Width > 0} seen={await _told.CheckVisibility(new CheckVisibilityOptions { VisibilityProperty = true })}";
    }

    private sealed class Amount
    {
        public BigInteger Value { get; set; }
    }
}
