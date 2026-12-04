using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask;

/// <summary>
///     A hand-wired host's way to answer <c>dotnet App.dll rask …</c> (<see cref="AppCommand" />) as a <see cref="RaskApp" />
///     does: the host's lifetime, which the host waits on before it starts ANY hosted service or the web server, runs the
///     command instead and ends the process with its exit code — so nothing of the app starts, and no migration applies.
/// </summary>
/// <remarks>
///     <para>
///         Without it a hand-wired host ignores the words (<c>WebApplication.CreateBuilder(args)</c> reads no bare word),
///         starts its server and — with <c>OwnsSchema()</c> — checks or migrates its database: <c>rask deploy</c>'s one-off <c>rask db pending</c>
///         then applied an exclusive migration beside the running version instead of telling the deploy to stop it first.
///     </para>
///     <para>
///         Registered by <c>AddRask()</c> and <c>AddRaskData(…).OwnsSchema()</c>, around the lifetime the host builder
///         registered (the console's). A <see cref="RaskApp" /> runs its commands without starting its host, so it never
///         reaches this.
///     </para>
/// </remarks>
internal sealed class AppCommandLifetime(
    IHostLifetime inner, IServiceProvider services, Func<IReadOnlyList<string>> args, Action<int> exit) : IHostLifetime
{
    /// <summary>Runs the command the process was started with, if it was, and ends the process; else waits as the host's lifetime does.</summary>
    public async Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        var command = args();
        if (!AppCommand.Names(command))
        {
            await inner.WaitForStartAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var code = await AppCommand.RunAsync(services, command, Console.Out, Console.Error, cancellationToken).ConfigureAwait(false);
        await Console.Out.FlushAsync(cancellationToken).ConfigureAwait(false);
        await Console.Error.FlushAsync(cancellationToken).ConfigureAwait(false);
        exit(code);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => inner.StopAsync(cancellationToken);

    /// <summary>
    ///     Puts the command lifetime around the host lifetime <paramref name="services" /> holds — once, and only when there
    ///     is one to put it around.
    /// </summary>
    internal static void Register(IServiceCollection services)
    {
        var at = LastIndexOf(services, typeof(IHostLifetime));
        if (at < 0 || services[at].ImplementationFactory?.Target is Wrap)
        {
            return;
        }

        services[at] = ServiceDescriptor.Singleton<IHostLifetime>(new Wrap(services[at]).Create);
    }

    private static int LastIndexOf(IServiceCollection services, Type type)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == type && !services[i].IsKeyedService)
            {
                return i;
            }
        }

        return -1;
    }

    // The lifetime the host builder registered, wrapped — and recognised as such, so AddRask and OwnsSchema together wrap it once.
    private sealed class Wrap(ServiceDescriptor wrapped)
    {
        public AppCommandLifetime Create(IServiceProvider sp) => new(Inner(sp), sp, ProcessArguments, ExitProcess);

        // The words after the program: `rask db pending` of `dotnet App.dll rask db pending`.
        private static string[] ProcessArguments() => [.. Environment.GetCommandLineArgs().Skip(1)];

        // The host was started as a one-off command: its answer is the exit code, and nothing of the host may start after
        // it. Throwing instead would end it as a crash, and returning would start the server.
#pragma warning disable RS0030 // The process ends here by design: a one-off command's host must not go on to start.
        private static void ExitProcess(int code) => Environment.Exit(code);
#pragma warning restore RS0030

        private IHostLifetime Inner(IServiceProvider sp) =>
            (IHostLifetime)(wrapped.ImplementationInstance
                            ?? wrapped.ImplementationFactory?.Invoke(sp)
                            ?? ActivatorUtilities.CreateInstance(sp, wrapped.ImplementationType!));
    }
}
