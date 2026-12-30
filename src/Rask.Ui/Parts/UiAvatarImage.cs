namespace Rask;

/// <summary>shadcn's <c>AvatarImage</c>: the picture, over the fallback. One that can't be loaded gives way to it.</summary>
public sealed partial class UiAvatarImage : UiBlock
{
    private string? _missing;

    /// <summary>The picture's address.</summary>
    public string? Src { get; set; }

    /// <summary>Who or what it shows.</summary>
    public string? Alt { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        string.IsNullOrEmpty(Src) || string.Equals(Src, _missing, StringComparison.Ordinal)
            ? null
            : Img.Src(Src).Alt(Alt).Id(Id).Class(UiLook.AvatarImage, Class).Style(Style).Aria(Aria).Data(Pairs.With(Data, ("slot", "avatar-image")))
                .OnError(() => { _missing = Src; });
}
