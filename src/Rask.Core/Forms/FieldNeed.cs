namespace Rask.Core.Forms;

// What a field needs of the reader, as RequiredFields answers it.
internal enum FieldNeed
{
    // It may be left empty.
    None,

    // It must be filled, and the control's own check says so of an empty value (RequiredValue).
    Filled,

    // It must be filled, and a rule of its own says so: a [Required] the DataAnnotations validator asks, or one a
    // validation library states. The control's check stays out of its way, so the field says that rule's sentence.
    SaidByItsRule,
}
