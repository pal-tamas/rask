namespace Rask.Site.Kit;

/// <summary>One of shadcn's blocks: what it is, and the files an app copies.</summary>
/// <param name="Name">shadcn's name for it: <c>login-01</c>.</param>
/// <param name="Says">What it is, in a sentence.</param>
/// <param name="Kind">What it is for: <c>login</c>.</param>
/// <param name="Files">Its page, then the components beside it.</param>
public sealed record KitBlock(string Name, string Says, string Kind, IReadOnlyList<KitBlockFile> Files);
