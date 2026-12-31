using System.Reflection;
using Rask.Core;

namespace Rask.Testing;

/// <summary>What a test run left untouched: the handlers no test pressed and the endpoints no test asked for.</summary>
/// <remarks>
///     <para>
///         Every handler the app's pages hand to a control in a test is noted, and every one that runs. Those no test even drew are
///         read out of the app's own code. One method handed to two buttons is one handler.
///     </para>
///     <para>
///         The list is of the tests that ran before it is asked for. Ask in a test that runs after the others: xUnit runs a
///         collection with <c>DisableParallelization</c> after all that run side by side. What the journeys of this project pressed in the
///         app they started counts too; what another test project pressed, once it is named.
///     </para>
/// </remarks>
/// <example>
///     <code>
/// [Collection("After all")]
/// public sealed class EveryHandlerTests
/// {
///     [Fact]
///     public void Every_handler_is_pressed() =&gt; Assert.Empty(Pressed.Never(typeof(App).Assembly));
/// }
///
/// [CollectionDefinition("After all", DisableParallelization = true)]
/// public sealed class AfterAll;
///     </code>
/// </example>
public static class Pressed
{
    /// <summary>
    ///     The handlers in <paramref name="app" />'s code that never ran, <c>Features/Orders/OrderList.cs:41 OrderList.Render</c>, with
    ///     <c>(never drawn)</c> after one no test's page showed, and the endpoints it maps that nothing asked for, <c>GET /favicon.ico</c>.
    /// </summary>
    /// <param name="app">The app's assembly, or a library's whose pages it draws.</param>
    /// <param name="with">
    ///     Another test project whose presses count, <c>"Shop.Tests"</c>: it ran before, on this machine, over the same sources of the app. A Debug and a Release build are one.
    /// </param>
    /// <returns>One line each, in the order of the files. Empty when the tests touched them all.</returns>
    /// <exception cref="InvalidOperationException">Other tests are running beside this one, so the list would be of half a run; or
    ///     <paramref name="with" /> left no record of this version of the app.</exception>
    public static IReadOnlyList<string> Never(Assembly app, string? with = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (TestRun.RunningBeside > 0)
        {
            throw new InvalidOperationException(
                "Pressed.Never was asked while other tests were running, so it would list what they have not pressed yet. Put the "
                + "test in a collection that runs after them: [CollectionDefinition(\"After all\", DisableParallelization = true)].");
        }

        Record();
        var run = PressedRecords.OfThisRun();
        if (with is not null)
        {
            run.Add(app, with);
        }

        var handlers = Known(app, run.Drawn)
            .Where(handler => !run.Ran.Contains(handler.Key))
            .Select(handler => (Place: HandlerPlace.Of(handler.Value), IsDrawn: run.Drawn.Contains(handler.Key)))
            .Where(static handler => !handler.Place.IsGenerated)
            .OrderBy(static handler => handler.Place.File, StringComparer.Ordinal).ThenBy(static handler => handler.Place.Line)
            .Select(static handler => handler.IsDrawn ? handler.Place.ToString() : handler.Place + " (never drawn)");
        return [.. handlers.Distinct(StringComparer.Ordinal), .. Unasked(app, run)];
    }

    // What the app's code hands to a component as it stands there, and what some test drew that was handed over another way.
    private static Dictionary<string, MethodInfo> Known(Assembly app, HashSet<string> drawn)
    {
        var known = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
        foreach (var handler in WrittenHandlers.In(app).Concat(WrittenHandlers.MethodsOf(app).Where(method => drawn.Contains(HandlerRecord.KeyOf(method)))))
        {
            known.TryAdd(HandlerRecord.KeyOf(handler), handler);
        }

        return known;
    }

    // As the test assembly loads, before any test draws anything.
    internal static void Record()
    {
        if (HandlerRecord.Open())
        {
            Type.GetType("Rask.Server.EndpointRecord, Rask.Server", throwOnError: false)
                ?.GetMethod("Keep")
                ?.Invoke(null, null);
            AppDomain.CurrentDomain.ProcessExit += static (_, _) => PressedRecords.Save();
        }
    }

    private static IEnumerable<string> Unasked(Assembly app, PressedRecords asked)
    {
        if (HandlerRecord.Active!.Mapped is not { } mapped || AppUnderTest.Assembly != app)
        {
            return [];
        }

        // This test's own app, as Rendered.Visit boots it: its endpoints are mapped by its Program.cs.
        using var run = new TestRun.Run();
        return run.Services is not { } services
            ? []
            : [.. mapped(services)
                .Where(endpoint => endpoint.Handler.Module.Assembly == app && !asked.Asked.Contains(endpoint.Address))
                .Select(static endpoint => endpoint.Address)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)];
    }
}
