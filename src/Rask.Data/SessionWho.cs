using System.Runtime.CompilerServices;
using System.Security.Claims;

namespace Rask.Data;

/// <summary>
///     Tells Rask.Wire who the work in flight is done for — the explicit tenant scope, <c>Current.UseUser</c> and
///     <c>Current.UsePrincipal</c> — so a live session makes every render it is asked for as the session it is, never
///     as the flow that asked (<see cref="SpawnedWork.StartFor{TState}" />).
/// </summary>
/// <remarks>
///     A save anywhere outdates the queries of every open page, and its notice runs in the saver's flow: a job inside
///     <c>Tenant.Use(other)</c> or <c>Tenant.Across()</c>, as the user that enqueued it. Those scopes win over the
///     session's own principal, so a render made in that flow read another tenant's rows, or every tenant's, into the
///     page of a session that never asked for them.
/// </remarks>
internal static class SessionWho
{
    // CA2255 warns that a module initializer in a library surprises its consumer. It assigns two hooks Rask.Wire reads
    // when a session begins and renders, which nothing an app calls could set before its first page opens.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register()
    {
        SpawnedWork.Who = Held;
        SpawnedWork.ActAs = ActAs;
    }

    private static object? Held()
    {
        var tenant = TenantInFlight.Held;
        var user = CurrentUser.HeldUser;
        var principal = CurrentUser.ExplicitPrincipal;
        return tenant is null && user is null && principal is null ? null : new Who(tenant, user, principal);
    }

    private static IDisposable? ActAs(object? held)
    {
        var who = held as Who;
        var tenant = TenantInFlight.ActAs(who?.Tenant);
        var user = CurrentUser.ActAs(who?.User, who?.Principal);
        if (tenant is null)
        {
            return user;
        }

        return user is null ? tenant : new Both(user, tenant);
    }

    private sealed record Who(object? Tenant, object? User, ClaimsPrincipal? Principal);

    // The user's scope opened last, so it closes first.
    private sealed class Both(IDisposable user, IDisposable tenant) : IDisposable
    {
        public void Dispose()
        {
            user.Dispose();
            tenant.Dispose();
        }
    }
}
