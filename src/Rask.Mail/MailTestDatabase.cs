using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Mailing;

/// <summary>
///     The mail battery in a <c>TestDatabase</c>: its fake, so a save handler's <c>Mail.Send</c> is recorded rather than
///     thrown for want of a host — <c>database.Mail.Sent().To("ann@x.io").Once()</c>.
/// </summary>
public static class MailTestDatabase
{
    extension(TestDatabase database)
    {
        /// <summary>
        ///     The mail fake this database stands in for the battery with: every email the test's code sent, to ask about.
        /// </summary>
        /// <exception cref="InvalidOperationException">The test registered its own.</exception>
        public MailFake Mail =>
            database.Fakes.Required<MailFake>("mail", "Mail.Fake()");
    }

    /// <summary>Runs as the first test database of the process starts (<c>TestDatabaseBatteries.Load</c>).</summary>
    // CA2255 warns that a module initializer in a library surprises its consumer. Here it is the mechanism, as for the
    // outbox's (OutboxTestDatabase): Rask.Data cannot reference this assembly to ask for its fake.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => TestDatabaseBatteries.Add(new Battery());

    private sealed class Battery : ITestDatabaseBattery
    {
        public void Wire<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(
            IServiceCollection services, IModel model, TestDatabaseFakes fakes)
            where TContext : DbContext
        {
            fakes.Use<IMail, MailFake>(global::Rask.Mailing.Mail.Faked.Value as MailFake, static () => new MailFake());
        }
    }
}
