using BenchmarkDotNet.Attributes;
using Rask.Core;

namespace Rask.Benchmarks;

using static Rask.Markup;

// A form of kit controls rendered to HTML: 100 of each, so Allocated / 100 is the cost of one control. Each joins its
// class lists per render (a look plus whatever the call site adds), which is what UiClass and `.Class(a, b)` cost.
//
//   Input      Ui.Input.Value(text)                                     — the input alone
//   Labelled   Ui.Field[Ui.FieldLabel[text], Ui.Input.Value(text)]      — the same inside a field, with a label
//   Checkbox   Ui.Field[Ui.Checkbox, Ui.FieldLabel[text]]               — a control drawn from several joined parts
[MemoryDiagnoser]
public partial class UiFormControlRenderBenchmarks
{
    private const int Controls = 100;

    private static readonly string[] Values = [.. Enumerable.Range(0, Controls).Select(i => "Value " + i)];

    [Benchmark(Baseline = true)]
    public string Input() => Form(text => Ui.Input.Value(text));

    [Benchmark]
    public string Labelled() => Form(text => Ui.Field[Ui.FieldLabel[text], Ui.Input.Value(text)]);

    [Benchmark]
    public string Checkbox() => Form(text => Ui.Field[Ui.Checkbox, Ui.FieldLabel[text]]);

    private static string Form(Func<string, Component> control) => Div[Values.Select(control)].ToHtml();
}
