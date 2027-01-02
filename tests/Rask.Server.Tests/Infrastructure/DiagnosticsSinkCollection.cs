namespace Rask.Server.Tests.Infrastructure;

// Test classes that exercise the process-global RaskDiagnostics.Sink itself or host-wide diagnostics state.
//
// A test that only wants to hear what the framework reported does not need this fence: it captures its own
// flow's reports with RaskDiagnostics.Capture, which leaves the process Sink alone:
//
//     using var capture = RaskDiagnostics.Capture(captured.Enqueue);
//
// Add [Collection("DiagnosticsSink")] to any new test class in this assembly that assigns the process
// RaskDiagnostics.Sink. Rask.Core.Tests has the same arrangement under "ConsoleRedirect", which also
// covers Console.SetOut/SetError.
//
// What this does NOT buy: xUnit serialises members of a collection against each other. A test in here
// should still assert on the events IT provoked rather than on the whole capture.
[CollectionDefinition("DiagnosticsSink", DisableParallelization = true)]
public sealed class DiagnosticsSinkCollection;
