namespace Rask.Shadcn;

public sealed partial class UiAspectRatio
{
    /// <summary>Its width by its height: <c>16 / 9.0</c>. A square when unset.</summary>
    public double? Ratio { get; set; }

    private protected override string PartStyle => "--ratio:" + (Ratio ?? 1).ToString(CultureInfo.InvariantCulture);
}
