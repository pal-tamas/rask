namespace Rask.Core.Forms;

// What a field needs of the reader, as RequiredFields answers it.
internal enum FieldNeed
{
    // It may be left empty.
    None,

    // It must be filled, and the control's own check says so of an empty value (RequiredValue).
    Filled,
}
