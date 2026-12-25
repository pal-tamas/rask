namespace Rask.Core.Diagnostics;

/// <summary>
///     Where one host's framework diagnostics go (<see cref="RaskDiagnostics.UseForHost" />): a singleton of its services,
///     with no sink until the host bridges its logging.
/// </summary>
internal sealed class HostDiagnostics
{
    internal Action<RaskDiagnosticEvent>? Sink { get; set; }
}
