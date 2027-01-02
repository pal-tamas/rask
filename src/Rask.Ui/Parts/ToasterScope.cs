namespace Rask;

/// <summary>What the parts of a <c>Toaster</c> need of it.</summary>
internal sealed record ToasterScope(int Limit, Ui.ToasterPosition? Position)
{
    /// <summary>The place in sonner's own word, <c>top-center</c>; null for shadcn's own, the bottom right.</summary>
    internal string? Stands => Position switch
    {
        Ui.ToasterPosition.TopLeft => "top-left",
        Ui.ToasterPosition.TopCenter => "top-center",
        Ui.ToasterPosition.TopRight => "top-right",
        Ui.ToasterPosition.BottomLeft => "bottom-left",
        Ui.ToasterPosition.BottomCenter => "bottom-center",
        _ => null,
    };

    /// <summary>Where its box stands across the page, when not at shadcn's own side.</summary>
    internal string? Across => Position switch
    {
        Ui.ToasterPosition.TopCenter or Ui.ToasterPosition.BottomCenter => "left:1rem;right:1rem;margin-inline:auto",
        Ui.ToasterPosition.TopLeft or Ui.ToasterPosition.BottomLeft => "left:1rem;right:auto;margin-inline:0;width:min(24rem,100vw - 2rem)",
        _ => null,
    };

    internal static ToasterScope? Here => Context.Get<ToasterScope>();
}
