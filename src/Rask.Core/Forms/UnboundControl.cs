using System.Linq.Expressions;

namespace Rask.Core.Forms;

/// <summary>A control written with no <c>Bind</c>, as a child, until the field it stands in takes it. Drawn anywhere else it says what is missing.</summary>
internal sealed class UnboundControl(IUnboundControl control) : Component
{
    internal Component Over<TMember>(Expression<Func<TMember>> bind) => control.Over(bind);

    protected override Component? Render() =>
        throw new InvalidOperationException(
            "A form control stands here with neither a Bind nor a Value, so it has nothing to show and nowhere to write. Give it one, .Bind(() => order.Price), "
            + "or write it inside the field of its member: Ui.Field.Bind(() => order.Price)[MoneyField].");
}
