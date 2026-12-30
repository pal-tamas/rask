# Textarea

Displays a form textarea or a component that looks like a textarea.

<!-- example:textarea-demo *:max-w-xs -->

```csharp
Ui.Textarea.Placeholder("Type your message here.")
```

## Usage

```csharp
Ui.Textarea
```

## Field

Use `Field`, `FieldLabel`, and `FieldDescription` to create a textarea with a label and description.

<!-- example:textarea-field *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("textarea-message")["Message"],
    Ui.FieldDescription["Enter your message below."],
    Ui.Textarea.Id("textarea-message").Placeholder("Type your message here.")
]
```

## Disabled

Use `.Disabled` to disable the textarea.

<!-- example:textarea-disabled *:max-w-xs -->

```csharp
Ui.Field.Data(("disabled", "true"))[
    Ui.FieldLabel.For("textarea-disabled")["Message"],
    Ui.Textarea.Id("textarea-disabled").Placeholder("Type your message here.").Disabled()
]
```

`.Disabled()` on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.

## Invalid

<!-- example:textarea-invalid *:max-w-xs -->

```csharp
Ui.Field.Data(("invalid", "true"))[
    Ui.FieldLabel.For("textarea-invalid")["Message"],
    Ui.Textarea.Id("textarea-invalid").Placeholder("Type your message here.").Aria(("invalid", "true")),
    Ui.FieldDescription["Please enter a valid message."]
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Button

Pair with `Button` to create a textarea with a submit button.

<!-- example:textarea-button *:max-w-xs -->

```csharp
Div.Class("grid w-full gap-2")[
    Ui.Textarea.Placeholder("Type your message here."),
    Ui.Button["Send message"]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Textarea

shadcn's `Textarea`, bound or plain as `UiInput` is.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.Rows` | `int` | How many lines it shows. |
| `.ReadOnly` | `bool` | Whether it is shown and can't be changed. |
| `.Autofocus` | `bool` | Whether it takes the focus as it arrives. |
| `.MaxLength` | `int` | The most characters it takes. |
| `.Live` | `bool` | In a bound field: writes the member as the reader types. |
| `.Blur` | `bool` | In a bound field: writes the member as the reader leaves it. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
