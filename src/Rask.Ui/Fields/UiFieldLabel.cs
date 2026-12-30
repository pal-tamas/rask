namespace Rask;

public sealed partial class UiFieldLabel
{
    /// <summary>The id of the control it names. In a field around a bound control, that one.</summary>
    public string? For { get; set; }

    private protected override string? PartId => FieldScope.Here is { } scope && For is null ? scope.ControlId + "-label" : null;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        // The red star is the sheet's (kit.css): a screen reader hears "required" from the control, not "Name star".
        if (FieldScope.Here is { Required: true } && For is null)
        {
            data["required"] = "";
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if ((For ?? FieldScope.Here?.ControlId) is { } control)
        {
            AppendAttr(sb, "for", control);
        }
    }
}
