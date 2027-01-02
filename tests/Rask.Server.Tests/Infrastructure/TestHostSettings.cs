using System.Runtime.CompilerServices;

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     Where the database of an app under test is: these hosts run in Production, as one does with no environment named,
///     and an app is told everywhere but in Development.
/// </summary>
internal static class TestHostSettings
{
    internal const string Database = "Rask__ConnectionStrings__App";

#pragma warning disable CA2255 // a test assembly: nothing else runs before its first host
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Tell() => Environment.SetEnvironmentVariable(Database, "Data Source=app.db");
}
