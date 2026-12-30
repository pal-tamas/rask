namespace Rask.Shadcn;

public sealed partial class UiTableHead
{
    /// <summary>How many columns it spans.</summary>
    public int? ColSpan { get; set; }

    /// <summary>How many rows it spans.</summary>
    public int? RowSpan { get; set; }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (ColSpan is { } columns)
        {
            AppendAttr(sb, "colspan", columns);
        }

        if (RowSpan is { } rows)
        {
            AppendAttr(sb, "rowspan", rows);
        }
    }
}

public sealed partial class UiTableCell
{
    /// <summary>How many columns it spans.</summary>
    public int? ColSpan { get; set; }

    /// <summary>How many rows it spans.</summary>
    public int? RowSpan { get; set; }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (ColSpan is { } columns)
        {
            AppendAttr(sb, "colspan", columns);
        }

        if (RowSpan is { } rows)
        {
            AppendAttr(sb, "rowspan", rows);
        }
    }
}
