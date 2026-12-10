using System.Linq.Expressions;
using BenchmarkDotNet.Attributes;
using Rask.Core.Forms;

namespace Rask.Benchmarks;

// ExpressionAccessor.Parse runs inside WriteAttributes for every bound Input/Select/Textarea/Bs*
// control, on EVERY render. It used to compile a throwaway lambda (Expression.Compile) just to read
// the target once; the reflection-only evaluator walks the tree instead. This measures the per-render
// cost across the common Bind/For shapes — Allocated is the headline metric.
[MemoryDiagnoser]
public class ExpressionAccessorBenchmarks
{
    private readonly Model _model = new();
    private readonly int _index = 1;

    private Expression<Func<string>> _simple;
    private Expression<Func<string>> _nested;
    private Expression<Func<string>> _listIndexer;

    // Getter: what a bound control reads on every render. `…_Before` is the read it was before typed ids could be unset
    // (Property.GetValue alone), `…_After` the Getter that also asks whether a typed id is still at its default.
    private ExpressionAccessor.Accessor _text = null!;
    private ExpressionAccessor.Accessor _number = null!;
    private ExpressionAccessor.Accessor _typedId = null!;

    [GlobalSetup]
    public void Setup()
    {
        _simple = () => _model.Name;
        _nested = () => _model.Address.Street;
        _listIndexer = () => _model.Items[_index].Street;
        _text = ExpressionAccessor.Parse(_simple);
        _number = ExpressionAccessor.Parse(() => _model.Floor);
        _typedId = ExpressionAccessor.Parse(() => _model.Company);
    }

    [Benchmark(Baseline = true)]
    public ExpressionAccessor.Accessor Parse_Simple() => ExpressionAccessor.Parse(_simple);

    [Benchmark]
    public ExpressionAccessor.Accessor Parse_NestedChain() => ExpressionAccessor.Parse(_nested);

    [Benchmark]
    public ExpressionAccessor.Accessor Parse_ListIndexer() => ExpressionAccessor.Parse(_listIndexer);

    [Benchmark]
    public object? Getter_Text_Before() => _text.Property.GetValue(_text.Target);

    [Benchmark]
    public object? Getter_Text_After() => _text.Getter();

    [Benchmark]
    public object? Getter_Number_Before() => _number.Property.GetValue(_number.Target);

    [Benchmark]
    public object? Getter_Number_After() => _number.Getter();

    [Benchmark]
    public object? Getter_TypedId_Before() => _typedId.Property.GetValue(_typedId.Target);

    [Benchmark]
    public object? Getter_TypedId_After() => _typedId.Getter();

    private sealed class Model
    {
        public string Name { get; set; } = "name";
        public Address Address { get; set; } = new();
        public List<Address> Items { get; set; } = [new(), new()];
        public int Floor { get; set; } = 3;
        public BenchCompanyId Company { get; set; } = new(7);
    }

    public readonly record struct BenchCompanyId(int Value);

    private sealed class Address
    {
        public string Street { get; set; } = "street";
    }
}
