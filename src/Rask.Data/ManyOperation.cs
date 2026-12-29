using Microsoft.AspNetCore.Authorization;

namespace Rask.Data;

/// <summary>What one call over the ids of many runs on each: the method's name and what is asked around it.</summary>
/// <param name="Kind">How a row is judged against what the page showed of it.</param>
/// <param name="Name">The method's name, for the refusal a principal the rule does not admit gets.</param>
/// <param name="Rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
internal sealed record ManyOperation(ManyKind Kind, string Name, IAuthorizeData[]? Rule)
{
    /// <summary>Why it writes a second aggregate type, or <see langword="null" />.</summary>
    internal string? ManyAggregates { get; init; }

    /// <summary>Locks the rows it reads before it changes them, or <see langword="null" />.</summary>
    internal Func<object, CancellationToken, Task>? ForUpdate { get; init; }

    /// <summary>The ids of other aggregates it is handed, or <see langword="null" />.</summary>
    internal GivenIds? Given { get; init; }
}
