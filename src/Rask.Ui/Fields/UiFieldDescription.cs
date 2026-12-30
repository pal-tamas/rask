namespace Rask;

public sealed partial class UiFieldDescription
{
    private protected override string? PartId => FieldScope.Here?.DescriptionId;
}
