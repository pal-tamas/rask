using System.Text.Json;

namespace Rask.Wasm.Tests.JsInteropRuntime;

/// <summary>
///     What a browser-WASM app does when it fails to start (#817).
/// </summary>
/// <remarks>
///     <para>
///         Before this, <c>main.js</c> was four bare top-level <c>await</c>s with no <c>try</c> anywhere and
///         no global rejection handler. Every way of failing to mount — a 404 on <c>_framework</c>, a wrong
///         content type, an import-map/SRI drift, an empty scoped-asset bake — produced the same thing: the
///         splash spinner, turning, for ever. No console error, no page error. The first symptom was a
///         Playwright locator timing out after 90-120 seconds against a boot screen, which names nothing and
///         reads as a hang, and that is why every occurrence cost hours.
///     </para>
///     <para>
///         Driven in-process on Jint against the shipped <c>Browser/main.js</c> rather than asserted
///         over the file's text, because the thing worth guarding is behaviour under a real rejection —
///         which step reports, that it reports once, and above all that it stays silent once the app has
///         painted. A text assertion would pass on code that never runs.
///     </para>
/// </remarks>
public sealed class BootFailureReportingTests
{
    /// <summary>The commonest real failure, and the one the issue was opened for.</summary>
    [Fact]
    public void A_runtime_that_will_not_load_says_so_on_the_page_instead_of_spinning()
    {
        var result = RunFixture("runtime-fails");

        Assert.True(result.GetProperty("bootErrorAttributeSet").GetBoolean(),
            "A failed boot left no [data-rask-boot-error] on the page. That attribute is what lets an E2E "
            + "fixture fail in seconds with a reason instead of timing out on a selector that will never "
            + "appear, and what tells a visitor the app is broken rather than slow.");

        // Which step failed is most of the diagnosis, so the summary has to name it — "something went
        // wrong" would leave the reader exactly where the blank spinner did.
        Assert.Contains("runtime could not be loaded", result.GetProperty("summary").GetString(),
            StringComparison.Ordinal);
        Assert.Contains("_framework", result.GetProperty("summary").GetString(), StringComparison.Ordinal);

        // The stack, verbatim. It is the difference between "boot failed" and a fixable report.
        Assert.Contains("Failed to fetch dotnet.native.wasm", result.GetProperty("detail").GetString(),
            StringComparison.Ordinal);

        // Reported once. A boot failure cascades — the throw, then the rejection the rethrow produces,
        // then the never-painted check — and three stacked panels would bury the cause under its echoes.
        Assert.Single(result.GetProperty("consoleErrors").EnumerateArray());

        // Rethrown after reporting: swallowing it would hide the failure from the runtime's own channels
        // and from anything else watching, which trades one silent failure for another.
        Assert.True(result.GetProperty("threw").GetBoolean(),
            "main.js reported the failure but did not rethrow it.");
    }

    /// <summary>
    ///     The silent shape: nothing throws, and nothing ever renders. Deterministic rather than a timeout —
    ///     <c>runMain</c> resolves only after <c>await host.Run&lt;App&gt;()</c> returns, and the first
    ///     frame is pushed from inside it, so a boot screen still on the page at that point is a fact, not a
    ///     guess about how slow the network is.
    /// </summary>
    [Fact]
    public void An_app_that_starts_but_never_renders_is_reported_rather_than_left_spinning()
    {
        var result = RunFixture("never-painted");

        Assert.True(result.GetProperty("bootErrorAttributeSet").GetBoolean(),
            "The app finished starting without ever painting and the page still showed the splash screen.");
        Assert.Contains("never rendered", result.GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The negative control, and the one that matters most: once the app has painted, the boot surface
    ///     must never speak again. A late error belongs to the running app — <c>RootErrorBoundary</c> owns
    ///     that — and painting a full-screen failure panel over a working page would turn a recoverable
    ///     error into a dead app.
    /// </summary>
    /// <remarks>
    ///     "Painted" is a flag <c>rask.wasm.js</c> sets when it applies a frame, and the fixture models it
    ///     that way — with the splash element still connected, which is what the real morph leaves behind.
    ///     The first version of this asked the DOM instead ("is the splash element gone?"), and the fixture
    ///     agreed with it, because both encoded the same unchecked assumption about the morph. Every WASM
    ///     journey then failed against an app whose own console said <c>first render applied</c>. The
    ///     browser gate caught it; this test could not, because it was asking the same wrong question.
    /// </remarks>
    [Fact]
    public void Once_the_app_has_painted_the_boot_surface_stays_silent()
    {
        var result = RunFixture("already-painted");

        Assert.False(result.GetProperty("bootErrorAttributeSet").GetBoolean(),
            "The boot surface painted an error over an app that had already mounted.");
        Assert.Empty(result.GetProperty("consoleErrors").EnumerateArray());
        Assert.False(result.GetProperty("styleInjected").GetBoolean(),
            "The boot-error stylesheet was injected into a page that booted fine.");
    }

    /// <summary>
    ///     A prerendered page has no splash: its content is on screen, readable, and dead until the runtime is up.
    ///     A boot that failed there used to say nothing at all — the check for a connected splash returned before
    ///     anything was shown — so a visitor got a page that ignored every click, and the browser journey waited out
    ///     its whole timeout on a selector (CI run 49980611037). The failure now goes in a bar over the page.
    /// </summary>
    [Fact]
    public void A_prerendered_page_whose_runtime_will_not_load_says_so_over_the_page()
    {
        var result = RunFixture("prerendered-runtime-fails");

        Assert.True(result.GetProperty("bootErrorAttributeSet").GetBoolean(),
            "The boot failed on a prerendered page and nothing on the page said so.");
        Assert.Equal("rask-boot-bar", result.GetProperty("surfaceClass").GetString());
        Assert.Equal("alert", result.GetProperty("surfaceRole").GetString());
        Assert.Contains("runtime could not be loaded", result.GetProperty("summary").GetString(),
            StringComparison.Ordinal);
        Assert.True(result.GetProperty("styleInjected").GetBoolean());
    }

    /// <summary>On a prerendered page the runtime's files give way to what the reader asks for; a shell, which shows nothing without them, fetches them as the SDK does.</summary>
    [Theory]
    [InlineData("prerendered-already-painted", true)]
    [InlineData("already-painted", false)]
    public void Only_a_page_that_is_there_to_be_read_fetches_its_runtime_in_the_background(string scenario, bool inTheBackground) =>
        Assert.Equal(inTheBackground, RunFixture(scenario).GetProperty("fetchesInTheBackground").GetBoolean());

    /// <summary>The browser says when the page is on the screen; frames that were only counted are no paint.</summary>
    [Fact]
    public void A_prerendered_page_asks_for_its_runtime_once_the_browser_says_it_is_painted() =>
        Assert.Equal(["painted", "asked"], RunFixture("prerendered-paints-later").GetProperty("order").EnumerateArray().Select(static at => at.GetString()));

    /// <summary>A tab nobody looks at is never painted: the ceiling starts its app all the same, and a press does so at once.</summary>
    [Theory]
    [InlineData("prerendered-unseen", "ceiling")]
    [InlineData("prerendered-unseen-pressed", "pressed")]
    public void A_page_that_is_never_painted_starts_by_the_ceiling_or_a_press(string scenario, string started) =>
        Assert.Equal([started, "asked"], RunFixture(scenario).GetProperty("order").EnumerateArray().Select(static at => at.GetString()).Take(2));

    /// <summary>
    ///     The handlers have to be installed before the first <c>await</c>, or a failure inside
    ///     <c>dotnet.create()</c> — the step most likely to fail — would escape the very net meant to catch
    ///     it. Asserted on the success path so it cannot be satisfied by the failure path alone.
    /// </summary>
    [Fact]
    public void The_global_failure_handlers_are_installed_before_the_first_await()
    {
        var result = RunFixture("already-painted");

        Assert.True(result.GetProperty("unhandledRejectionHandlerRegistered").GetBoolean());
        Assert.True(result.GetProperty("errorHandlerRegistered").GetBoolean());
        // rask.wasm.js's bootFailed export and .NET's bootFailed JSImport both route here, so that one
        // implementation renders every boot failure rather than each growing half of one.
        Assert.True(result.GetProperty("bootFailedHookExposed").GetBoolean(),
            "__raskBootFailed is not exposed, so rask.wasm.js and the managed side have nothing to report "
            + "to and their failures go back to being console-only.");
    }

    private static JsonElement RunFixture(string scenario)
    {
        var mainJs = Path.Combine(LocateRepoRoot(), "src", "Rask.Wasm", "Browser", "main.js");
        Assert.True(File.Exists(mainJs), $"Boot script missing: {mainJs} — build src/Rask.Wasm first.");

        return ScriptFixture.Run("BootFailureFixture", mainJs, scenario);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Rask.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate Rask.slnx walking up from {AppContext.BaseDirectory}");
    }
}
