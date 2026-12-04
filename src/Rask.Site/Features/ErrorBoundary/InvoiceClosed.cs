namespace Rask.Site.Features;

/// <summary>
///     One business case, one type: what Rask says is its <see cref="Sentence" />, and its base (<see cref="Conflict" />)
///     is what an endpoint answers — 409.
/// </summary>
public sealed class InvoiceClosed : Conflict
{
    /// <inheritdoc />
    public override string Sentence => "The invoice is already closed.";
}
