namespace Rask.Site;

/// <summary>A page's text in pieces by their names, in reading order, without what is live between them, and the links to its sections.</summary>
internal sealed record PagePieces(IReadOnlyDictionary<string, string> Pieces, string Sections);
