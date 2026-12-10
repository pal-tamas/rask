using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     An <c>[OffThread]</c> query in a real browser: the worker starts a .NET runtime of its own and answers, a large
///     workbook is read by <c>Xlsx.Read</c> in it while the page goes on painting, and a cancel stops a read that never
///     looks at its cancellation by restarting the worker. Only a browser has the worker, the second runtime and the
///     frame clock this needs.
/// </summary>
/// <remarks>
///     At a desktop's width only: the frame clock and the worker do not depend on the viewport, and the page has no
///     layout of its own to prove at a phone's.
/// </remarks>
public sealed class OffThreadJourneyTests(PlaywrightFixture playwright, ITestOutputHelper output) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 60_000 };
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 60_000 };

    // Counts the page's animation frames: a page whose thread is held paints none.
    private const string FrameCounter =
        "() => { window.__frames = 0; const tick = () => { window.__frames++; requestAnimationFrame(tick); }; requestAnimationFrame(tick); }";

    private const string Heap =
        "() => { const r = globalThis.getDotnetRuntime?.(0); return r?.localHeapViewU8?.().length ?? r?.Module?.HEAPU8?.length ?? -1; }";

    [Fact]
    public async Task The_worker_answers_on_a_runtime_of_its_own_and_the_page_keeps_painting_while_it_reads_a_large_workbook_until_cancel_stops_it()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(OffThreadJourneyTests), new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = journey.Page;
        var status = page.Locator("#status");
        page.Worker += (_, worker) => output.WriteLine($"[worker] {worker.Url}");

        await journey.StepAsync("the page boots idle", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/offthread");
            await Expect(status).ToHaveTextAsync("idle", Boot);
        });

        await journey.StepAsync("the worker answers its first message after starting, on a .NET runtime of its own", async () =>
        {
            var clock = Stopwatch.StartNew();
            await page.ClickAsync("#ping");
            await Expect(status).ToHaveTextAsync("pong", Settled);
            var first = clock.Elapsed;

            var worker = Assert.Single(page.Workers);
            var workerHeap = await worker.EvaluateAsync<long>(Heap);
            var pageHeap = await page.EvaluateAsync<long>(Heap);
            output.WriteLine($"first worker answer: {first.TotalMilliseconds:0} ms (from the click; the runtime's files from the browser's cache)");
            output.WriteLine($"worker wasm memory: {workerHeap / 1024 / 1024} MB; page wasm memory: {pageHeap / 1024 / 1024} MB");
            Assert.True(workerHeap > 0, "the worker runs a .NET runtime of its own");
        });

        await journey.StepAsync("the page keeps painting while the worker reads a large workbook, until the read is cancelled", async () =>
        {
            await page.ClickAsync("#load");
            await Expect(status).ToHaveTextAsync(new Regex("^loaded \\d+$"), Settled);
            await page.EvaluateAsync(FrameCounter);

            await page.ClickAsync("#read");
            await Expect(status).ToHaveTextAsync("reading", Settled);
            await page.WaitForFunctionAsync("() => typeof window.__frames === 'number'");
            var before = await page.EvaluateAsync<int>("() => window.__frames");
            await page.WaitForTimeoutAsync(1_000);
            var during = await page.EvaluateAsync<int>("() => window.__frames") - before;
            // Cancelled at once, before anything is reported: the read must still be running when the cancel arrives.
            await page.ClickAsync("#cancel");
            output.WriteLine($"frames painted in the second the worker read: {during}");
            Assert.True(during >= 20, $"the page painted {during} frames in the second the worker was reading");
        });

        await journey.StepAsync("cancel stops the read, and the restarted worker answers again", async () =>
        {
            await Expect(status).ToHaveTextAsync("cancelled", new() { Timeout = 5_000 });
            await page.ClickAsync("#ping");
            await Expect(status).ToHaveTextAsync("pong", Settled);
        });
    }

    [Fact]
    public async Task A_command_its_own_rules_refuse_is_refused_on_the_page_before_any_worker_starts_and_a_kept_one_is_booked()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(OffThreadJourneyTests) + "-rules", new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = journey.Page;
        var status = page.Locator("#status");

        await journey.StepAsync("the page boots idle", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/offthread");
            await Expect(status).ToHaveTextAsync("idle", Boot);
        });

        await journey.StepAsync("a late leg is refused under DeliveryDay on the page, and no worker was started for it", async () =>
        {
            await page.ClickAsync("#book-late");
            await Expect(status).ToHaveTextAsync("refused DeliveryDay: Delivery is after pickup.", Settled);
            Assert.Empty(page.Workers);
        });

        await journey.StepAsync("a leg its rules keep leaves for the worker and is booked", async () =>
        {
            await page.ClickAsync("#book");
            await Expect(status).ToHaveTextAsync("booked", Settled);
        });
    }
}
