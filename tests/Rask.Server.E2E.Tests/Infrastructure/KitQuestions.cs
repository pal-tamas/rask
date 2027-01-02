using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask.Server.E2E.Tests.Infrastructure;

/// <summary>The dialogs of both questions, drawn by the host after the app, as in an app whose stylesheet imports the kit.</summary>
/// <remarks>Such an app's assembly says so (Rask.Ui's targets write it). This assembly has pages with and without them, so a host is told.</remarks>
internal static class KitQuestions
{
    internal static void Drawn(IServiceCollection services)
    {
        RuntimeHelpers.RunModuleConstructor(typeof(Ui).Module.ModuleHandle);
        services.AddSingleton(new RaskDocumentDefaults(null, drawsQuestions: true));
    }
}
