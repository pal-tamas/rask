#pragma warning disable RASK014 // the components are only handlers' receivers

namespace Rask.Core.Tests;

/// <summary>
///     When two handlers were written as one (<see cref="HandlerSameness.FromOneLambda" />): what a late press, and a yes to a
///     question, may be handed on to. A lambda that runs another it captured — the wrap around every callback a component is
///     given — is as many handlers as those it runs.
/// </summary>
public sealed class HandlerSamenessTests
{
    [Fact]
    public void Wraps_of_one_lambda_over_two_rows_are_written_as_one_and_of_two_lambdas_are_not()
    {
        Assert.True(HandlerSameness.FromOneLambda(Runs(Deletes(1)), Runs(Deletes(2))));
        Assert.False(HandlerSameness.FromOneLambda(Runs(Deletes(1)), Runs(Archives(1))));
    }

    [Fact]
    public void A_wrap_of_the_very_same_handler_is_written_as_one()
    {
        var delete = Deletes(1);

        Assert.True(HandlerSameness.FromOneLambda(Runs(delete), Runs(delete)));
    }

    [Fact]
    public void A_method_of_a_component_is_that_components_and_of_a_row_the_rows_read_again()
    {
        Assert.False(HandlerSameness.FromOneLambda(Runs(new Panel().Close), Runs(new Panel().Close)));
        Assert.True(HandlerSameness.FromOneLambda(Runs(new Row(1).Remove), Runs(new Row(1).Remove)));
        Assert.False(HandlerSameness.FromOneLambda(Runs(new Row(1).Remove), Runs(new Row(1).Rename)));
        Assert.False(HandlerSameness.FromOneLambda(Runs(new Row(1).Remove), Runs(new Panel().Close)));
    }

    [Fact]
    public void A_handler_held_in_another_shape_is_written_as_the_one_inside_it()
    {
        Assert.True(HandlerSameness.FromOneLambda(Runs(Held(Deletes(1))), Runs(Held(Deletes(2)))));
        Assert.False(HandlerSameness.FromOneLambda(Runs(Held(Deletes(1))), Runs(Held(Archives(1)))));
    }

    [Fact]
    public void A_wrap_that_runs_something_is_not_one_that_runs_nothing()
    {
        Assert.False(HandlerSameness.FromOneLambda(Runs(Deletes(1)), Runs(null)));
        Assert.True(HandlerSameness.FromOneLambda(Runs(null), Runs(null)));
    }

    [Fact]
    public void Two_lambdas_two_shapes_and_a_method_of_no_closure_are_not_one_lambda()
    {
        Func<Task> later = () => Task.CompletedTask;

        Assert.False(HandlerSameness.FromOneLambda(Deletes(1), Archives(1)));
        Assert.False(HandlerSameness.FromOneLambda(Deletes(1), later));
        Assert.False(HandlerSameness.FromOneLambda(new Row(1).Remove, new Row(2).Remove));
    }

    private static readonly List<int> Done = [];

    private static Action Deletes(int id) => () => Done.Add(id);

    private static Action Archives(int id) => () => Done.Add(-id);

    // As AutoCallback.Wrap: one lambda, whatever it is given to run.
    private static Action Runs(Action? handler) => () => handler?.Invoke();

    private static Action Held(Action handler) => new Holder(handler).Run;

    private sealed class Holder(Action inner) : IHandlerAdapter
    {
        public Delegate Inner => inner;

        internal void Run() => inner();
    }

    private sealed class Row(int id)
    {
        internal void Remove() => Done.Add(id);

        internal void Rename() => Done.Add(-id);
    }

    private sealed partial class Panel : Component
    {
        internal void Close() => Done.Add(0);

        protected override Component? Render() => null;
    }
}
