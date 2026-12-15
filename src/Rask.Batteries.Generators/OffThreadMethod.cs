using System.Linq;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     An <c>[OffThread]</c> method, as everything generated for it needs it — or why nothing can be: <c>Problem</c> is a
///     shape the worker cannot run (RASK123), <c>WireProblem</c> a parameter or result with no wire encoding (RASK053).
/// </summary>
/// <param name="Key">The method as a person reads it, with its parameters' types: <c>Demo.Workbooks.Read(byte[], int)</c>.</param>
/// <param name="ContainingType">Its type, from the root.</param>
/// <param name="Name">Its name.</param>
/// <param name="ReturnType">What it hands back as a signature writes it: <c>Task</c> or <c>Task&lt;T&gt;</c>.</param>
/// <param name="ResultType">The <c>T</c> of a <c>Task&lt;T&gt;</c> as a signature writes it; null for a <c>Task</c>.</param>
/// <param name="ResultTypeOf">The <c>T</c> as <c>typeof</c> takes it; null for a <c>Task</c>.</param>
/// <param name="Result">The result's wire shape; null for a <c>Task</c>, a file, or a result with none.</param>
/// <param name="ReturnsFile">The result is a <c>FileDownload</c>, carried as the answer's blob.</param>
/// <param name="Parameters">Its parameters, in order.</param>
/// <param name="Problem">Why the worker cannot run it, as the end of a sentence; null when it can.</param>
/// <param name="WireProblem">What has no wire encoding, as the end of a sentence; null when everything has one.</param>
internal sealed record OffThreadMethod(
    string Key,
    string ContainingType,
    string Name,
    string ReturnType,
    string? ResultType,
    string? ResultTypeOf,
    WireType? Result,
    bool ReturnsFile,
    EquatableArray<OffThreadParameter> Parameters,
    string? Problem,
    string? WireProblem)
{
    /// <summary>The trailing token, when the method takes one.</summary>
    public OffThreadParameter? Cancellation => Parameters.FirstOrDefault(static p => p.Role == OffThreadRole.Cancellation);

    /// <summary>Whether anything it carries is a file, so the codec needs the file adapter.</summary>
    public bool CarriesFiles => Parameters.Any(static p => p.Wire?.ContainsFile == true);
}
