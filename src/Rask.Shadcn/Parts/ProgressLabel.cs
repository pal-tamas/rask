namespace Rask.Shadcn;

public sealed partial class UiProgressLabel
{
    private protected override string? PartId => ProgressScope.Here?.LabelId;
}
