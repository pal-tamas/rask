using Rask.Core.Forms;

namespace Rask.Core.Tests;

using static Rask.Core.Tests.Markup;

// PROTOTYPE — A4: the bound form controls on the builder surface.
//
// A property cannot be generic, so `Input<T>` / `Select<T>` / `Textarea<T>` get a static METHOD entry
// whose single argument (the bind expression) is what infers T. The generated factory needed THREE
// overloads per control for exactly one reason — `Validate` had to be a required, correctly-typed
// parameter, and sync `Validate<T>` cannot share a parameter with async rule without
// losing inference. On this surface that fan-out collapses: one entry, and the validator is a setter.
public sealed partial class BoundForm
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
}

internal sealed partial class BoundBuilderProbe : Component
{
    internal readonly BoundForm Model = new() { Name = "Ada", Age = 36 };

    protected override Component? Render() =>
        Div[
            Input.Bind(() => Model.Name).Validate(NonEmpty).Id("name").Class("field"),
            Input.Bind(() => Model.Age).Id("age"),
            Textarea.Bind(() => Model.Name).Id("bio"),
            Select.Bind(() => Model.Name).Id("pick")[Option.Value("Ada")["Ada"]]
        ];

    internal static IEnumerable<string> NonEmpty(string value) =>
        value.Length > 0 ? Array.Empty<string>() : new[] { "required" };
}

public partial class BuilderBoundControlTests
{
    // The point of the entry: T comes from the bind expression, so `int` picks type="number" while the
    // string field stays text — without the caller ever writing a type argument.
    [Fact]
    public void The_entry_infers_the_value_type_from_the_bind_expression()
    {
        var html = Markup.BoundBuilderProbe.ToHtml();

        Assert.Contains("<input id=\"age\" aria-required=\"true\" type=\"number\" name=\"Age\" value=\"36\"", html, StringComparison.Ordinal);
        Assert.Contains("<input id=\"name\" class=\"field\" type=\"text\" name=\"Name\" value=\"Ada\"", html,
            StringComparison.Ordinal);
    }

    // Both validator shapes are ordinary setters now — the none/sync/async overload fan-out is gone.
    [Fact]
    public void Both_validator_shapes_reach_one_setter()
    {
        var model = new BoundForm();
        // `Bind` is the chain's opening, not a setter on a built control — which is what makes bound and
        // controlled mutually exclusive. So the chain starts here rather than at the factory.
        //
        // There is ONE `Validate` step now, with an overload per shape. What used to be the pair's spec —
        // two properties, and which of them the setter wrote — is this: both shapes land in the same slot,
        // and the slot remembers which one it was handed.
        var sync = Input.Bind(() => model.Name).Validate(global::Rask.Core.Tests.BoundBuilderProbe.NonEmpty);
        var async = Input.Bind(() => model.Name).Validate(CheckAsync);

        Assert.Same((Validate<string>)global::Rask.Core.Tests.BoundBuilderProbe.NonEmpty, sync.Validate?.Rule);
        Assert.IsType<Func<string, ValueTask<IEnumerable<string>>>>(async.Validate?.Rule);
        return;

        static ValueTask<IEnumerable<string>> CheckAsync(string value) =>
            new(Array.Empty<string>());
    }

    [Fact]
    public void A_plain_lambda_picks_the_synchronous_Validate()
    {
        var model = new BoundForm();

        var input = Input.Bind(() => model.Name).Validate(v => v.Length > 0 ? [] : ["required"]);

        Assert.IsType<Validate<string>>(input.Validate?.Rule);
    }

    [Fact]
    public void An_async_lambda_picks_the_asynchronous_Validate()
    {
        var model = new BoundForm();

        var input = Input.Bind(() => model.Name).Validate(async v =>
        {
            await Task.Yield();
            return v.Length > 0 ? [] : ["required"];
        });

        Assert.IsType<Func<string, ValueTask<IEnumerable<string>>>>(input.Validate?.Rule);
    }

    [Fact]
    public async Task An_async_lambda_rule_runs_through_the_edit_context_and_sees_the_fields_token()
    {
        var model = new BoundForm();
        var ctx = new Rask.Core.Forms.EditContext(model);
        var field = new FieldIdentifier(model, nameof(BoundForm.Name));
        var seen = CancellationToken.None;
        var input = Input.Bind(() => model.Name).Validate(async v =>
        {
            seen = Ambient.CancellationToken;
            await Task.Yield();
            return v.Length > 0 ? [] : ["required"];
        });
        ctx.RegisterFieldValidator(field, input.Validate?.Rule, () => model.Name);

        var ok = await ctx.ValidateField(field, TestContext.Current.CancellationToken);

        Assert.False(ok);
        Assert.Equal(["required"], ctx.GetValidationMessages(field));
        Assert.True(seen.CanBeCanceled);
    }

    // A validator is not an event callback and AfterBind is a post-bind hook, so neither may be
    // AutoCallback-wrapped — the setter must hand the delegate through untouched.
    [Fact]
    public void The_bound_setters_never_auto_wrap()
    {
        var probe = Markup.BoundBuilderProbe;
        Action<string> hook = probe.Note;

        // Through Bind, not Of: AfterBind is a BOUND step, so it exists only on a chain that opened in
        // bound mode. `Input.Of<string>()` is controlled — the parent owns the value — and asking it for
        // a post-bind hook no longer compiles, which is the point.
        var control = Input.Bind(() => probe.Model.Name).AfterBind(hook);

        Assert.Same(hook, control.AfterBind.Handler);
    }

    // Plain assignment must still work — a component built by a chain is an ordinary object afterwards.
    [Fact]
    public void A_bound_member_takes_a_plain_assignment()
    {
        Validate<string> rule = global::Rask.Core.Tests.BoundBuilderProbe.NonEmpty;
        var control = Input.Of<string>();
        // A lambda cannot reach a carrier through a conversion (CS1660), so a plain assignment names it.
        // The chain STEP is where the shapes are implicit; this is the escape hatch underneath it.
#pragma warning disable RASK045 // the plain assignment after the chain is what this test is about
        control.Validate = new Validator<string>(rule);
#pragma warning restore RASK045

        Assert.Same(rule, control.Validate?.Rule);
    }
}

internal sealed partial class BoundBuilderProbe
{
    internal void Note(string value) { }
}
