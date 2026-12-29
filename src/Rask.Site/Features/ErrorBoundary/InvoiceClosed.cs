namespace Rask.Site.Features;

/// <summary>
///     One business case, one type: what Rask says is its <see cref="Sentence" />, and its base (<see cref="Conflict" />)
///     is what an endpoint answers — 409.
/// </summary>
#pragma warning disable CA1710, S3376 // an app's case is named for what happened, not "…Exception" (https://rask.sh/docs/guides/domain/)
#pragma warning disable RCS1194 // built with no message: its Sentence is what it says
public sealed class InvoiceClosed : Conflict
#pragma warning restore RCS1194
#pragma warning restore CA1710, S3376
{
    /// <inheritdoc />
    public override string Sentence => "The invoice is already closed.";
}
