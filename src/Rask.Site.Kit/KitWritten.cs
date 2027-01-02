namespace Rask.Site.Kit;

/// <summary>A page of the kit drawn in its parts: what stands between its examples, and the examples with their code.</summary>
/// <param name="Gaps">The text and code between the examples: one more of them than there are examples, and any may be empty.</param>
/// <param name="Examples">The examples in the order the page has them.</param>
internal sealed record KitWritten(IReadOnlyList<Component[]> Gaps, IReadOnlyList<KitLive> Examples);
