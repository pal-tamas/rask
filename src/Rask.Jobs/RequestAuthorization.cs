using System.ComponentModel;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Jobs;

/// <summary>
///     What a job handler's <c>[Authorize]</c> attributes ask of whoever reads its work on the bell. Emitted by the
///     source generator for every job handler that carries one and is not <c>[AllowAnonymous]</c>; you do not construct
///     one.
/// </summary>
/// <param name="roleSets">The roles of each <c>[Authorize(Roles = …)]</c>, one comma-separated set per attribute.</param>
/// <param name="policies">The policy of each <c>[Authorize(Policy = …)]</c>.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class RequestAuthorization(IReadOnlyList<string> roleSets, IReadOnlyList<string> policies)
{
    /// <summary>One comma-separated set per attribute: the reader needs a role from every set.</summary>
    public IReadOnlyList<string> RoleSets { get; } = roleSets;

    /// <summary>Every policy the reader must meet.</summary>
    public IReadOnlyList<string> Policies { get; } = policies;

    /// <summary>
    ///     The declaration as the rule Rask.Core's authorization evaluates, every part of which must pass: a signed-in
    ///     reader (any <c>[Authorize]</c> asks that), a role from each set, and each policy.
    /// </summary>
    internal IAuthorizeData[] Rule() =>
    [
        new AuthorizeAttribute(),
        .. RoleSets.Select(static roles => new AuthorizeAttribute { Roles = roles }),
        .. Policies.Select(static policy => new AuthorizeAttribute(policy)),
    ];
}
