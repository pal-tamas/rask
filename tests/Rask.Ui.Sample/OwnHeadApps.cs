namespace Parcels;

/// <summary>A root that writes all a host would: what it says stands, and nothing stands twice.</summary>
public sealed partial class OwnHeadApp : Component
{
    protected override Component? HeadAssets =>
    [
        Meta.Charset("UTF-8"),
        Meta.Name("viewport").Content("width=device-width"),
        Base.Href("/"),
        AppearanceScript.StorageKey("parcels.look"),
        AppStylesheet,
        Title["Parcels"],
    ];

    protected override Component? Render() => [Router, Ui.Toaster.Position(Ui.ToasterPosition.TopCenter)];
}

/// <summary>The same with its stylesheet linked as any file is, by its address alone.</summary>
public sealed partial class PlainLinkApp : Component
{
    protected override Component? HeadAssets =>
    [
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width"),
        AppearanceScript,
        Link.Rel("stylesheet").Href("/css/app.css"),
        Title["Parcels"],
    ];

    protected override Component? Render() => [Router, Ui.Toaster.Position(Ui.ToasterPosition.TopCenter)];
}
