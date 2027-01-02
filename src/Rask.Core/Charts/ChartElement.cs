using System.Text;

namespace Rask.Core.Components;

/// <summary>What stands in a chart as SVG: a node of the drawing, or what the page made of one.</summary>
[SkipFactory]
internal sealed class ChartElement : Element
{
    private readonly ChartNode _node;

    internal ChartElement(ChartNode node)
    {
        _node = node;
        Class = node.Class;
        Children = [.. node.Children.Select(Of)];
    }

    /// <inheritdoc />
    protected override string? TagName => _node.Tag;

    internal static Component? Of(object? drawn) => drawn switch
    {
        ChartNode node => new ChartElement(node),
        Component component => component,
        string words => words,
        _ => null,
    };

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        foreach (var (name, value) in _node.Attributes)
        {
            AppendAttr(sb, name, value);
        }
    }
}
