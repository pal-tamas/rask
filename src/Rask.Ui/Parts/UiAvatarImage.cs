namespace Rask;

/// <summary>shadcn's <c>AvatarImage</c>: the picture, over the fallback. One that can't be loaded gives way to it.</summary>
public sealed partial class UiAvatarImage : UiBlock
{
    private string? _missing;

    /// <summary>The picture's address.</summary>
    public string? Src { get; set; }

    /// <summary>Who or what it shows.</summary>
    public string? Alt { get; set; }

    private bool IsDrawn => !string.IsNullOrEmpty(Src) && !string.Equals(Src, _missing, StringComparison.Ordinal);

    private HTMLImageElement Image(HTMLImageElement picture) => picture.Src(Src).Alt(Alt).OnError(() => { _missing = Src; });
}
