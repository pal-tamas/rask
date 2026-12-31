namespace Rask;

/// <summary>The boxes of a member that holds several values of a <c>[Flags]</c> enum at once: one for each named single bit, as shadcn groups checkboxes.</summary>
/// <remarks><c>Ui.Field.Bind(() =&gt; r.Autos)</c> draws it, with the member's own name as the legend.</remarks>
/// <typeparam name="T">The enum, or it or nothing.</typeparam>
internal sealed partial class FlagsGroup<T> : UiBound<T>
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var held = FlagsEnum.Bits(Current());
        return Said(Ui.FieldGroup.Data("slot", "checkbox-group").Id(ControlId).Class(Class).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy))[
            FlagsEnum.Single(typeof(T)).Select(option => Box(option, held))
        ];
    }

    private Component Box(FieldOption option, ulong held)
    {
        var bit = FlagsEnum.Bits(option.Value);
        var id = ControlId + "-" + option.Value;
        var box = Ui.Checkbox.Id(id).Checked((held & bit) != 0).Disabled(IsLocked).OnCheckedChange(on => Turn(bit, on));
        Component label = Ui.FieldLabel.For(id).Class("ui-choice-label")[option.Label];
        return Ui.Field.Horizontal.Key(option.Value.ToString())[
            box,
            option.Description is { } text ? Ui.FieldContent[label, Ui.FieldDescription[text]] : label
        ];
    }

    // Over what the member holds now: another box may have been pressed since this one was drawn.
    private Task Turn(ulong bit, bool on)
    {
        if (IsLocked)
        {
            return Task.CompletedTask;
        }

        var held = FlagsEnum.Bits(Current());
        return Commit((T)FlagsEnum.Of(typeof(T), on ? held | bit : held & ~bit));
    }
}
