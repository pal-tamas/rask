using System.Linq.Expressions;
using Rask.Values;

namespace Rask;

/// <summary>
///     The members a datetime picker binds beside a <c>DateTime</c>, each read as its moment in UTC and written in its own
///     type (<see cref="UiHeldMember{TMember, T}" />): a <see cref="Values.Moment" /> value object, made through its
///     generated <c>TryCreate</c>, so every rule it declares is asked of the moment picked.
/// </summary>
internal static class UiMomentMembers
{
    /// <summary>A <see cref="Values.Moment" /> value object, made at the moment picked; emptied, it is null.</summary>
    internal static UiHeldMember<TMoment, DateTime> Moment<TMoment>(Expression<Func<TMoment?>> bind)
        where TMoment : Values.Moment =>
        new(bind, static held => held?.Utc.UtcDateTime, static (_, utc) => UiMadeValue.Make<TMoment>(utc), holdsNone: true,
            moments: UiMadeValue.Rules<TMoment>() is MomentRules rules ? (rules.NotBefore, Latest(rules.NotAfter, rules.NotAfterNow)) : default);

    // The latest moment declared, or now where that is sooner and the rules say no later than now.
    private static DateTime? Latest(DateTime? declared, bool notAfterNow)
    {
        var now = Clock.Now.UtcDateTime;
        return notAfterNow && (declared is not { } latest || now < latest) ? now : declared;
    }
}
