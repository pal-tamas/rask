using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Batteries.Generators;

/// <summary>An <c>[OffThread]</c> method where it is written, and what is wrong with it there.</summary>
internal sealed record OffThreadDeclaration(
    string Key,
    string? Problem,
    string? WireProblem,
    string FilePath,
    TextSpan Span,
    LinePositionSpan LineSpan)
{
    public Location Location => Microsoft.CodeAnalysis.Location.Create(FilePath, Span, LineSpan);
}
