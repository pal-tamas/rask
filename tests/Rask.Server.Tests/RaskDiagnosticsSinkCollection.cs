namespace Rask.Server.Tests;

/// <summary>
/// Serializes every test class that replaces the process-wide <c>RaskDiagnostics.Sink</c>.
/// </summary>
/// <remarks>
/// Tests that only capture events use <c>RaskDiagnostics.Capture</c>, which is scoped to the test's own flow
/// and needs no fence; the sink itself is a PROCESS-WIDE static, so a class replacing it must not overlap
/// another that does.
/// <para>
/// It lives in the root namespace rather than beside any one of them because the classes that need it are
/// in three different namespaces; a collection attached to one of those is a fence around one class.
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RaskDiagnosticsSinkCollection
{
    /// <summary>The collection name, so a new capturing test cannot mistype its way out of the fence.</summary>
    public const string Name = "RaskDiagnosticsSink";
}
