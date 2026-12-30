using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Interception;
using Rask.Generators.Shared;

namespace Rask.Generators.Shutdown;

/// <summary>
///     One call to a method that carries <c>[Uninterruptible]</c>, and everything its interceptor needs to count the call
///     as running for as long as it runs: <c>Intercepts</c> is the <c>[InterceptsLocation]</c> naming the call,
///     <c>Method</c> the key its calls share (<c>App.PrinterWork.Reset(string)</c>), <c>ShortName</c> what a stopping host
///     says it waits for (<c>PrinterWork.Reset</c>), <c>Direct</c> whether generated code may call the method by name (else
///     through an <c>[UnsafeAccessor]</c>), and <c>Unsupported</c> why the call cannot be held, or null when it can.
/// </summary>
internal sealed record HeldCall(
    string? Intercepts,
    string Method,
    string ShortName,
    string ContainingType,
    string Name,
    string ReturnType,
    InterceptedReturn Returns,
    bool Awaits,
    bool IsStatic,
    bool Direct,
    EquatableArray<InterceptedParameter> Parameters,
    string? Unsupported,
    EquatableArray<string>? Scope,
    string FilePath,
    TextSpan Span,
    LinePositionSpan LineSpan)
{
    public Location Location => Microsoft.CodeAnalysis.Location.Create(FilePath, Span, LineSpan);
}
