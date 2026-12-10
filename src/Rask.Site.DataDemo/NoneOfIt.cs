namespace Rask.Site.DataDemo;

/// <summary>A line of no items, refused by the verb that was handed it — and told under that line's row.</summary>
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class NoneOfIt : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Order.Nothing;
}
#pragma warning restore RCS1194
