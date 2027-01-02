namespace Rask.Cli.Commands;

/// <summary>
/// What a container must pass before it takes traffic: running, then answering <see cref="HealthPath"/> (unless the
/// health check is off), then — when set — <see cref="ReadyPath"/>, a deeper readiness probe such as one that opens the
/// database (<c>--ready-path</c>).
/// </summary>
internal readonly record struct ServingCheck(int ContainerPort, bool HealthEnabled, string HealthPath, string? ReadyPath);
