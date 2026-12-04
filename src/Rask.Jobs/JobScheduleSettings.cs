namespace Rask.Background;

/// <summary>
///     What <c>Rask:Jobs:&lt;JobName&gt;</c> says of one scheduled job, over its attribute: <c>Every</c>, <c>At</c> (daily) or
///     <c>Off</c>. Read at start.
/// </summary>
internal sealed class JobScheduleSettings
{
    public TimeSpan? Every { get; set; }

    public TimeOnly? At { get; set; }

    public bool Off { get; set; }
}
