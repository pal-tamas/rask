namespace Rask.Data;

/// <summary>What <c>WhenReferenced&lt;TReferencing&gt;(refs =&gt; …)</c> says of the rows that still point at a deleted one.</summary>
internal interface IReferencingNamer
{
    /// <summary>The entity whose rows it words: <c>Fueling</c>.</summary>
    Type Referencing { get; }

    /// <summary>The sentence for <paramref name="count" /> rows, <paramref name="first" /> the first of them as its read face.</summary>
    string Say(int count, object first);
}
