namespace Rask.Dashboard.Panels;

/// <summary>
/// A battery that is always on, and whether it has what it needs to do its work: the system page lists the ones that
/// wait on a setting as <b>not configured</b>, naming it.
/// </summary>
/// <remarks>
/// A RaskApp wires every battery whether or not its external piece is set up — an SMTP server, a bucket's keys, a VAPID
/// pair — so a fresh clone starts. A battery without its piece stays inert, and this is where the operator sees which
/// ones are.
/// <para>
/// Registered as a singleton per battery — <c>services.AddSingleton(new BatteryStatus("Mail", null))</c> — which a
/// RaskApp does for its own; a host wired by hand may report its batteries the same way.
/// </para>
/// </remarks>
/// <param name="Battery">The battery's name, as <c>RaskAppOptions</c> spells it: <c>Mail</c>, <c>Push</c>.</param>
/// <param name="Missing">What it waits on, naming the setting; <c>null</c> when it is configured.</param>
public sealed record BatteryStatus(string Battery, string? Missing)
{
    /// <summary>Whether the battery has what it needs.</summary>
    public bool Configured => Missing is null;
}
