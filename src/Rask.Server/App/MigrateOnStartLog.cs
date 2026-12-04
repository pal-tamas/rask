using Microsoft.Extensions.Logging;

namespace Rask;

// Source-generated rather than LogWarning/LogInformation: no argument array is built when the level is off (CA1848/CA1873).
internal static partial class MigrateOnStartLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message =
        "{Context} has no migrations yet, so the database was left as it is. Create the first one with "
        + "`rask db add Init`, then apply it with `rask db migrate` (in Development the app applies it as it starts).")]
    public static partial void NoMigrations(ILogger logger, string context);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} migration(s) to the database: {Migrations}")]
    public static partial void Applying(ILogger logger, int count, string migrations);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ran the data steps of migration {Migration}.")]
    public static partial void RanDataSteps(ILogger logger, string migration);
}
