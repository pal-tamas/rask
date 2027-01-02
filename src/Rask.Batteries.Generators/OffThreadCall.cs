using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Batteries.Generators;

/// <summary>
///     One call to an <c>[OffThread]</c> method: <c>Intercepts</c> is the <c>[InterceptsLocation]</c> naming it,
///     <c>Unsupported</c> why no interceptor can be written for it here, and <c>Declared</c> whether the method is written
///     in this compilation — which reports what is wrong with it there, so a call to it says nothing more.
/// </summary>
internal sealed record OffThreadCall(
    OffThreadMethod Method,
    string? Intercepts,
    string? Unsupported,
    bool Declared,
    string FilePath,
    TextSpan Span,
    LinePositionSpan LineSpan)
{
    public Location Location => Microsoft.CodeAnalysis.Location.Create(FilePath, Span, LineSpan);
}
