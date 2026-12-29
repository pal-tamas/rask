using System.ComponentModel;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Rask.Values;

/// <summary>
///     What a rule of a save refuses, said at the field it is about. An aggregate and each of its parts may have rules; every save asks
///     them all, and a form shows them as its fields are left.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Override</term><description>Asked</description></listheader>
///         <item><term><c>Saving()</c></term><description>at every save that keeps the row</description></item>
///         <item><term><c>Creating()</c></term><description>when the row is new</description></item>
///         <item><term><c>Updating(changed)</c></term><description>when a stored row changes; <c>changed.Has(() => Title)</c> says whether that did, <c>changed.Was(() => Title)</c> what it was</description></item>
///         <item><term><c>Deleting()</c></term><description>before the row goes</description></item>
///     </list>
///     <para>
///         They are asynchronous, so a rule may ask the database. One that a value answers alone belongs in its
///         <see href="https://rask.sh/docs/guides/value-objects/">value object</see>, and one of a single step in that step, as a
///         <see href="https://rask.sh/docs/guides/refusals/">refusal</see>.
///     </para>
///     <para><b>Where it is shown</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>Shown</description></listheader>
///         <item><term><c>Problem.At(Lines, "…")</c>, <c>Problem.At(() => Title, "…")</c></term><description>under that field</description></item>
///         <item><term><c>Problem.Whole("…")</c></term><description>over the whole form, or at the part's row</description></item>
///         <item><term><c>Problem.When(() => Sent, "…")</c></term><description>over the form, only when it is so</description></item>
///     </list>
///     <para><b>Closed by another row</b></para>
///     <para>
///         A note of a closed month stays as it is: <c>b.LockedBy(n => n.Period, (Period p) => p.Closed, "The month is closed.")</c>
///         in <c>Configure</c>. The parent is read in the save itself, so a month closed at the same moment counts.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Checking in the page before the save. The next page, a job and an import do not know of it; a rule here holds for them all.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record TripTitle(string Value) : Text(Value, MaxLength: 80);
/// public sealed partial record City(string Value) : Text(Value, MaxLength: 80);
///
/// public sealed partial class Trip : Aggregate<TripId>
/// {
///     public TripTitle Title { get; private set; }
///     public bool Booked { get; private set; }
///     public HasMany<Stop> Stops { get; } = [];
///
///     public static Task<Trip> Create(CreateRequest r) => Create<Trip>(r);
///
///     public void Update(UpdateRequest r) => base.Update(r);
///
///     public new void Delete() => base.Delete();
///
///     public void Book() => Booked = true;
///
///     protected override async IAsyncEnumerable<Problem> Saving()
///     {
///         if (Booked && Stops.Count == 0)
///         {
///             yield return Problem.At(Stops, "A booked trip needs a stop.");
///         }
///
///         if (await Trip.Any(t => t.Title == Title && t.Id != Id && t.Booked))
///         {
///             yield return Problem.At(() => Title, "Another booked trip has this title.");
///         }
///     }
///
///     protected override async IAsyncEnumerable<Problem> Deleting()
///     {
///         yield return Problem.When(() => Booked, "A booked trip stays.");
///     }
/// }
///
/// public sealed partial class Stop : Entity<StopId>
/// {
///     public City City { get; private set; }
/// }
///     ]]></code>
/// </example>
/// <page address="rules" title="Rules of a save" group="Data" description="Rules an aggregate and its parts are asked at every save: what they refuse is said at the field it is about, in the form and in an answer over HTTP." order="4" steps="none" members="Problem" search="Business rules in EF Core: checked at every save" />
/// <param name="Field">The field it is about, or null for the whole.</param>
/// <param name="Message">What the person is told.</param>
public readonly record struct Problem(string? Field, string Message)
{
    /// <summary>A problem shown under the member it names: <c>Problem.At(Quantity, "Both or neither.")</c>.</summary>
    /// <typeparam name="T">The member's type.</typeparam>
    /// <param name="member">The member, written as it is read; only its name is kept.</param>
    /// <param name="message">What the person is told.</param>
    /// <param name="field">Filled in by the compiler from <paramref name="member" />; never passed.</param>
    /// <returns>The problem, under the member's name.</returns>
#pragma warning disable IDE0060, RCS1163 // `member` is read only for its CallerArgumentExpression: the name it is written as
    public static Problem At<T>(T member, string message, [CallerArgumentExpression(nameof(member))] string field = "") =>
        new(MemberName(field), message);
#pragma warning restore IDE0060, RCS1163

    /// <summary>
    ///     A problem shown under a member deep inside a list the value holds, its positions evaluated:
    ///     <c>Problem.At(() =&gt; Wells[i].Companies[j].DbId, "Not this partner's.")</c> is under
    ///     <c>Wells[2].Companies[0].DbId</c>, the path a form shows that row's field at.
    /// </summary>
    /// <typeparam name="T">The member's type.</typeparam>
    /// <param name="member">The member, as a chain of members and indexers; read only for its path.</param>
    /// <param name="message">What the person is told.</param>
    /// <returns>The problem, under that path.</returns>
    /// <exception cref="ArgumentException"><paramref name="member" /> is not a chain of members and indexers.</exception>
    public static Problem At<T>(Expression<Func<T>> member, string message)
    {
        ArgumentNullException.ThrowIfNull(member);
        return new(FieldPath.PathOf(member), message);
    }

    /// <summary>
    ///     The condition the problem holds under, or <see langword="null" /> for one that always holds: what
    ///     <see cref="When" /> carries.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Expression<Func<bool>>? Condition { get; init; }

    /// <summary>A problem about the value as a whole, shown under the field the value came from.</summary>
    /// <param name="message">What the person is told.</param>
    /// <returns>The problem, under no member.</returns>
    public static Problem Whole(string message) => new(null, message);

    /// <summary>
    ///     A problem about the whole that holds only while <paramref name="condition" /> does, stated as a condition of the
    ///     members rather than an <c>if</c>: <c>yield return Problem.When(() =&gt; HeldBy != null, "A filed return holds it.");</c>
    /// </summary>
    /// <param name="condition">The condition, over the members of the value or aggregate yielding it: <c>() =&gt; HeldBy != null</c>.</param>
    /// <param name="message">What the person is told.</param>
    /// <returns>The problem, under no member, carrying its condition.</returns>
    /// <remarks>
    ///     Asked of the one value or aggregate whose rules yield it, as an <c>if</c> would be. An aggregate's
    ///     <c>Deleting()</c> made of nothing else can be asked of many rows at once, in SQL: the delete of a parent
    ///     counts its dependents that would refuse in one query instead of loading each.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is blank.</exception>
    public static Problem When(Expression<Func<bool>> condition, string message)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new Problem(null, message) { Condition = condition };
    }

    /// <summary>Whether the problem holds: always, or while its <see cref="Condition" /> does.</summary>
    /// <returns><see langword="true" /> when it is a problem now.</returns>
    /// <remarks>Interpreted, not compiled: a condition is asked once, of one value, and a compile costs more than the asking.</remarks>
    public bool Holds() => Condition is null || Condition.Compile(preferInterpretation: true)();

    // `this.End` and `End` are the same member; an empty expression names none.
    internal static string? MemberName(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var name = expression.Trim();
        return name.StartsWith("this.", StringComparison.Ordinal) ? name[5..] : name;
    }
}
