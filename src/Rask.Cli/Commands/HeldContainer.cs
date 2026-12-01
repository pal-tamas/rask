namespace Rask.Cli.Commands;

/// <summary>
/// The running version, stopped and set aside under <see cref="Name"/> while an exclusive migration runs and the new
/// version proves itself: never removed before the new one is healthy, and started again as <see cref="Original"/> —
/// the name the proxy routes to — when the migration did not commit.
/// </summary>
internal readonly record struct HeldContainer(string Original, string Name);
