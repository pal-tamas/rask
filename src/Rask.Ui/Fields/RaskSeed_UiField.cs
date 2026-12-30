namespace Rask;

/// <summary>The step of a field the generator writes only once another step is taken: its <c>data-*</c>, as pairs.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiField
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiField.Data" />
    public UiField Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiField)this).Data(pairs);
}
