using System.Runtime.CompilerServices;

namespace Rask.Core.Components;

/// <summary>
///     One outcome of an <see cref="Authorize" /> gate, filled by its indexer as children are:
///     <c>Authorize(Roles.Admin).NotSignedIn[signIn].Forbidden[Ui.Text["Admins only."]][adminPanel]</c>. The indexer
///     hands the gate back, so the chain goes on.
/// </summary>
#pragma warning disable CA1815 // never compared: a step of the chain, handed back at once
public readonly struct AuthorizeSlot
#pragma warning restore CA1815
{
    private readonly Authorize _gate;
    private readonly AuthorizeOutcome _outcome;

    internal AuthorizeSlot(Authorize gate, AuthorizeOutcome outcome) => (_gate, _outcome) = (gate, outcome);

    /// <summary>What this outcome shows: <c>.Forbidden[Ui.Text["Admins only."], link]</c>.</summary>
    /// <param name="content">The outcome's content.</param>
    /// <returns>The gate.</returns>
    [OverloadResolutionPriority(1)]
    public Authorize this[params Component?[] content] => _gate.Show(_outcome, content);

    /// <summary>What this outcome shows, as a sequence: <c>.Forbidden[reasons.Select(r =&gt; P[r])]</c>.</summary>
    /// <param name="content">The outcome's content.</param>
    /// <returns>The gate.</returns>
    public Authorize this[IEnumerable<Component?> content] =>
        _gate.Show(_outcome, content as IReadOnlyCollection<Component?> ?? [.. content]);
}
