namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Sheet</c>: a panel that comes in from the side of the screen.</para>
///     <para><b>A form in it</b></para>
///     <para>The form is a column as high as the sheet leaves it, its fields scroll, and the footer stays at the foot: the classes say so, where they work.</para>
///     <code><![CDATA[
/// public sealed class SupplierRequest
/// {
///     public string Name { get; set; } = "";
/// }
///
/// public sealed partial class SupplierSheet : Component
/// {
///     private readonly SupplierRequest _supplier = new() { Name = "Harbour Tea" };
///
///     protected override Component? Render() =>
///         Ui.Sheet[
///             Ui.SheetTrigger[Ui.Button["Change"]],
///             Ui.SheetContent[
///                 Ui.SheetHeader[Ui.SheetTitle["Change supplier"]],
///                 Form.Model(_supplier).OnSubmit(Save).Class("flex min-h-0 flex-1 flex-col")[
///                     Ui.FieldGroup.Class("min-h-0 flex-1 overflow-y-auto px-4")[Ui.Field.Bind(() => _supplier.Name)],
///                     Ui.SheetFooter[Ui.Button.Submit["Save"], Ui.SheetClose[Ui.Button.Outline["Cancel"]]]]]];
///
///     private static Task Save(SupplierRequest supplier) => Task.CompletedTask;
/// }
///     ]]></code>
/// </remarks>
public sealed partial class UiSheet : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiSheetContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.SheetContent[children];
}
