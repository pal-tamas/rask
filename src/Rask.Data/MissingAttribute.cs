namespace Rask.Data;

/// <summary>
///     What a save says when a reference names a row that is not there — none at all, or another tenant's — in place of the
///     default "No such vehicle.": on a <c>BelongsTo</c>, the attribute form of <c>b.Reference(x =&gt; x.Vehicle).WhenMissing("…")</c>;
///     on a class, of <c>b.WhenMissing("…")</c>, for every reference to it that says none of its own.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class MissingAttribute : Attribute
{
    /// <summary>Missing, said in <paramref name="message" />.</summary>
    /// <param name="message">What to tell the person who chose the row, under the reference's field. Shown as written.</param>
    public MissingAttribute(string message) => Message = message;

    /// <summary>The sentence.</summary>
    public string Message { get; }
}
