using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Authorization;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
///     Who may write an aggregate, as its <c>[Authorize]</c> says it: each write's rule, told at start-up by the code
///     generated beside its entries (<see cref="OperationRules" />), asked by every write — the entries, and the writes
///     that are no entry: <c>Save()</c>, <c>X.Create(x)</c>, <c>X.Update(id, x =&gt; …)</c>, <c>X.Delete(id)</c>.
/// </summary>
/// <remarks>
///     <para>
///         Asked in two halves. The roles and the sign-in need the principal alone, so they are asked before anything is
///         read (<see cref="DemandNow(Type, object?, string)" />). A policy is ASP.NET's, asked of the aggregate itself —
///         <c>IAuthorizationService.AuthorizeAsync(user, aggregate, policy)</c> — so it is asked once the aggregate is in
///         hand: loaded, built, or the one being saved (<see cref="Demand(Type, object, string, CancellationToken)" />).
///     </para>
///     <para>
///         An entry asks its own rule and then admits the aggregate it loaded or built, so the save it ends in does not
///         ask again — a step open to more than the aggregate's other writes stays so. A dry run writes nothing and asks
///         nothing. Work with no principal — a job nobody signed in to — meets no rule.
///     </para>
/// </remarks>
internal static class WriteAuthorization
{
    /// <summary>The rule of a save that inserts the aggregate.</summary>
    internal const string Create = "Create";

    /// <summary>The rule of <c>X.Update(id, x =&gt; …)</c>.</summary>
    internal const string Update = "Update";

    /// <summary>The rule of a delete.</summary>
    internal const string Delete = "Delete";

    /// <summary>The rule of a save over a stored aggregate, no step named: the aggregate's own <c>[Authorize]</c>.</summary>
    internal const string Save = "Save";

    // The aggregate the entry in flight has asked the rule of; set inside the entry's own async flow, so it ends with it.
    private static readonly AsyncLocal<object?> Admitted = new();

    /// <summary>Lets the save of <paramref name="aggregate" /> through: the entry in flight has asked its rule.</summary>
    internal static void Admit(object aggregate) => Admitted.Value = aggregate;

    /// <summary>
    ///     The roles and the sign-in of the write <paramref name="write" /> of <paramref name="type" />, before anything is
    ///     read; its policy, if any, is asked by <see cref="Demand(Type, object, string, CancellationToken)" /> once the
    ///     aggregate is in hand.
    /// </summary>
    internal static void DemandNow(Type type, object? aggregate, string write)
    {
        if (!Skips(aggregate) && RuleOf(type, write) is { } rule)
        {
            DemandNow(type, rule, write);
        }
    }

    /// <summary>The roles and the sign-in <paramref name="rule" /> asks: an entry's, before it reads anything.</summary>
    internal static void DemandNow(Type type, IAuthorizeData[]? rule, string operation)
    {
        if (rule is { Length: > 0 } && !DryRun.IsRunning && !AccessRule.AdmitsNow(Current.Principal, rule))
        {
            throw Forbidden(type, operation, rule);
        }
    }

    /// <summary>
    ///     <see cref="DemandNow(Type, object?, string)" /> of a write that changes a stored aggregate — a step, <c>Update</c>, a
    ///     <c>Save()</c> — which, refused the aggregate's own rule on a shared aggregate holding a tenant's own values, waits
    ///     for its save to tell whether it changes only those (<see cref="TenantOnlyWrites" />).
    /// </summary>
    /// <param name="type">The aggregate.</param>
    /// <param name="aggregate">The aggregate in hand, or null.</param>
    /// <param name="write">The write.</param>
    /// <param name="context">The context the save is staged on; null for a write whose save is later in its own flow.</param>
    /// <returns>Whether the write waits for its save; its policy is then asked of nothing until it does.</returns>
    internal static bool DemandNowOrWait(Type type, object? aggregate, string write, DbContext? context = null) =>
        !Skips(aggregate) && RuleOf(type, write) is { } rule && DemandNowOrWait(type, rule, write, context);

    /// <summary><see cref="DemandNow(Type, IAuthorizeData[], string)" /> of an entry's step, which may wait as above.</summary>
    /// <returns>Whether the step waits for its save.</returns>
    internal static bool DemandNowOrWait(Type type, IAuthorizeData[]? rule, string operation, DbContext? context = null)
    {
        if (rule is not { Length: > 0 } || DryRun.IsRunning || AccessRule.AdmitsNow(Current.Principal, rule))
        {
            return false;
        }

        return TenantOnlyWrites.Wait(type, operation, rule, context) ? true : throw Forbidden(type, operation, rule);
    }

    /// <summary>The whole rule of the write <paramref name="write" />, its policy asked of <paramref name="aggregate" />.</summary>
    internal static ValueTask Demand(Type type, object aggregate, string write, CancellationToken cancellationToken) =>
        Skips(aggregate) || RuleOf(type, write) is not { } rule ? default : Demand(type, rule, aggregate, write, cancellationToken);

    /// <summary>The whole of <paramref name="rule" />, its policy asked of the aggregate the entry loaded or built.</summary>
    internal static async ValueTask Demand(
        Type type, IAuthorizeData[]? rule, object aggregate, string operation, CancellationToken cancellationToken)
    {
        // A write that waits for its save is settled there (TenantOnlyWrites), not here.
        if (rule is not { Length: > 0 } || DryRun.IsRunning || TenantOnlyWrites.Waits(type, operation))
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!await AccessRule.Allows(Current.Principal, rule, aggregate, Services).ConfigureAwait(false))
        {
            throw Forbidden(type, operation, rule);
        }
    }

    /// <summary>Whether the principal in flight may run <paramref name="operation" /> of <paramref name="type" />.</summary>
    /// <exception cref="ArgumentException"><paramref name="type" /> has no write named <paramref name="operation" />.</exception>
    internal static async Task<bool> Allows(Type type, string operation, object? resource) =>
        await AccessRule.Allows(Current.Principal, OperationRules.Of(type, operation), resource, Services).ConfigureAwait(false);

    /// <summary>Whether the principal in flight holds one of <paramref name="roles" />, comma-separated.</summary>
    internal static bool InRoles(string roles) =>
        AccessRule.AdmitsNow(Current.Principal, [new AuthorizeAttribute { Roles = roles }]);

    /// <summary>The refusal of <paramref name="operation" /> to a principal <paramref name="rule" /> does not admit.</summary>
    internal static ForbiddenException Forbidden(Type aggregate, string operation, IAuthorizeData[] rule)
    {
        var signedIn = Current.Principal?.Identity?.IsAuthenticated == true;
        return new ForbiddenException(
            $"{aggregate.Name}.{operation} needs {AccessRule.Describe(rule)}, which " +
            (signedIn ? "the signed-in user does not meet." : "nobody signed in meets."),
            signedIn);
    }

    private static IServiceProvider? Services => Db.ScopeServices ?? Ambient.Services;

    private static bool Skips(object? aggregate) =>
        DryRun.IsRunning || (aggregate is not null && ReferenceEquals(Admitted.Value, aggregate));

    private static IAuthorizeData[]? RuleOf(Type type, string write) =>
        OperationRules.TryGet(type, write, out var rule) && rule.Length > 0 ? rule : null;
}
