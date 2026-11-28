using Rask.Values;

namespace Rask.Testing;

/// <summary>A moment a <see cref="Moment" /> accepts: its earliest, or now (UTC) within its latest.</summary>
internal static class MomentSample
{
    public static DateTime For(MomentRules rules)
    {
        var now = Clock.Now.UtcDateTime;
        var latest = rules.NotAfter;
        if (rules.NotAfterNow && (latest is not { } declared || now < declared))
        {
            latest = now;
        }

        return rules.NotBefore ?? latest ?? now;
    }
}
