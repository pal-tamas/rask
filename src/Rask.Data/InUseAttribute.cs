namespace Rask.Data;

/// <summary>
///     What deleting a row of this type says when a row still refers to it — the attribute form of
///     <c>b.WhenReferenced("…")</c>: <c>[InUse("A tartály még használatban van.")]</c>.
/// </summary>
/// <remarks>
///     A delete the database refuses says something with no attribute at all: a sentence of the two types' names, "The driver
///     cannot be deleted: a delivery note refers to it." ("A sofőr nem törölhető, mert menetlevél hivatkozik rá."), the
///     referring type read off the foreign key that refused. Give a sentence here only to say something else; a relationship's
///     own <c>OnDelete(behavior, "…")</c> still wins for that relationship.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class InUseAttribute : Attribute
{
    /// <summary>In use, said in the sentence of the two types' names — what a refused delete says anyway.</summary>
    public InUseAttribute()
    {
    }

    /// <summary>In use, said in <paramref name="message" />.</summary>
    /// <param name="message">What to tell the person whose delete was refused. Shown as written.</param>
    public InUseAttribute(string message) => Message = message;

    /// <summary>The sentence, or null for the one of the two types' names.</summary>
    public string? Message { get; }
}
