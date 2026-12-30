namespace Rask.Data;

/// <summary>
///     The one row of another entity that names this one — a file's content: the key sits on the other side, a reference
///     to this entity that a unique index covers. Read, never written from here.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class TransactionFile : Aggregate&lt;TransactionFileId&gt;
/// {
///     public HasOne&lt;TransactionFileContent&gt; Content { get; }
/// }
///
/// fileRead.Content?.Bytes                                              // the read face's single navigation
/// await TransactionFile.Where(f =&gt; f.Content == null).Select(f =&gt; f.Name);
///     </code>
///     <para>
///         It holds nothing and adds no column, and a save never writes it: the content names the file by its own
///         <c>BelongsTo&lt;TransactionFile&gt;</c>, and that reference — covered by a unique index alone, so one content at
///         most names a file — is the path the build reads it through. So is a list of references one row at most may name it in,
///         <c>b.Reference(m =&gt; m.Lamps).Unique()</c>: a lamp's <c>HasOne&lt;Mast&gt;</c>. No such reference, or two, is RASK302.
///     </para>
///     <para>
///         The read face carries it as the target's read face, nullable — <c>TransactionFileRead.Content</c> is a
///         <c>TransactionFileContentRead?</c> — loaded with <c>Include(f =&gt; f.Content)</c> and read in a <c>Where</c>,
///         <c>Select</c> or <c>OrderBy</c> as the join it stands for. Declared <c>{ get; }</c>: a setter is RASK302.
///     </para>
/// </remarks>
/// <typeparam name="TTarget">The entity of which one row at most names this one.</typeparam>
public readonly struct HasOne<TTarget> : IEquatable<HasOne<TTarget>>
    where TTarget : class, IEntity
{
    /// <summary>Every <c>HasOne</c> of one target is the same: it holds nothing.</summary>
    /// <param name="left">One.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(HasOne<TTarget> left, HasOne<TTarget> right) => left.Equals(right);

    /// <summary>Never true: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(HasOne<TTarget> left, HasOne<TTarget> right) => !left.Equals(right);

    /// <summary>True: a <c>HasOne</c> holds nothing to tell two apart.</summary>
    /// <param name="other">The other.</param>
    public bool Equals(HasOne<TTarget> other) => true;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is HasOne<TTarget>;

    /// <inheritdoc />
    public override int GetHashCode() => 0;

    /// <summary>The target's name: <c>HasOne TransactionFileContent</c>.</summary>
    public override string ToString() => "HasOne " + typeof(TTarget).Name;
}
