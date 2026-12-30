# Combobox

Autocomplete input with a list of suggestions.

<!-- example:combobox-demo -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework"),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

## Usage

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework"),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

`Class` is the box's; every other step is the input's.

Its rows are handed to `Items`, and its parts are drawn by itself. Written parts take their place: `Ui.ComboboxInput`, `Ui.ComboboxContent` with `Ui.ComboboxEmpty` and `Ui.ComboboxList`, and in that a `Ui.ComboboxItem` for each row drawn otherwise than as words.

### Simple

A single-line input and a flat list (see [Basic](#basic)).

```text
Combobox
├── ComboboxInput
└── ComboboxContent
    ├── ComboboxEmpty
    └── ComboboxList
        ├── ComboboxItem
        └── ComboboxItem
```

### With chips

Multi-select with `multiple`, chips, and a chips input (see [Multiple](#multiple)).

```text
Combobox
├── ComboboxChips
│   ├── ComboboxValue
│   │   └── ComboboxChip
│   └── ComboboxChipsInput
└── ComboboxContent
    ├── ComboboxEmpty
    └── ComboboxList
        ├── ComboboxItem
        └── ComboboxItem
```

### With groups and collection

Nested items per group using `ComboboxCollection` inside each `ComboboxGroup`, with a separator between groups (see [Groups](#groups)).

```text
Combobox
├── ComboboxInput
└── ComboboxContent
    ├── ComboboxEmpty
    └── ComboboxList
        ├── ComboboxGroup
        │   ├── ComboboxLabel
        │   └── ComboboxCollection
        │       ├── ComboboxItem
        │       └── ComboboxItem
        ├── ComboboxSeparator
        └── ComboboxGroup
            ├── ComboboxLabel
            └── ComboboxCollection
                ├── ComboboxItem
                └── ComboboxItem
```

## Custom Items

Use `itemToStringValue` when your items are objects.

```csharp
private static Framework[] Frameworks =>
[
    new("Next.js", "next"),
    new("SvelteKit", "sveltekit"),
    new("Nuxt", "nuxt"),
];

protected override Component? Render() =>
    Ui.Combobox[
        Ui.ComboboxInput.Placeholder("Select a framework"),
        Ui.ComboboxContent[
            Ui.ComboboxEmpty["No items found."],
            Ui.ComboboxList[
                Frameworks.Select(framework => Ui.ComboboxItem.Key(framework.Value).Value(framework.Value).Text(framework.Label)[framework.Label])
            ]
        ]
    ];

private sealed record Framework(string Label, string Value);
```

## Multiple Selection

Use `multiple` with chips for multi-select behavior.

```csharp
private List<string> Value { get; set; } = [];

protected override Component? Render()
{
    string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

    return Ui.Combobox.Bind(() => Value)[
        Ui.ComboboxChips[
            Ui.ComboboxValue[
                Value.Select(item => Ui.ComboboxChip.Key(item)[item])
            ],
            Ui.ComboboxChipsInput.Placeholder("Add framework")
        ],
        Ui.ComboboxContent[
            Ui.ComboboxEmpty["No items found."],
            Ui.ComboboxList[
                frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
            ]
        ]
    ];
}
```

## Basic

A simple combobox with a list of frameworks.

<!-- example:combobox-basic -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework"),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

## Multiple

A combobox with multiple selection using `multiple` and `ComboboxChips`.

<!-- example:combobox-multiple -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox.Value(new[] { frameworks[0] })[
    Ui.ComboboxChips.Class("w-full max-w-xs")[
        Ui.ComboboxValue,
        Ui.ComboboxChipsInput
    ],
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

## Clear Button

Use `.ShowClear` to show a clear button.

<!-- example:combobox-clear -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox.Value(frameworks[0])[
    Ui.ComboboxInput.Placeholder("Select a framework").ShowClear(),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

## Groups

Use `ComboboxGroup` and `ComboboxSeparator` to group items.

<!-- example:combobox-groups -->

```csharp
var timezones = new[]
{
    new { Value = "Americas", Items = new[] { "(GMT-5) New York", "(GMT-8) Los Angeles", "(GMT-6) Chicago", "(GMT-5) Toronto", "(GMT-8) Vancouver", "(GMT-3) São Paulo" } },
    new { Value = "Europe", Items = new[] { "(GMT+0) London", "(GMT+1) Paris", "(GMT+1) Berlin", "(GMT+1) Rome", "(GMT+1) Madrid", "(GMT+1) Amsterdam" } },
    new { Value = "Asia/Pacific", Items = new[] { "(GMT+9) Tokyo", "(GMT+8) Shanghai", "(GMT+8) Singapore", "(GMT+4) Dubai", "(GMT+11) Sydney", "(GMT+9) Seoul" } },
};

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a timezone"),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No timezones found."],
        Ui.ComboboxList[
            timezones.Select((group, i) => Ui.ComboboxGroup.Key(group.Value)[
                Ui.ComboboxLabel[group.Value],
                group.Items.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item]),
                i < timezones.Length - 1 ? Ui.ComboboxSeparator : null
            ])
        ]
    ]
];
```

## Custom Items

You can render a custom component inside `ComboboxItem`.

<!-- example:combobox-custom -->

```csharp
var countries = new[]
{
    new { Code = "", Value = "", Continent = "", Label = "Select country" },
    new { Code = "ar", Value = "argentina", Continent = "South America", Label = "Argentina" },
    new { Code = "au", Value = "australia", Continent = "Oceania", Label = "Australia" },
    new { Code = "br", Value = "brazil", Continent = "South America", Label = "Brazil" },
    new { Code = "ca", Value = "canada", Continent = "North America", Label = "Canada" },
    new { Code = "cn", Value = "china", Continent = "Asia", Label = "China" },
    new { Code = "co", Value = "colombia", Continent = "South America", Label = "Colombia" },
    new { Code = "eg", Value = "egypt", Continent = "Africa", Label = "Egypt" },
    new { Code = "fr", Value = "france", Continent = "Europe", Label = "France" },
    new { Code = "de", Value = "germany", Continent = "Europe", Label = "Germany" },
    new { Code = "it", Value = "italy", Continent = "Europe", Label = "Italy" },
    new { Code = "jp", Value = "japan", Continent = "Asia", Label = "Japan" },
    new { Code = "ke", Value = "kenya", Continent = "Africa", Label = "Kenya" },
    new { Code = "mx", Value = "mexico", Continent = "North America", Label = "Mexico" },
    new { Code = "nz", Value = "new-zealand", Continent = "Oceania", Label = "New Zealand" },
    new { Code = "ng", Value = "nigeria", Continent = "Africa", Label = "Nigeria" },
    new { Code = "za", Value = "south-africa", Continent = "Africa", Label = "South Africa" },
    new { Code = "kr", Value = "south-korea", Continent = "Asia", Label = "South Korea" },
    new { Code = "gb", Value = "united-kingdom", Continent = "Europe", Label = "United Kingdom" },
    new { Code = "us", Value = "united-states", Continent = "North America", Label = "United States" },
};

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Search countries..."),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No countries found."],
        Ui.ComboboxList[
            countries.Where(country => country.Code != "").Select(country => Ui.ComboboxItem.Key(country.Code).Value(country.Value).Text(country.Label)[
                Ui.Item.Xs.Class("p-0")[
                    Ui.ItemContent[
                        Ui.ItemTitle.Class("whitespace-nowrap")[country.Label],
                        Ui.ItemDescription[
                            country.Continent,
                            " (",
                            country.Code,
                            ")"
                        ]
                    ]
                ]
            ])
        ]
    ]
];
```

## Invalid

<!-- example:combobox-invalid -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework").Aria(("invalid", "true")),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Disabled

Use `.Disabled` to disable the combobox.

<!-- example:combobox-disabled -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework").Disabled(),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

## Auto Highlight

<!-- example:combobox-auto-highlight -->

```csharp
string[] frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a framework"),
    Ui.ComboboxContent[
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            frameworks.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
        ]
    ]
];
```

The first row found is lit as the reader types, and Enter picks it.

## Popup

Move the `ComboboxInput` inside the `ComboboxContent`.

<!-- example:combobox-popup -->

```csharp
var countries = new[]
{
    new { Code = "", Value = "", Continent = "", Label = "Select country" },
    new { Code = "ar", Value = "argentina", Continent = "South America", Label = "Argentina" },
    new { Code = "au", Value = "australia", Continent = "Oceania", Label = "Australia" },
    new { Code = "br", Value = "brazil", Continent = "South America", Label = "Brazil" },
    new { Code = "ca", Value = "canada", Continent = "North America", Label = "Canada" },
    new { Code = "cn", Value = "china", Continent = "Asia", Label = "China" },
    new { Code = "co", Value = "colombia", Continent = "South America", Label = "Colombia" },
    new { Code = "eg", Value = "egypt", Continent = "Africa", Label = "Egypt" },
    new { Code = "fr", Value = "france", Continent = "Europe", Label = "France" },
    new { Code = "de", Value = "germany", Continent = "Europe", Label = "Germany" },
    new { Code = "it", Value = "italy", Continent = "Europe", Label = "Italy" },
    new { Code = "jp", Value = "japan", Continent = "Asia", Label = "Japan" },
    new { Code = "ke", Value = "kenya", Continent = "Africa", Label = "Kenya" },
    new { Code = "mx", Value = "mexico", Continent = "North America", Label = "Mexico" },
    new { Code = "nz", Value = "new-zealand", Continent = "Oceania", Label = "New Zealand" },
    new { Code = "ng", Value = "nigeria", Continent = "Africa", Label = "Nigeria" },
    new { Code = "za", Value = "south-africa", Continent = "Africa", Label = "South Africa" },
    new { Code = "kr", Value = "south-korea", Continent = "Asia", Label = "South Korea" },
    new { Code = "gb", Value = "united-kingdom", Continent = "Europe", Label = "United Kingdom" },
    new { Code = "us", Value = "united-states", Continent = "North America", Label = "United States" },
};

return Ui.Combobox.Value(countries[0].Value)[
    Ui.ComboboxTrigger[Ui.Button.Outline.Class("w-64 justify-between font-normal")[Ui.ComboboxValue]],
    Ui.ComboboxContent[
        Ui.ComboboxInput.ShowTrigger(false).Placeholder("Search"),
        Ui.ComboboxEmpty["No items found."],
        Ui.ComboboxList[
            countries.Select(item => Ui.ComboboxItem.Key(item.Code).Value(item.Value)[item.Label])
        ]
    ]
];
```

## Input Group

You can add an addon to the combobox by using the `InputGroupAddon` component inside the `ComboboxInput`.

<!-- example:combobox-input-group -->

```csharp
var timezones = new[]
{
    new { Value = "Americas", Items = new[] { "(GMT-5) New York", "(GMT-8) Los Angeles", "(GMT-6) Chicago", "(GMT-5) Toronto", "(GMT-8) Vancouver", "(GMT-3) São Paulo" } },
    new { Value = "Europe", Items = new[] { "(GMT+0) London", "(GMT+1) Paris", "(GMT+1) Berlin", "(GMT+1) Rome", "(GMT+1) Madrid", "(GMT+1) Amsterdam" } },
    new { Value = "Asia/Pacific", Items = new[] { "(GMT+9) Tokyo", "(GMT+8) Shanghai", "(GMT+8) Singapore", "(GMT+4) Dubai", "(GMT+11) Sydney", "(GMT+9) Seoul" } },
};

return Ui.Combobox[
    Ui.ComboboxInput.Placeholder("Select a timezone")[
        Ui.InputGroupAddon[Lucide.Globe]
    ],
    Ui.ComboboxContent.AlignOffset(-28).Class("w-60")[
        Ui.ComboboxEmpty["No timezones found."],
        Ui.ComboboxList[
            timezones.Select(group => Ui.ComboboxGroup.Key(group.Value)[
                Ui.ComboboxLabel[group.Value],
                group.Items.Select(item => Ui.ComboboxItem.Key(item).Value(item)[item])
            ])
        ]
    ]
];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ComboboxValue

shadcn's `ComboboxValue`: what is chosen. In the button of a combobox its words; among `Ui.ComboboxChips` a chip for each answer.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |

### ComboboxTrigger

shadcn's `ComboboxTrigger`: a button that opens the list: the combobox itself where its input stands inside the list, else only an arrow beside that input.

### ComboboxClear

shadcn's `ComboboxClear`: the button that takes off what is chosen, there while something is.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether it can't be pressed. |

### ComboboxInput

shadcn's `ComboboxInput`: the field the reader types into, with the button that opens the list. Inside a `Ui.ComboboxContent` it searches the open list.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |
| `.Disabled` | `bool` | Whether it takes no input. `false` when unset. |
| `.ShowTrigger` | `bool` | Whether the button that opens the list is drawn. `true` when unset. |
| `.ShowClear` | `bool` | Whether what is chosen can be cleared with a button. `false` when unset. |

### ComboboxContent

shadcn's `ComboboxContent`: what opens under the field. Left empty, it is the words for no match and the list, under an input where a button opens it.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `6` when unset. |
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |

### ComboboxList

shadcn's `ComboboxList`: the rows. Left empty, it draws the ones handed to `Items`, as many as its scroll shows.

### ComboboxItem

shadcn's `ComboboxItem`: one row, and the tick of a chosen one. What is written in it is what is drawn; `Text` is what it is found by when that is more than words.

| Step | Takes | |
|---|---|---|
| `.Value` | `object` | What the member holds once this is chosen; the words written inside when unset. |
| `.None` | `bool` | Whether choosing it chooses nothing: the first item of a select that may be left empty. |
| `.Text` | `string` | The words it is found and named by, when it draws more than words. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |

### ComboboxGroup

shadcn's `ComboboxGroup`.

### ComboboxLabel

shadcn's `ComboboxLabel`: a `<div>`.

### ComboboxEmpty

shadcn's `ComboboxEmpty`: what the list says when nothing matches.

### ComboboxSeparator

shadcn's `ComboboxSeparator`: a `<div>`.

### ComboboxChips

shadcn's `ComboboxChips`.

### ComboboxChip

shadcn's `ComboboxChip`: one answer of several, with the cross that takes it off. Backspace in the empty input takes the last one off.

| Step | Takes | |
|---|---|---|
| `.Value` | `object` | The answer it is; the words written inside when unset. |
| `.ShowRemove` | `bool` | Whether its cross is drawn. `true` when unset. |

### ComboboxChipsInput

shadcn's `ComboboxChipsInput`: what a combobox of several answers is typed into.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |

### Combobox

shadcn's `Combobox`: one row of many, found by typing. Inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |
| `.Disabled` | `bool` | Whether it can't be opened. |
| `.ShowClear` | `bool` | Whether what is chosen can be cleared with a button. Unset, it can where the member may be left empty. |
| `.Multiple` | `bool` | Whether it takes several answers. Bound to a member, a collection does. |
| `.Name` | `string` | The name its answer is posted under by a plain HTML form, a field for each of several. |
| `.Items` | `IChoiceSource<TKey>, Func<ChoiceRow<TKey>, IEnumerable<Component?>>?` | The rows, searched and paged where they are kept: `Company.Choices(c => c.Name)`. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
