namespace Rask;

public sealed partial class UiLabel
{
    /// <summary>The id of the control it names.</summary>
    public string? For { get; set; }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (For is not null)
        {
            AppendAttr(sb, "for", For);
        }
    }
}
