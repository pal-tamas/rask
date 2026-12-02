using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

// A harbour's lantern: only a keeper writes it — its generated Create and Update, its Delete, its steps and every save —
// while a lamplighter lights it through its own entry, and anyone may report it (AuthorizeWritesTests).
[Authorize(Roles = "Keeper")]
public sealed class Lantern : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable
{
    private Lantern() { } // EF materialization

    [Required, StringLength(20)]
    public string Name { get; private set; } = "";

    public int Hours { get; private set; }

    public void Polish() => Name = Name.ToUpperInvariant();

    [Authorize(Roles = "Lamplighter")]
    public void Light(int hours) => Hours = hours;

    // A night's burning reported by whoever saw it.
    [AllowAnonymous]
    public void Report() => Hours++;
}

// What every aggregate the harbour owns is written by, said once on the trait: an [Authorize] of the app's own, since
// ASP.NET's own cannot go on an interface.
[AttributeUsage(AttributeTargets.Interface | AttributeTargets.Class)]
public sealed class HarbourOnlyAttribute : AuthorizeAttribute;

[HarbourOnly(Roles = "Harbourmaster")]
public interface IHarbourOwned
{
    string Harbour => "North";
}

public sealed class Buoy : Aggregate<Guid>, IHarbourOwned
{
    private Buoy() { } // EF materialization

    [Required, StringLength(20)]
    public string Name { get; private set; } = "";
}

// A ship's ledger: written only by its own keeper, a resource policy asked of the ledger itself.
[Authorize(Policy = nameof(KeepsLedger))]
public sealed class Ledger : Aggregate<Guid>, IVersioned
{
    private Ledger() { } // EF materialization

    [Required, StringLength(20)]
    public string Keeper { get; private set; } = "";

    public int Lines { get; private set; }

    public void Note() => Lines++;

    private static Ledger Create(string keeper) => new() { Id = Guid.CreateVersion7(), Keeper = keeper };
}

public sealed record KeepsLedger : IAuthorizationRequirement;

// Met when the signed-in user's name is the ledger's keeper.
public sealed class KeepsLedgerHandler : AuthorizationHandler<KeepsLedger, Ledger>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, KeepsLedger requirement, Ledger resource)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(resource);
        if (string.Equals(context.User.Identity?.Name, resource.Keeper, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
