namespace Rask.Data;

/// <inheritdoc />
/// <typeparam name="TReferencing">The entity whose rows it words.</typeparam>
internal sealed class ReferencingNamer<TReferencing>(Func<ReferencingRows<TReferencing>, string> message) : IReferencingNamer
    where TReferencing : class
{
    public Type Referencing => typeof(TReferencing);

    public string Say(int count, object first) => message(new ReferencingRows<TReferencing>(count, first));
}
