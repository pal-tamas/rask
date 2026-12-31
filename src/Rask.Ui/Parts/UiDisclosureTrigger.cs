namespace Rask;

/// <summary>The button that shows and hides: the one written inside, or a plain one around its words.</summary>
public abstract partial class UiDisclosureTrigger : UiBlock
{
    private protected Element Trigger(Element opener, string slot, string? look = null)
    {
        if (CollapsibleScope.Here is not { } scope)
        {
            return Opener(opener, slot, look, null, []);
        }

        opener = Kit.Off(opener, scope.Disabled);

        // Base UI's mark for an open one, which a class at the call site may read.
        var marks = Pairs.With(opener.Data);
        marks.Remove("panel-open");
        if (scope.Open)
        {
            marks["panel-open"] = "";
        }

        return Opener(opener.Data(marks), slot, look, null, [("aria-expanded", scope.Open ? "true" : "false"), ("aria-controls", scope.ContentId), ("data-rask-discloses", null)]);
    }
}
