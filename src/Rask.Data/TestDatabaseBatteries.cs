using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>The batteries that announced themselves, each once.</summary>
internal static class TestDatabaseBatteries
{
    private static ImmutableArray<ITestDatabaseBattery> _all = [];

    public static ImmutableArray<ITestDatabaseBattery> All => _all;

    /// <summary>Has every battery with a fake announce itself, of those the test's app references: a RaskApp has them all.</summary>
    /// <remarks>
    ///     By name, as Rask.Data references none of them, and before the first save: nothing else has touched one yet when
    ///     the model maps no table of its own, and a listener that forgets a cached list is compiled only as it runs. The
    ///     outbox and the accounts need no call: they matter to a model that maps their tables, which loads them.
    /// </remarks>
    public static void Load()
    {
        Announce(Type.GetType("Rask.Caching.CacheTestDatabase, Rask.Cache"));
        Announce(Type.GetType("Rask.Jobs.JobsTestDatabase, Rask.Jobs"));
        Announce(Type.GetType("Rask.Mailing.MailTestDatabase, Rask.Mail"));
        Announce(Type.GetType("Rask.WebPush.PushTestDatabase, Rask.WebPush"));
        Announce(Type.GetType("Rask.Storage.FilesTestDatabase, Rask.Storage"));
    }

    private static void Announce(Type? battery)
    {
        if (battery is not null)
        {
            RuntimeHelpers.RunModuleConstructor(battery.Module.ModuleHandle);
        }
    }

    /// <summary>Adds <paramref name="battery" />, unless one of its type already is.</summary>
    public static void Add(ITestDatabaseBattery battery) =>
        ImmutableInterlocked.Update(ref _all, static (all, added) =>
            all.Any(b => b.GetType() == added.GetType()) ? all : all.Add(added), battery);
}
