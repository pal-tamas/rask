using System.Globalization;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Live;
using Rask.Testing;

#pragma warning disable RASK014 // a benchmark owns the root it re-renders; there is no parent to build it

namespace Rask.Benchmarks;

using static Rask.Markup;

// A field of a form over an entry's request left with another text: the message a request's form sends for it (a form over
// a model of the page's own sends none), the value written, the render it asks for and the diff it is answered with. What
// the entry's dry run asks of the store is the entry's, and not in it.
[MemoryDiagnoser]
public partial class FieldLeftBenchmarks : ComponentTest
{
    private static readonly JsonElement[] Texts =
    [
        JsonDocument.Parse("""{"id":"h0","type":"change","value":"Triton"}""").RootElement.Clone(),
        JsonDocument.Parse("""{"id":"h0","type":"change","value":"Nereid"}""").RootElement.Clone(),
    ];

    private SessionRenderCache _cache;
    private FieldLeftPage _page;
    private string _html;
    private int _at;

    [GlobalSetup]
    public void Setup()
    {
        _cache = new SessionRenderCache();
        _page = new FieldLeftPage();
        _html = Render(_cache, _page);
    }

    [Benchmark]
    public void LeaveAField() => _html = Leave(_cache, _page, _html, _at++);

    /// <summary>The gate: a field left may allocate no more than its line in Baselines/allocation-budget.csv.</summary>
    internal static int Check()
    {
        const int fieldsLeft = 5_000;
        var budget = long.Parse(
            File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Baselines", "allocation-budget.csv"))
                .First(line => line.StartsWith("FieldLeft8Fields,", StringComparison.Ordinal))
                .Split(',')[1],
            CultureInfo.InvariantCulture);

        using var cache = new SessionRenderCache();
        var page = new FieldLeftPage();
        var html = Render(cache, page);
        for (var i = 0; i < 500; i++)
        {
            html = Leave(cache, page, html, i);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < fieldsLeft; i++)
        {
            html = Leave(cache, page, html, i);
        }

        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / fieldsLeft;
        var ok = each <= budget;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  FieldLeft8Fields       {each,6} B per field left (budget {budget} B)  [{(ok ? "ok" : "REGRESSION")}]"));
        return ok ? 0 : 1;
    }

    private static string Leave(SessionRenderCache cache, FieldLeftPage page, string html, int turn)
    {
        const string attribute = "data-rask-on-change=\"";
        var start = html.IndexOf(attribute, StringComparison.Ordinal) + attribute.Length;
        var id = html[start..html.IndexOf('"', start)];
        if (!page.TryInvokeHandlerAsync(id, Texts[turn % Texts.Length]).GetAwaiter().GetResult())
        {
            throw new InvalidOperationException($"No handler {id} heard the field: {html}");
        }

        return Render(cache, page);
    }

    private static string Render(SessionRenderCache cache, FieldLeftPage page)
    {
        string html;
        using (FrameSinkScope.Push(cache.PrepareCurrentBuffer()))
        {
            html = page.RenderAsLiveRoot();
        }

        cache.TryComputeDiff([], out _, html);
        page.HandlersSent();
        return html;
    }
}

/// <summary>The form of eight fields <see cref="FieldLeftBenchmarks" /> leaves the first of.</summary>
public sealed partial class FieldLeftPage : Component
{
    private readonly ShipRequest _ship = new();

    protected override Component? Render() =>
    [
        Doctype,
        Html[
            Head,
            Body[
                Form.Model(_ship)[r => [
                    Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => r.Name)],
                    Ui.Field[Ui.FieldLabel["Port"], Ui.Input.Bind(() => r.Port)],
                    Ui.Field[Ui.FieldLabel["Flag"], Ui.Input.Bind(() => r.Flag)],
                    Ui.Field[Ui.FieldLabel["Owner"], Ui.Input.Bind(() => r.Owner)],
                    Ui.Field[Ui.FieldLabel["Captain"], Ui.Input.Bind(() => r.Captain)],
                    Ui.Field[Ui.FieldLabel["Cargo"], Ui.Input.Bind(() => r.Cargo)],
                    Ui.Field[Ui.FieldLabel["Route"], Ui.Input.Bind(() => r.Route)],
                    Ui.Field[Ui.FieldLabel["Note"], Ui.Input.Bind(() => r.Note)],
                    Ui.Button.Submit["Save"]
                ]]
            ]
        ]
    ];

    // What an entry's generated request is to a form.
    private sealed class ShipRequest : IUnsetMembers
    {
        public string? Name { get; set; }

        public string? Port { get; set; }

        public string? Flag { get; set; }

        public string? Owner { get; set; }

        public string? Captain { get; set; }

        public string? Cargo { get; set; }

        public string? Route { get; set; }

        public string? Note { get; set; }

        bool IUnsetMembers.IsUnset(string member) => false;
    }
}
