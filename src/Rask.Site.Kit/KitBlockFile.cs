namespace Rask.Site.Kit;

/// <summary>A file of a block.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Code">What is in it, as it is compiled here.</param>
public sealed record KitBlockFile(string Name, string Code);
