using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     The last part of a form that has refused a submit: what it refuses and nothing before it in the form said — a field
///     drawn with no message beside it, or one of the model's that the page does not draw now — so that no submit is refused
///     without a word.
/// </summary>
internal sealed class UnsaidRefusal : Component
{
    internal const string Name = "rask-form-refused";

    protected override Component? Render()
    {
        if (EditContextScope.Current?.Unsaid() is not { Count: > 0 } unsaid)
        {
            return null;
        }

        var said = Div.Role(AriaRole.Alert).Data((Name, ""));
        return RaskDocumentDefaults.Current?.FormRefused is { } kit ? said[kit(unsaid)] : said[unsaid.Select(static message => P.Key(message)[message])];
    }
}
