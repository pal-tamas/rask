namespace Rask.Core.Forms;

/// <summary>What an editor tells a form over an operation of any model: what to throw for a record not there as it is first read.</summary>
internal interface IOperationFormGone
{
    /// <summary>What is thrown when the record is not there as the form first reads it; null draws the form's stand-in.</summary>
    Func<Exception>? Gone { get; set; }
}
