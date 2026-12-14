namespace Rask.Data;

/// <summary>
/// Retired: it made a form model of every stored property, which is made no more ([RASK207]). A form is an entry's —
/// <c>Form.For(X.Create)</c>, <c>Form.For(X.Update, id)</c> — and an aggregate that writes no Create or Update gets one
/// generated from what it stores; its edit is its own public <c>Update(…)</c>.
/// </summary>
public interface IHasForm : IHasCreateForm, IHasUpdateForm;
