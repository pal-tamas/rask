namespace Rask.Core.Forms;

// A form that asks before the reader leaves it (`ConfirmLeave`), as ReaderEdits knows the one a control is drawn in.
internal interface IGuardedForm
{
    /// <summary>The reader changed a value in a control under this form that the browser raised no event for.</summary>
    void NoteReaderEdit();

    /// <summary>
    ///     The reader chose <paramref name="after" /> for a member the control binds, which held <paramref name="before" />:
    ///     a change only while it differs from what the form opened with.
    /// </summary>
    void NoteReaderEdit(object target, string member, object? before, object? after);
}
