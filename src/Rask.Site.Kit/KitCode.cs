namespace Rask.Site.Kit;

/// <summary>Code that stands by itself, under the name of its file if it has one.</summary>
internal sealed record KitCode(string Code, string Language, string? File, int At) : KitSegment(At);
