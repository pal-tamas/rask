using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask;

/// <summary>Tells <see cref="RaskAppDbContext" /> which batteries are on.</summary>
internal static class BatteryTablesDbContextOptionsExtensions
{
    internal static DbContextOptionsBuilder WithBatteryTables(this DbContextOptionsBuilder builder, BatteryTables tables)
    {
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new BatteryTablesExtension(tables));
        return builder;
    }

    /// <summary>The battery tables an app with <paramref name="options" /> uses, on <paramref name="provider" />.</summary>
    /// <remarks>The log keeps a file of its own on SQLite, so only a server database maps its table.</remarks>
    internal static BatteryTables BatteryTablesFor(RaskAppOptions options, RaskDatabaseProvider provider)
    {
        var tables = BatteryTables.None;
        tables |= BatteryTables.Auth; // always on: AddRaskAuth() maps nothing for an app with no user type
        tables |= BatteryTables.Cache; // always on: it needs nothing but the database
        tables |= BatteryTables.Jobs; // always on: the queue every other battery's housekeeping runs on
        tables |= BatteryTables.Mail; // always on: the queue every account email goes out through
        tables |= BatteryTables.Storage; // always on: a bucket without its keys keeps the files on disk
        tables |= BatteryTables.Push; // always on: the subscriptions work before any VAPID key exists
        tables |= options.Logs.Enabled && provider != RaskDatabaseProvider.Sqlite ? BatteryTables.Logs : BatteryTables.None;
        return tables;
    }
}
