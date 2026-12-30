# Input OTP

Accessible one-time password component with copy-paste functionality.

<!-- example:input-otp-demo -->

```csharp
Ui.InputOTP.Value("123456").MaxLength(6)[
    Ui.InputOTPGroup[
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot
    ]
]
```

## Usage

```csharp
Ui.InputOTP.MaxLength(6)[
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot],
    Ui.InputOTPSeparator,
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot]
]
```

## Composition

Use the following composition to build an `InputOTP`:

```text
InputOTP
├── InputOTPGroup
│   ├── InputOTPSlot
│   ├── InputOTPSlot
│   └── InputOTPSlot
├── InputOTPSeparator
├── InputOTPGroup
│   ├── InputOTPSlot
│   ├── InputOTPSlot
│   └── InputOTPSlot
├── InputOTPSeparator
└── InputOTPGroup
    ├── InputOTPSlot
    └── InputOTPSlot
```

## Pattern

Use `.Pattern` to define a custom pattern for the OTP input.

```csharp
Ui.InputOTP.MaxLength(6).DigitsAndChars["..."]
```

<!-- example:input-otp-pattern -->

```csharp
Ui.Field.Class("w-fit")[
    Ui.FieldLabel.For("digits-only")["Digits Only"],
    Ui.InputOTP.Id("digits-only").MaxLength(6).Digits[
        Ui.InputOTPGroup[
            Ui.InputOTPSlot,
            Ui.InputOTPSlot,
            Ui.InputOTPSlot,
            Ui.InputOTPSlot,
            Ui.InputOTPSlot,
            Ui.InputOTPSlot
        ]
    ]
]
```

## Separator

Use the `InputOTPSeparator` component to add a separator between input groups.

<!-- example:input-otp-separator -->

```csharp
Ui.InputOTP.MaxLength(6)[
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot],
    Ui.InputOTPSeparator,
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot],
    Ui.InputOTPSeparator,
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot]
]
```

## Disabled

Use `.Disabled` to disable the input.

<!-- example:input-otp-disabled -->

```csharp
Ui.InputOTP.Value("123456").Id("disabled").MaxLength(6).Disabled()[
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot],
    Ui.InputOTPSeparator,
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot]
]
```

## Controlled

<!-- example:input-otp-controlled -->

```csharp
private string Value { get; set; } = "";

protected override Component? Render() =>
    Div.Class("space-y-2")[
        Ui.InputOTP.Bind(() => Value).Live().MaxLength(6)[
            Ui.InputOTPGroup[
                Ui.InputOTPSlot,
                Ui.InputOTPSlot,
                Ui.InputOTPSlot,
                Ui.InputOTPSlot,
                Ui.InputOTPSlot,
                Ui.InputOTPSlot
            ]
        ],
        Div.Class("text-center text-sm")[Value == "" ? "Enter your one-time password." : $"You entered: {Value}"]
    ];
```

`Bind` writes the code to a member with every character.

## Invalid

<!-- example:input-otp-invalid -->

```csharp
private string Value { get; set; } = "000000";

protected override Component? Render() =>
    Ui.InputOTP.Bind(() => Value).Live().MaxLength(6)[
        Ui.InputOTPGroup[Ui.InputOTPSlot.Aria(("invalid", "true")), Ui.InputOTPSlot.Aria(("invalid", "true"))],
        Ui.InputOTPSeparator,
        Ui.InputOTPGroup[Ui.InputOTPSlot.Aria(("invalid", "true")), Ui.InputOTPSlot.Aria(("invalid", "true"))],
        Ui.InputOTPSeparator,
        Ui.InputOTPGroup[Ui.InputOTPSlot.Aria(("invalid", "true")), Ui.InputOTPSlot.Aria(("invalid", "true"))]
    ];
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Four Digits

A common pattern for PIN codes. This uses `.Pattern(REGEXP_ONLY_DIGITS)`.

<!-- example:input-otp-four-digits -->

```csharp
Ui.InputOTP.MaxLength(4).Digits[
    Ui.InputOTPGroup[
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot,
        Ui.InputOTPSlot
    ]
]
```

## Alphanumeric

Use `REGEXP_ONLY_DIGITS_AND_CHARS` to accept both letters and numbers.

<!-- example:input-otp-alphanumeric -->

```csharp
Ui.InputOTP.MaxLength(6).DigitsAndChars[
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot],
    Ui.InputOTPSeparator,
    Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot]
]
```

## Form

<!-- example:input-otp-form min-h-[30rem] -->

```csharp
Ui.Card.Class("mx-auto max-w-md")[
    Ui.CardHeader[
        Ui.CardTitle["Verify your login"],
        Ui.CardDescription[
            "Enter the verification code we sent to your email address: ",
            Span.Class("font-medium")["m@example.com"],
            "."
        ]
    ],
    Ui.CardContent[
        Ui.Field[
            Div.Class("flex items-center justify-between")[
                Ui.FieldLabel.For("otp-verification")["Verification code"],
                Ui.Button.Outline.Xs[Lucide.RefreshCw, "Resend Code"]
            ],
            Ui.InputOTP.MaxLength(6).Id("otp-verification").Required()[
                Ui.InputOTPGroup.Class("*:data-[slot=input-otp-slot]:h-12 *:data-[slot=input-otp-slot]:w-11 *:data-[slot=input-otp-slot]:text-xl")[
                    Ui.InputOTPSlot,
                    Ui.InputOTPSlot,
                    Ui.InputOTPSlot
                ],
                Ui.InputOTPSeparator.Class("mx-2"),
                Ui.InputOTPGroup.Class("*:data-[slot=input-otp-slot]:h-12 *:data-[slot=input-otp-slot]:w-11 *:data-[slot=input-otp-slot]:text-xl")[
                    Ui.InputOTPSlot,
                    Ui.InputOTPSlot,
                    Ui.InputOTPSlot
                ]
            ],
            Ui.FieldDescription[
                A.Href("#")["I no longer have access to this email address."]
            ]
        ]
    ],
    Ui.CardFooter[
        Ui.Field[
            Ui.Button.Submit.Class("w-full")["Verify"],
            Div.Class("text-sm text-muted-foreground")[
                "Having trouble signing in? ",
                A.Href("#").Class("underline underline-offset-4 transition-colors hover:text-primary")["Contact support"]
            ]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### InputOTP

shadcn's `InputOTP`: a code of a few characters, each in a cell of its own. `Ui.InputOTP.Bind(() => r.Code)` writes it to a member.

| Step | Takes | |
|---|---|---|
| `.MaxLength` | `int` | How many characters the code has, where no cells are written; six when unset. |
| `.Pattern` | `.Digits` `.Chars` `.DigitsAndChars` | What it is made of: `.Digits`, `.Chars`, or both. |
| `.Required` | `bool` | Whether the browser asks for every character before it submits. |
| `.OnComplete` | `Callback<string>` | Runs with the code once its last character is typed. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Live` | `bool` | Whether the member hears every character. Unset, it hears the code with the next press or submit. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### InputOTPGroup

shadcn's `InputOTPGroup`: a `<div>`.

### InputOTPSlot

shadcn's `InputOTPSlot`: one character of the code. Which one is said by where it stands.

### InputOTPSeparator

shadcn's `InputOTPSeparator`: a `<div>`.
