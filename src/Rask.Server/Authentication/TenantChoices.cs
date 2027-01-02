using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Rask.Data;

namespace Rask.Server.Authentication;

/// <summary>
/// The tenant choice <c>MapRaskTenantChoice</c> mapped, reachable from the sign-in relay — a live handler's
/// <c>Auth.ActInTenant</c> is redeemed on an ordinary request, where the choice is written — and what each sign-in
/// chose last, so its open pages follow.
/// </summary>
internal sealed class TenantChoices : ITenantChoiceRules
{
    // Sign-ins that chose, a bounded memory: past it the oldest choices are forgotten all at once, and an open page then
    // keeps the tenant it is in until it loads again. Only administrators choose, so it is rarely near.
    private const int MostRemembered = 10_000;

    // The hash of a sign-in → the tenant (a claim value) it chose last, null once it left.
    private readonly ConcurrentDictionary<string, string?> _chosen = new(StringComparer.Ordinal);

    private ITenantChoice? _choice;

    /// <summary>Whether an app mapped a tenant choice.</summary>
    internal bool IsMapped => Volatile.Read(ref _choice) is not null;

    /// <summary>The choice the app mapped, or <see langword="null" />.</summary>
    internal ITenantChoice? Mapped => Volatile.Read(ref _choice);

    /// <summary>Whether any sign-in has chosen since the app started.</summary>
    internal bool AnyChosen => !_chosen.IsEmpty;

    /// <summary>Takes the choice <c>MapRaskTenantChoice</c> mapped; an app maps one.</summary>
    internal void Map(ITenantChoice choice)
    {
        if (Interlocked.CompareExchange(ref _choice, choice, null) is not null)
        {
            throw new InvalidOperationException(
                "MapRaskTenantChoice is mapped once: one place says how a chosen tenant is written into the sign-in.");
        }
    }

    /// <summary>Chooses <paramref name="tenant" /> for the request's user; the status that answers it.</summary>
    internal Task<int> Choose(HttpContext context, string? tenant) =>
        Mapped is { } choice ? choice.Choose(context, tenant) : Task.FromResult(StatusCodes.Status410Gone);

    /// <summary>Remembers that the sign-in <paramref name="signIn" /> hashes to chose <paramref name="tenant" /> (null: left).</summary>
    internal void Record(string signIn, string? tenant)
    {
        if (_chosen.Count >= MostRemembered)
        {
            _chosen.Clear();
        }

        _chosen[signIn] = tenant;
    }

    /// <summary>What the sign-in <paramref name="signIn" /> hashes to chose last, when it chose since the app started.</summary>
    internal bool TryChosen(string signIn, out string? tenant) => _chosen.TryGetValue(signIn, out tenant);

    /// <inheritdoc />
    public bool MayChoose(ClaimsPrincipal principal) => Mapped?.MayChoose(principal) == true;
}
