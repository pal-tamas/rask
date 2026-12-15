# Rask.Validation.FluentValidation

**FluentValidation for Rask forms and requests**, in [Rask](https://rask.sh/), a full-stack .NET web
framework for teams of any size. `Rask.Server` and `Rask.Wasm` reference it for you, so an app has nothing
to add.

- **Writing the validator is the registration.** A generator finds every `AbstractValidator<T>` in the app
  at compile time, and a form asks for the one that validates its model — nothing to declare in the form,
  nothing to wire in `Program.cs`.
- **No assembly scan.** Registration is emitted as a `[ModuleInitializer]`, so a WebAssembly app uses
  FluentValidation and still publishes trimmed.
- **Async rules work like sync ones.** Each validator is wrapped as an `IAsyncFieldValidator`, so a
  `MustAsync` uniqueness check runs per field; a validator with constructor dependencies is resolved from
  the scope.
- **Built-in rules speak Rask's catalog, Hungarian included.** `NotEmpty()` says what `[Required]` says,
  `MaximumLength(200)` what `[StringLength(200)]` says, `EmailAddress()`, `InclusiveBetween` and `Matches` what
  their attributes say; a rule the catalog has no sentence for keeps FluentValidation's own translation, and
  `WithMessage(…)` always wins.
- Validating one root-model field, when its value arrives, runs only that property's rules; submit runs every rule.
- **Rules inside the type.** `static void Rules(InlineValidator<T> rules)` on an aggregate, an entity, a form model of your own or a
  value object is registered like a validator class. On a Rask.Data aggregate the rules — written there or in an
  `AbstractValidator<T>` — work exactly like a DataAnnotations attribute: every save asks them, so a form over the
  aggregate's entry (`Form.For(Supplier.Create)`) asks them through its dry run as each field is left; a row's controls
  take their hints (`maxlength`, `min`/`max`), and they give the column its length, `NOT NULL` and `decimal(p, s)`.
- A validator in a referenced class library is registered explicitly:
  `RaskValidators.Register(typeof(Order), _ => new OrderValidator());`

## Install

```bash
dotnet add package Rask.Validation.FluentValidation
```

## Use

```csharp
public sealed class OrderValidator : AbstractValidator<OrderModel>
{
    public OrderValidator()
    {
        RuleFor(x => x.Product).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThanOrEqualTo(1).WithMessage("Quantity must be at least 1.");
    }
}
```

```csharp
Form.Model(_model).OnSubmit(m => _submission = "Ordered")[
    Input.Bind(() => _model.Product),
    Validation.Message.Template(errors => Span.Class("error")[errors[0]]).For(() => _model.Product),
    Input.Bind(() => _model.Quantity),
    Validation.Message.Template(errors => Span.Class("error")[errors[0]]).For(() => _model.Quantity),
    Button.Type(ButtonType.Submit)["Order"]
]
```

```csharp
public sealed partial class Supplier : Aggregate<SupplierId>
{
    public static Task<Supplier> Create(CreateRequest r) => Create<Supplier>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public string Name { get; private set; } = "";

    static void Rules(InlineValidator<Supplier> rules) =>
        rules.RuleFor(s => s.Name).NotEmpty().MaximumLength(200);
}
```

Depends on FluentValidation 12.x.

A form needs none of this for its own rules: `Input.Bind(…).Validate(v => …)` is built in. Reach for this
package when the rules already exist as `AbstractValidator<T>`, or must also run on a request.

Guides: [Validation](https://rask.sh/docs/guides/validation) ·
[Forms — validation](https://rask.sh/docs/guides/forms-validation)
