namespace Rask.Site.DataDemo;

/// <summary>Any change to an order that has shipped.</summary>
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class AlreadyShipped : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Order.Closed;
}
#pragma warning restore RCS1194
