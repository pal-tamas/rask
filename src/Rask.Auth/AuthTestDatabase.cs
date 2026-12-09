using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Authentication;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// The accounts in a <c>TestDatabase</c>: once its model maps the account tables (a RaskApp's context does), an app's unit
/// test calls <c>Accounts.Create</c>, <c>await User.SignIn(name, password)</c>, <c>User.ActInTenant(id)</c> and
/// <c>User.SignOut()</c> as its pages do, rather than being told the battery is not running.
/// </summary>
/// <remarks>
/// The battery is the app's own — <c>AddRaskAuth</c>, with the <c>Rask:Auth</c> settings of the <c>appsettings.json</c>
/// (and <c>appsettings.Test.json</c>) beside the tests and the environment's <c>Rask__Auth__…</c> — on the test database's
/// clock, so <c>Clock.Fake</c> or the <c>timeProvider</c> a test hands <c>TestDatabase.Start</c> moves its throttle, its
/// session expiry and its <c>ExpireDailyAt</c>. Only the browser is the test's: a sign-in starts its session row and signs
/// the test in as it. A bearer key the tests cannot see turns bearer off, as Development does, rather than refusing.
/// </remarks>
internal static class AuthTestDatabase
{
    /// <summary>The environment whose appsettings file a test reads over the base one, as <c>Rendered.Visit</c> boots the app in.</summary>
    private const string TestEnvironment = "Test";

    /// <summary>Runs when this assembly is first used — by a model that maps the account tables, before its test database wires.</summary>
    // CA2255 warns that a module initializer in a library surprises its consumer. Here it is the mechanism, as for the job
    // queue's (JobsTestDatabase): Rask.Data cannot reference this assembly to ask for its accounts.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => TestDatabaseBatteries.Add(new Battery());

    /// <summary>Adds the app's accounts to a test database's <paramref name="services" />.</summary>
    internal static void Add<TContext, TUser, TKey>(IServiceCollection services)
        where TContext : DbContext
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        // The app's settings, read where the tests run; a test that registers its own IConfiguration is read instead.
        services.TryAddSingleton<IConfiguration>(static _ => new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{TestEnvironment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build());

        services.AddRaskAuth<TContext, TUser, TKey>();
        services.AddOptions<AuthOptions>().PostConfigure(static options =>
        {
            if (options.Bearer && BearerTokens.Reject(options) is not null)
            {
                options.Bearer = false;
            }
        });

        // The test is the browser: who signed in is kept in the database's services, where the principal is read.
        services.TryAddSingleton<TestSignedIn>();
        services.Replace(ServiceDescriptor.Singleton<IPrincipalSource>(static sp => sp.GetRequiredService<TestSignedIn>()));
        services.Replace(ServiceDescriptor.Scoped<IAuth, TestDatabaseAuth<TUser, TKey>>());
    }

    private sealed class Battery : ITestDatabaseBattery
    {
        public void Wire<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(
            IServiceCollection services, IModel model, TestDatabaseFakes fakes)
            where TContext : DbContext
        {
            if (AuthUser.Binding is { } binding
                && model.FindEntityType(typeof(Session)) is not null
                && model.FindEntityType(binding.UserType) is not null)
            {
                binding.AddForTests<TContext>(services);
            }
        }
    }
}
