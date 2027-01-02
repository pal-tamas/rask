namespace Rask.Server.Forms;

/// <summary>Why a posted form's sealed field was not taken. For the log: the reader is told one sentence for all of them.</summary>
internal enum StampRefusal
{
    None,
    Missing,
    Unreadable,
    AnotherReader,
}
