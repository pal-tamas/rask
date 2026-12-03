using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
///     The roles each aggregate's writes ask, as its generated entries told them (<c>GeneratedOperations.WrittenBy</c>):
///     what the writes that are no entry — <c>Save()</c>, <c>X.Create(x)</c>, <c>X.Update(id, x =&gt; …)</c>,
///     <c>X.Delete(id)</c> — ask before anything is read or written.
/// </summary>
/// <remarks>
///     An entry asks its own roles first and then admits the aggregate it loaded or built, so the save it ends in does not
///     ask again — a step open to more than the aggregate's other writes stays so. A dry run writes nothing and asks none.
/// </remarks>
internal static class WriteRoles
{
    private static readonly ConcurrentDictionary<Type, Named> Declared = new();

    // The aggregate the entry in flight has asked the roles of; set inside the entry's own async flow, so it ends with it.
    private static readonly AsyncLocal<object?> Admitted = new();

    /// <summary>Records what <paramref name="aggregate" />'s writes ask.</summary>
    internal static void Declare(Type aggregate, Named roles) => Declared[aggregate] = roles;

    /// <summary>Lets the save of <paramref name="aggregate" /> through: the entry in flight has asked its roles.</summary>
    internal static void Admit(object aggregate) => Admitted.Value = aggregate;

    /// <summary>A save that inserts <paramref name="aggregate" />: the roles of <c>Create</c>.</summary>
    internal static void DemandCreate(Type type, object aggregate) => Demand(type, aggregate, "Create", static n => n.Create);

    /// <summary>A save over a stored <paramref name="aggregate" />, no step named: the roles every write asks.</summary>
    internal static void DemandSave(Type type, object aggregate, DbContext? context = null) =>
        Demand(type, aggregate, "Save", static n => n.Writes, context, waits: context is not null);

    /// <summary><c>X.Update(id, x =&gt; …)</c>: the roles of <c>Update</c>.</summary>
    internal static void DemandUpdate(Type type) => Demand(type, aggregate: null, "Update", static n => n.Update, waits: true);

    /// <summary>A delete, of the aggregate in hand or by its id: the roles of <c>Delete</c>.</summary>
    internal static void DemandDelete(Type type, object? aggregate) => Demand(type, aggregate, "Delete", static n => n.Delete);

    /// <summary>
    ///     <c>ShareWith</c> or <c>StopSharingWith</c> on a shared aggregate: the roles every write of it asks — <c>admin</c>
    ///     from <see cref="ISharedBy{TTenant}" />, or its <c>b.Writes(roles: …)</c>.
    /// </summary>
    internal static void DemandShare(Type type, string operation) => Demand(type, aggregate: null, operation, static n => n.Writes);

    /// <summary>The refusal of <paramref name="operation" /> to a principal holding none of <paramref name="roles" />.</summary>
    internal static ForbiddenException Forbidden(Type aggregate, string operation, string? roles)
    {
        var signedIn = Current.Principal?.Identity?.IsAuthenticated == true;
        return new ForbiddenException(
            $"{aggregate.Name}.{operation} needs one of the roles '{roles}', which " +
            (signedIn ? "the signed-in user does not hold." : "nobody signed in holds."),
            signedIn);
    }

    private static void Demand(
        Type type, object? aggregate, string write, Func<Named, string?> pick, DbContext? context = null, bool waits = false)
    {
        if (DryRun.IsRunning ||
            (aggregate is not null && ReferenceEquals(Admitted.Value, aggregate)) ||
            !Declared.TryGetValue(type, out var named) ||
            pick(named) is not { } roles ||
            GeneratedOperations.Admits(roles))
        {
            return;
        }

        // A shared aggregate holding a tenant's own values: a save that changes only those is the tenant's, and says so.
        if (waits && TenantOnlyWrites.Wait(type, write, roles, context))
        {
            return;
        }

        throw Forbidden(type, write, roles);
    }

    /// <summary>What one aggregate's writes ask, each falling back to <see cref="Writes" /> where it names none.</summary>
    /// <param name="Create">The roles of a save that inserts it.</param>
    /// <param name="Update">The roles of <c>X.Update(id, x =&gt; …)</c>.</param>
    /// <param name="Delete">The roles of a delete.</param>
    /// <param name="Writes">The roles every other write asks: a save over a stored one.</param>
    internal sealed record Named(string? Create, string? Update, string? Delete, string? Writes);
}
