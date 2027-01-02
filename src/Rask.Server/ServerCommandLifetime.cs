using System.Runtime.CompilerServices;
using Microsoft.Extensions.Hosting;
using Rask.Core.Querying;

namespace Rask.Server;

/// <summary>A component's command on a server runs until the app stops, whatever its page does meanwhile.</summary>
internal static class ServerCommandLifetime
{
    // CA2255 warns that a module initializer in a library surprises its consumer. It assigns one hook Rask.Core reads
    // when a command is sent, which nothing an app calls could set before its first page sends one.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() =>
        CommandToken.AppStopped = static services =>
            services?.GetService(typeof(IHostApplicationLifetime)) is IHostApplicationLifetime host ? host.ApplicationStopped : null;
}
