using Rask.Core.Diagnostics;
using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>
///     Split out of <see cref="PersistentStateTests" /> because this is the one test in that file which
///     touches process-global state, and xUnit binds collections per class.
/// </summary>
/// <remarks>
///     The <c>ReportedOnce</c> dedup set behind <c>ReportOnce</c> is process-global, which is why the
///     reset is needed on the way in: another test may already have burned this call site's key, and the
///     overflow would then be suppressed and the capture empty. The capture itself is the test's own
///     flow's (<c>RaskDiagnostics.Capture</c>).
///     What the collection does <em>not</em> buy is isolation from the rest of the assembly — xUnit runs
///     other collections in parallel, and a shared dedup key can still be burned by them. Asserting <c>Assert.Single</c> over the whole capture therefore asserted "no other test in
///     Rask.Core.Tests reported anything in this millisecond", which is true almost always and so failed
///     rarely and confusingly (#617). The assertion is scoped to the events this call site produces
///     instead — and stays strict about those, so a second report from the budget check still fails.
/// </remarks>
[Collection("ConsoleRedirect")]
public class PersistentStateDiagnosticTests
{
    /// <summary>The overflow is reported to the developer, not swallowed — it explains a reload they'd otherwise chase.</summary>
    [Fact]
    public void Exceeding_the_budget_reports_a_diagnostic()
    {
        var captured = new List<RaskDiagnosticEvent>();
        RaskDiagnostics.ResetReportOnceForTests();
        using var capture = RaskDiagnostics.Capture(captured.Add);
        try
        {
            var state = new PersistentState { MaxBytes = 32 };
            state.Persist("big", new string('x', 256));
        }
        finally
        {
            RaskDiagnostics.ResetReportOnceForTests();
        }

        var overflow = captured
            .Where(e => e.Category == "Rask.Live"
                        && e.Message.Contains("budget", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var warning = Assert.Single(overflow);
        Assert.Equal(RaskLogLevel.Warning, warning.Level);
        Assert.Contains("resumable", warning.Message, StringComparison.OrdinalIgnoreCase);
    }
}
