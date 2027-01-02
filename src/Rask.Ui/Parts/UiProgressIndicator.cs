namespace Rask;

public sealed partial class UiProgressIndicator
{
    private protected override string? PartStyle => ProgressScope.Here?.Width;
}
