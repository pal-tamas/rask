namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Progress</c>: how much of something is done, from 0 to <see cref="Max" />.</para>
///     <para><b>Usage</b></para>
///     <para>With no <see cref="Value" /> it says only that something is going on.</para>
/// </remarks>
public sealed partial class UiProgress : UiBlock
{
    private string? _own;

    /// <summary>How much is done.</summary>
    public double? Value { get; set; }

    /// <summary>What all of it is; 100 when unset.</summary>
    public double? Max { get; set; }

    private double Most => Max is > 0 and { } max ? max : 100;

    private double? Done => Value is { } value ? Math.Clamp(value, 0, Most) : null;

    private ProgressScope Tells => new(Done / Most, Id is null ? _own ??= "ui-progress-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture) : Id + "-label");

    private HTMLDivElement Root(HTMLDivElement bar) => bar.Data(Pairs.Of(Pairs.When(Done is null, "indeterminate", ""))).Aria(Pairs.Of(
        ("valuemin", "0"), ("valuemax", Most.ToString(CultureInfo.InvariantCulture)), Pairs.When(Done is not null, "valuenow", Done?.ToString(CultureInfo.InvariantCulture)),
        Pairs.When(Done is not null, "valuetext", Tells.Words), Pairs.When((Children ?? []).Any(static c => c is UiProgressLabel), "labelledby", Tells.LabelId)));

    private Component Scoped(Component drawn) => Context.Provide(Tells)[drawn];
}
