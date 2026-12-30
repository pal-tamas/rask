# Input

A text input component for forms and user data entry with built-in styling and accessibility features.

<!-- example:input-demo *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-demo-api-key")["API Key"],
    Ui.Input.Id("input-demo-api-key").Type(InputType.Password).Placeholder("sk-..."),
    Ui.FieldDescription["Your API key is encrypted and stored securely."]
]
```

## Usage

```csharp
Ui.Input
```

## Basic

<!-- example:input-basic *:max-w-xs -->

```csharp
Ui.Input.Placeholder("Enter text")
```

## Field

Use `Field`, `FieldLabel`, and `FieldDescription` to create an input with a
label and description.

<!-- example:input-field *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-field-username")["Username"],
    Ui.Input.Id("input-field-username").Type(InputType.Text).Placeholder("Enter your username"),
    Ui.FieldDescription["Choose a unique username for your account."]
]
```

## Field Group

Use `FieldGroup` to show multiple `Field` blocks and to build forms.

<!-- example:input-fieldgroup *:max-w-xs -->

```csharp
Ui.FieldGroup[
    Ui.Field[
        Ui.FieldLabel.For("fieldgroup-name")["Name"],
        Ui.Input.Id("fieldgroup-name").Placeholder("Jordan Lee")
    ],
    Ui.Field[
        Ui.FieldLabel.For("fieldgroup-email")["Email"],
        Ui.Input.Id("fieldgroup-email").Type(InputType.Email).Placeholder("name@example.com"),
        Ui.FieldDescription["We'll send updates to this address."]
    ],
    Ui.Field.Horizontal[
        Ui.Button.Outline.Reset["Reset"],
        Ui.Button.Submit["Submit"]
    ]
]
```

## Disabled

Use `.Disabled` to disable the input.

<!-- example:input-disabled *:max-w-xs -->

```csharp
Ui.Field.Data(("disabled", "true"))[
    Ui.FieldLabel.For("input-demo-disabled")["Email"],
    Ui.Input.Id("input-demo-disabled").Type(InputType.Email).Placeholder("Email").Disabled(),
    Ui.FieldDescription["This field is currently disabled."]
]
```

`.Disabled()` on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.

## Invalid

<!-- example:input-invalid *:max-w-xs -->

```csharp
Ui.Field.Data(("invalid", "true"))[
    Ui.FieldLabel.For("input-invalid")["Invalid Input"],
    Ui.Input.Id("input-invalid").Placeholder("Error").Aria(("invalid", "true")),
    Ui.FieldDescription["This field contains validation errors."]
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## File

Use `.Type(InputType.File)` to create a file input.

<!-- example:input-file *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("picture")["Picture"],
    Ui.Input.Id("picture").Type(InputType.File),
    Ui.FieldDescription["Select a picture to upload."]
]
```

## Inline

Use `Field` with `.Horizontal` to create an inline input. Pair with `Button` to create a search input with a button.

<!-- example:input-inline *:max-w-xs -->

```csharp
Ui.Field.Horizontal[
    Ui.Input.Type(InputType.Search).Placeholder("Search..."),
    Ui.Button["Search"]
]
```

## Grid

Use a grid layout to place multiple inputs side by side.

<!-- example:input-grid p-6 -->

```csharp
Ui.FieldGroup.Class("grid max-w-sm grid-cols-2")[
    Ui.Field[
        Ui.FieldLabel.For("first-name")["First Name"],
        Ui.Input.Id("first-name").Placeholder("Jordan")
    ],
    Ui.Field[
        Ui.FieldLabel.For("last-name")["Last Name"],
        Ui.Input.Id("last-name").Placeholder("Lee")
    ]
]
```

## Required

Use the `required` attribute to indicate required inputs.

<!-- example:input-required *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-required")[
        "Required Field ",
        Span.Class("text-destructive")["*"]
    ],
    Ui.Input.Id("input-required").Placeholder("This field is required").Required(),
    Ui.FieldDescription["This field must be filled out."]
]
```

## Badge

Use `Badge` in the label to highlight a recommended field.

<!-- example:input-badge *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-badge")[
        "Webhook URL ",
        Ui.Badge.Secondary.Class("ml-auto")["Beta"]
    ],
    Ui.Input.Id("input-badge").Type(InputType.Url).Placeholder("https://api.example.com/webhook")
]
```

## Input Group

To add icons, text, or buttons inside an input, use the `InputGroup` component. See the [Input Group](input-group.md) component for more examples.

<!-- example:input-input-group *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-group-url")["Website URL"],
    Ui.InputGroup[
        Ui.InputGroupInput.Id("input-group-url").Placeholder("example.com"),
        Ui.InputGroupAddon[
            Ui.InputGroupText["https://"]
        ],
        Ui.InputGroupAddon.InlineEnd[Lucide.Info]
    ]
]
```

## Button Group

To add buttons to an input, use the `ButtonGroup` component. See the [Button Group](button-group.md) component for more examples.

<!-- example:input-button-group *:max-w-xs -->

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-button-group")["Search"],
    Ui.ButtonGroup[
        Ui.Input.Id("input-button-group").Placeholder("Type to search..."),
        Ui.Button.Outline["Search"]
    ]
]
```

## Form

A full form example with multiple inputs, a select, and a button.

<!-- example:input-form min-h-[32rem] -->

```csharp
private readonly Answers _answers = new();

protected override Component? Render()
{
    var countries = new[]
    {
        new { Label = "United States", Value = "us" },
        new { Label = "United Kingdom", Value = "uk" },
        new { Label = "Canada", Value = "ca" },
    };

    return Form.Model(_answers).OnSubmit(_ => { }).Class("w-full max-w-sm")[
        Ui.FieldGroup[
            Ui.Field[
                Ui.FieldLabel.For("form-name")["Name"],
                Ui.Input.Bind(() => _answers.Name).Id("form-name").Type(InputType.Text).Placeholder("Evil Rabbit")
            ],
            Ui.Field[
                Ui.FieldLabel.For("form-email")["Email"],
                Ui.Input.Bind(() => _answers.Email).Id("form-email").Type(InputType.Email).Placeholder("john@example.com"),
                Ui.FieldDescription["We'll never share your email with anyone."]
            ],
            Div.Class("grid grid-cols-2 gap-4")[
                Ui.Field[
                    Ui.FieldLabel.For("form-phone")["Phone"],
                    Ui.Input.Bind(() => _answers.Phone).Id("form-phone").Type(InputType.Tel).Placeholder("+1 (555) 123-4567")
                ],
                Ui.Field[
                    Ui.FieldLabel.For("form-country")["Country"],
                    Ui.Select.Value("us")[
                        Ui.SelectTrigger.Id("form-country")[Ui.SelectValue],
                        Ui.SelectContent[
                            Ui.SelectGroup[
                                countries.Select(country => Ui.SelectItem.Key(country.Value).Value(country.Value)[country.Label])
                            ]
                        ]
                    ]
                ]
            ],
            Ui.Field[
                Ui.FieldLabel.For("form-address")["Address"],
                Ui.Input.Bind(() => _answers.Address).Id("form-address").Type(InputType.Text).Placeholder("123 Main St")
            ],
            Ui.Field.Horizontal[
                Ui.Button.Outline["Cancel"],
                Ui.Button.Submit["Submit"]
            ]
        ]
    ];
}

private sealed class Answers
{
    public string Name { get; set; } = "";

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Address { get; set; }
}
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Input

shadcn's `Input`. `Ui.Input.Bind(() => order.Name)` two-way binds it; inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.ReadOnly` | `bool` | Whether it is shown and can't be changed. |
| `.Required` | `bool` | Whether the browser asks for it before it submits. |
| `.Autofocus` | `bool` | Whether it takes the focus as it arrives. |
| `.MaxLength` | `int` | The most characters it takes. |
| `.Pattern` | `string` | The regular expression the browser holds what is typed against, before it submits. |
| `.Autocomplete` | `string` | What the browser may fill it with. |
| `.Type` | `InputType` | What it is for: an e-mail address, a password, a file. |
| `.Live` | `bool` | In a bound field: writes the member as the reader types. |
| `.Blur` | `bool` | In a bound field: writes the member as the reader leaves it. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
