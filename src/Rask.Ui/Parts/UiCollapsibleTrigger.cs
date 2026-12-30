namespace Rask;

/// <summary>shadcn's <c>CollapsibleTrigger</c>: the button written inside, or a plain one around its words.</summary>
public sealed partial class UiCollapsibleTrigger : UiBlock
{
    private Element Trigger(Element opener, string slot)
    {
        if (CollapsibleScope.Here is not { } scope)
        {
            return opener;
        }

        opener = Kit.Off(opener, scope.Disabled).OnClick(new Callback<PointerEvent>(_ => scope.Turn()));

        // Base UI's mark for an open one, which a class at the call site may read.
        var marks = Pairs.With(opener.Data);
        marks.Remove("panel-open");
        if (scope.Open)
        {
            marks["panel-open"] = "";
        }

        return Opener(opener.Data(marks), slot, null, null, [("aria-expanded", scope.Open ? "true" : "false"), ("aria-controls", scope.ContentId)]);
    }
}
