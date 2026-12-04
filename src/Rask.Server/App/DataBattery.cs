namespace Rask;

/// <summary>
/// The database battery: <c>c.Data.Off()</c> like every other.
/// </summary>
/// <remarks>
/// Its migrations are applied by <c>rask db migrate</c> — a step of its own in <c>rask deploy</c> — and checked as the
/// app starts; in Development the start applies them itself (<see cref="RaskAppOptions.MigrateOnStart" />).
/// </remarks>
public sealed class DataBattery : Battery
{
    internal DataBattery()
    {
    }
}
