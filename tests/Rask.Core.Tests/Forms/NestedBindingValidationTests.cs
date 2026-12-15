using System.Text.RegularExpressions;
using Rask.Core.Forms;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// Pins that validation — as the value arrives, and per keystroke where a field asks for it — fires for nested-model bindings (e.g.
// Input.Bind(() => model.Address.Street)) the same way it does for root-model bindings.
//
// The contract: Form.Model (and Form.Context) eagerly walk the model graph at setter time
// and register the form's EditContext under every sub-object's ObjectKey via
// LiveRenderContext.RegisterEditContextForKey. Without that, an Input factory bound to a
// nested chain resolves Binding.ResolveBindingContext(acc.Target) against the
// sub-object reference and ends up with a *separate* empty EditContext, so handler-driven
// NotifyFieldChanged/ValidateField calls land in a different context than the validators
// (which self-register into EditContextScope.Current during Render) and Validation.Message
// (which reads EditContextScope.Current). The pre-walk closes that gap.
public partial class NestedBindingValidationTests
{
    [Fact]
    public async Task An_inline_Validate_on_a_nested_field_fires_on_change()
    {
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Validate(v =>
                    string.IsNullOrEmpty(v) ? new[] { "street required" } : Array.Empty<string>()),
            Test.EditContextProbe(ctx => captured = ctx)
        ]);

        var changeId = page.HandlerId("change");
        Assert.NotNull(changeId);

        await page.Invoke(changeId!, "{\"value\":\"\"}");

        Assert.NotNull(captured);
        Assert.Contains("street required",
            captured!.GetValidationMessages(new FieldIdentifier(p.Address, nameof(Address.Street))));
    }

    [Fact]
    public async Task An_inline_Validate_on_a_nested_field_sent_at_every_keystroke_re_validates_on_each_after_a_touch()
    {
        // Mirrors the "fire on every keystroke once touched" contract a root-model string sent at every
        // keystroke has: after the first OnChange (blur) touches the field and runs validation, subsequent
        // OnInput events re-validate so a correction clears the message without another blur.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Debounce(TimeSpan.Zero)
                .Validate(v =>
                    v.Length < 3 ? new[] { "too short" } : Array.Empty<string>()),
            Test.EditContextProbe(ctx => captured = ctx)
        ]);
        var fid = new FieldIdentifier(p.Address, nameof(Address.Street));

        // Blur with empty — touches and produces the message.
        await page.On("input").Change("");

        Assert.Contains("too short", captured!.GetValidationMessages(fid));

        // Keystroke with a longer value — re-validates because the field is touched.
        await page.On("input").Input("Oak");

        Assert.Empty(captured.GetValidationMessages(fid));
        Assert.Equal("Oak", p.Address.Street);
    }

    [Fact]
    public async Task A_nested_fields_inline_Validate_lands_in_the_forms_EditContext_not_a_separate_one()
    {
        // The regression this fix targets: without the model-graph pre-walk, the Input handler
        // wrote to a separate EditContext keyed by p.Address. ContextCapture (rendered inside
        // the Form) reads EditContextScope.Current — i.e. the form's context. If the message
        // shows up there, the two contexts are unified.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Validate(_ => new[] { "always-fail" }),
            Test.EditContextProbe(ctx => captured = ctx)
        ]);

        await page.On("input").Change("x");

        // The form's captured EditContext.Model is the root, not the sub-object.
        Assert.NotNull(captured);
        Assert.Same(p, captured!.Model);
        Assert.Contains("always-fail",
            captured.GetValidationMessages(new FieldIdentifier(p.Address, nameof(Address.Street))));
    }

    [Fact]
    public async Task With_both_a_model_and_an_explicit_context_a_nested_handler_lands_on_the_supplied_context()
    {
        // Pins the order-sensitive interaction between Form.Model and Form.Context setters when
        // a caller passes BOTH: the generated factory assigns Model first (auto-creating an
        // EditContext keyed by Model and stamping every sub-object → that context), then assigns
        // Context (which overwrites the root-key entry but leaves the sub-object entries pointing
        // at the auto-created context unless RegisterEditContextForKey is willing to overwrite).
        // Without a re-stamp the nested handler resolves to the stray auto-created context, not
        // the user's supplied one — the form's validators never see the field change.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };
        var ctx = new EditContext(p);

        var page = Rendered.Render(() => Form.Model(p).Context(ctx)[
            Input.Bind(() => p.Address.Street)
                .Validate(_ => new[] { "model-plus-context" }),
            Validation.Message.Template(msgs => [.. msgs.Select((m, i) => Div.Class("err").Key(i)[m])])
                .For(() => p.Address.Street)
        ]);

        var initial = page.Render();
        var changeId = page.HandlerId("change");

        await page.Invoke(changeId!, "{\"value\":\"x\"}");

        var afterBlur = page.Render();

        Assert.Contains("model-plus-context", afterBlur);
        Assert.Contains("model-plus-context",
            ctx.GetValidationMessages(new FieldIdentifier(p.Address, nameof(Address.Street))));
    }

    [Fact]
    public async Task A_nested_field_in_an_explicit_context_form_validates_on_change()
    {
        // Mirrors the test above but uses the `Context:` overload — the Context setter must
        // also walk the graph so descendant nested inputs resolve to the supplied context.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };
        var ctx = new EditContext(p);
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p).Context(ctx)[
            Input.Bind(() => p.Address.Street)
                .Validate(_ => new[] { "nested-explicit-ctx" }),
            Test.EditContextProbe(c => captured = c)
        ]);

        await page.On("input").Change("x");

        Assert.Same(ctx, captured);
        Assert.Contains("nested-explicit-ctx",
            ctx.GetValidationMessages(new FieldIdentifier(p.Address, nameof(Address.Street))));
    }

    [Fact]
    public async Task A_sub_object_replaced_between_renders_validates_as_the_new_instance()
    {
        // If model.Address is reassigned between renders, the new sub-object must be
        // registered under the form's EditContext on the next render so its bindings still
        // resolve correctly. The Model setter re-walks the graph each render.
        var p = new Person { Name = "Ada", Address = new Address { Street = "old" } };
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Validate(v =>
                    string.IsNullOrEmpty(v) ? new[] { "street required" } : Array.Empty<string>()),
            Test.EditContextProbe(ctx => captured = ctx)
        ]);

        // Swap to a fresh Address and re-render.
        p.Address = new Address { Street = "" };
        page.Render();

        await page.On("input").Change("");

        Assert.NotNull(captured);
        Assert.Contains("street required",
            captured!.GetValidationMessages(new FieldIdentifier(p.Address, nameof(Address.Street))));
    }

    [Fact]
    public async Task An_async_Validate_on_a_nested_field_sent_at_every_keystroke_surfaces_its_message_after_typing_then_blur()
    {
        // An async Validate: delegate on a nested string field that delays past a regex pre-check, the
        // field sent at every keystroke. The browser-side
        // flow is `input * N` (OnInput per keystroke, no validation because not yet touched) then
        // `change` once on blur (touches + validates async). The async validator awaits 300ms and
        // returns the undeliverable message; the post-handler re-render must include the message.
        // This is the same path the E2E test exercises — but in unit form so we can tell whether
        // the failure is render-pipeline or Server-WS-pipeline.
        var m = new StorefrontModel { Address = new StorefrontAddress { PostalCode = "" } };

        var page = Rendered.Render(() => Form.Model(m)[
            Input.Bind(() => m.Address.PostalCode)
                .Debounce(TimeSpan.Zero)
                .Validate(async v =>
                {
                    if (string.IsNullOrWhiteSpace(v))
                    {
                        return new[] { "Postal code is required." };
                    }

                    if (!Regex.IsMatch(v, @"^\d{5}$"))
                    {
                        return new[] { "Postal code must be 5 digits." };
                    }

                    await Task.Delay(50, Current.Cancellation).ConfigureAwait(false);
                    return v == "99999" ? new[] { "We don't ship to this area." } : Array.Empty<string>();
                }),
            Validation.Message.Template(msgs => [.. msgs.Select((s, i) => Div.Class("err").Key(i)[s])])
                .For(() => m.Address.PostalCode)
        ]);

        var initial = page.Render();
        var inputId = page.HandlerId("input");
        var changeId = page.HandlerId("change");

        // Simulate typing "99999" one character at a time via OnInput. None of these should
        // produce validation messages — the field isn't touched yet.
        foreach (var partial in new[] { "9", "99", "999", "9999", "99999" })
        {
            await page.Invoke(inputId!, $"{{\"value\":\"{partial}\"}}");
        }

        Assert.DoesNotContain("don't ship", page.Render());

        // Blur with the final value — OnChange handler touches + runs async validator.
        await page.Invoke(changeId!, "{\"value\":\"99999\"}");

        var afterBlur = page.Render();

        Assert.Contains("ship to this area", afterBlur);
    }

    [Fact]
    public async Task A_keystroke_on_a_touched_nested_field_sent_at_every_keystroke_clears_the_async_error_message()
    {
        // The post-touch keystroke flow of a field sent at every keystroke: after the async
        // validator's first message lands, typing a corrected value must clear the message via
        // OnInput re-validation — "type 99999, see error; type 12345, see error clear after async settles".
        var m = new StorefrontModel { Address = new StorefrontAddress { PostalCode = "" } };

        var page = Rendered.Render(() => Form.Model(m)[
            Input.Bind(() => m.Address.PostalCode)
                .Debounce(TimeSpan.Zero)
                .Validate(async v =>
                {
                    if (string.IsNullOrWhiteSpace(v))
                    {
                        return new[] { "Postal code is required." };
                    }

                    if (!Regex.IsMatch(v, @"^\d{5}$"))
                    {
                        return new[] { "Postal code must be 5 digits." };
                    }

                    await Task.Delay(20, Current.Cancellation).ConfigureAwait(false);
                    return v == "99999" ? new[] { "We don't ship to this area." } : Array.Empty<string>();
                }),
            Validation.Message.Template(msgs => [.. msgs.Select((s, i) => Div.Class("err").Key(i)[s])])
                .For(() => m.Address.PostalCode)
        ]);

        var initial = page.Render();
        var inputId = page.HandlerId("input");
        var changeId = page.HandlerId("change");

        // Step 1: blur with "99999" → undeliverable message lands.
        await page.Invoke(inputId!, "{\"value\":\"99999\"}");

        await page.Invoke(changeId!, "{\"value\":\"99999\"}");

        Assert.Contains("ship to this area", page.Render());

        // Step 2: now-touched field, type a valid value via OnInput. Async validator runs and
        // returns success; the message must clear.
        await page.Invoke(inputId!, "{\"value\":\"12345\"}");

        Assert.DoesNotContain("ship to this area", page.Render());
    }

    [Fact]
    public async Task Submitting_after_a_valid_fill_of_async_nested_fields_takes_the_valid_path()
    {
        // Mirrors the showcase submit path: fill nested+root fields with valid values, then
        // simulate submit. The submit bridge calls ctx.TouchAllRegisteredFields() and
        // ctx.Validate() — every async per-field validator must run on the form's
        // EditContext (not a stray sub-object context) for OnSubmit to fire.
        var m = new StorefrontModel { CustomerName = "", Address = new StorefrontAddress { PostalCode = "" } };
        string? submitted = null;

        var page = Rendered.Render(() => Form.Model(m).OnSubmit(mm => submitted = $"Charged to {mm.CustomerName}")[
            Input.Bind(() => m.CustomerName)
                .Validate(v => string.IsNullOrWhiteSpace(v) ? new[] { "Name required" } : Array.Empty<string>()),
            Input.Bind(() => m.Address.PostalCode)
                .Validate(async v =>
                {
                    if (string.IsNullOrWhiteSpace(v))
                    {
                        return new[] { "Postal required" };
                    }

                    await Task.Delay(20, Current.Cancellation).ConfigureAwait(false);
                    return Array.Empty<string>();
                })
        ]);

        // Two inputs → two on-change handlers, in document order.
        var changeIds = page.HandlerIds("change");
        var nameChangeId = changeIds[0];
        var postalChangeId = changeIds[1];
        Assert.NotNull(postalChangeId);

        await page.Invoke(nameChangeId!, "{\"value\":\"Ada\"}");

        await page.Invoke(postalChangeId!, "{\"value\":\"12345\"}");

        var submitId = page.HandlerId("submit");
        await page.Invoke(submitId!, "{}");

        Assert.Equal("Charged to Ada", submitted);
    }

    [Fact]
    public async Task A_blur_on_a_nested_field_surfaces_the_inline_message_in_the_html()
    {
        // End-to-end coverage: after blur, the post-handler re-render must include the
        // validation message in the produced HTML. ContextCapture-style tests only prove the
        // form's EditContext has the message; this one proves Validation.Message's read path
        // (EditContextScope.Current) actually resolves to the same context the handler wrote
        // to during the re-render that follows the event dispatch.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Validate(v =>
                    string.IsNullOrEmpty(v) ? new[] { "street required" } : Array.Empty<string>()),
            Validation.Message.Template(msgs => [.. msgs.Select((m, i) => Div.Class("err").Key(i)[m])])
                .For(() => p.Address.Street)
        ]);

        var initial = page.Render();

        Assert.DoesNotContain("street required", initial);

        var changeId = page.HandlerId("change");

        await page.Invoke(changeId!, "{\"value\":\"\"}");

        var afterBlur = page.Render();

        Assert.Contains("street required", afterBlur);
    }

    [Fact]
    public async Task The_first_keystroke_after_a_refused_value_on_a_nested_field_clears_the_message_in_the_html()
    {
        // After a refused value produces a message, the first keystroke of the correction — all a field
        // that waits for the next action hears of the typing — must clear it in the next render's HTML.
        var p = new Person { Name = "Ada", Address = new Address { Street = "" } };

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Street)
                .Validate(v =>
                    v.Length < 3 ? new[] { "too short" } : Array.Empty<string>()),
            Validation.Message.Template(msgs => [.. msgs.Select((m, i) => Div.Class("err").Key(i)[m])])
                .For(() => p.Address.Street)
        ]);

        var initial = page.Render();
        var changeId = page.HandlerId("change");

        await page.Invoke(changeId!, "{\"value\":\"\"}");

        Assert.Contains("too short", page.Render());

        var editId = page.HandlerId("edit");

        await page.Invoke(editId!, "{\"type\":\"edit\"}");

        var afterKeystroke = page.Render();

        Assert.DoesNotContain("too short", afterKeystroke);
    }

    [Fact]
    public async Task A_deep_chain_bindings_terminal_owner_validates_on_change()
    {
        // The walker is BFS over public properties — confirm a two-hop chain still resolves.
        var p = new Person
        {
            Name = "Ada",
            Address = new Address { Street = "x", Postal = new PostalInfo { Code = "" } }
        };
        EditContext? captured = null;

        var page = Rendered.Render(() => Form.Model(p)[
            Input.Bind(() => p.Address.Postal.Code)
                .Validate(v =>
                    string.IsNullOrEmpty(v) ? new[] { "postal required" } : Array.Empty<string>()),
            Test.EditContextProbe(ctx => captured = ctx)
        ]);

        await page.On("input").Change("");

        Assert.NotNull(captured);
        Assert.Contains("postal required",
            captured!.GetValidationMessages(new FieldIdentifier(p.Address.Postal!, nameof(PostalInfo.Code))));
    }

    private sealed class StorefrontModel
    {
        public string CustomerName { get; set; } = "";
        public StorefrontAddress Address { get; set; } = new();
    }

    private sealed class StorefrontAddress
    {
        public string PostalCode { get; set; } = "";
    }

    private sealed class Person
    {
        public string Name { get; set; } = "";
        public Address Address { get; set; } = new();
    }

    private sealed class Address
    {
        public string Street { get; set; } = "";
        public PostalInfo? Postal { get; set; }
    }

    private sealed class PostalInfo
    {
        public string Code { get; set; } = "";
    }
}
