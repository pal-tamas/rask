# Select

Displays a list of options for the user to pick from—triggered by a button.

<!-- example:select-demo -->

```csharp
var items = new[]
{
    new { Label = "Apple", Value = "apple" },
    new { Label = "Banana", Value = "banana" },
    new { Label = "Blueberry", Value = "blueberry" },
    new { Label = "Grapes", Value = "grapes" },
    new { Label = "Pineapple", Value = "pineapple" },
};

return Ui.Select[
    Ui.SelectTrigger.Class("w-full max-w-48")[Ui.SelectValue.Placeholder("Select a fruit")],
    Ui.SelectContent[
        Ui.SelectGroup[
            Ui.SelectLabel["Fruits"],
            items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ]
    ]
];
```

## Usage

```csharp
var items = new[]
{
    new { Label = "Light", Value = "light" },
    new { Label = "Dark", Value = "dark" },
    new { Label = "System", Value = "system" },
};

return Ui.Select[
    Ui.SelectTrigger.Class("w-[180px]")[Ui.SelectValue.Placeholder("Theme")],
    Ui.SelectContent[
        Ui.SelectGroup[
            items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ]
    ]
];
```

An enum or a code offers its own values. Other rows are handed to `Items`, or written: `Ui.SelectTrigger` with a `Ui.SelectValue`, and `Ui.SelectContent` with a `Ui.SelectItem` for each. For rows of a table, found by typing, there is `Ui.Combobox`.

## Composition

Use the following composition to build a `Select`:

```text
Select
├── SelectTrigger
│   └── SelectValue
└── SelectContent
    ├── SelectGroup
    │   ├── SelectLabel
    │   ├── SelectItem
    │   └── SelectItem
    ├── SelectSeparator
    └── SelectGroup
        ├── SelectLabel
        ├── SelectItem
        └── SelectItem
```

## Align Item With Trigger

Use `alignItemWithTrigger` on `SelectContent` to control whether the selected item aligns with the trigger. When `true` (default), the popup positions so the selected item appears over the trigger. When `false`, the popup aligns to the trigger edge.

<!-- example:select-align-item -->

```csharp
private bool AlignItemWithTrigger { get; set; } = true;

protected override Component? Render()
{
    var items = new[]
    {
        new { Label = "Apple", Value = "apple" },
        new { Label = "Banana", Value = "banana" },
        new { Label = "Blueberry", Value = "blueberry" },
        new { Label = "Grapes", Value = "grapes" },
        new { Label = "Pineapple", Value = "pineapple" },
    };

    return Ui.FieldGroup.Class("w-full max-w-xs")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldLabel.For("align-item")["Align Item"],
                Ui.FieldDescription["Toggle to align the item with the trigger."]
            ],
            Ui.Switch.Bind(() => AlignItemWithTrigger).Id("align-item")
        ],
        Ui.Field[
            Ui.Select.Value("banana")[
                Ui.SelectTrigger[Ui.SelectValue.Placeholder("Select a fruit")],
                Ui.SelectContent.AlignItemWithTrigger(AlignItemWithTrigger)[
                    Ui.SelectGroup[
                        items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
                    ]
                ]
            ]
        ]
    ];
}
```

## Groups

Use `SelectGroup`, `SelectLabel`, and `SelectSeparator` to organize items.

<!-- example:select-groups -->

```csharp
var fruits = new[]
{
    new { Label = "Apple", Value = "apple" },
    new { Label = "Banana", Value = "banana" },
    new { Label = "Blueberry", Value = "blueberry" },
};
var vegetables = new[]
{
    new { Label = "Carrot", Value = "carrot" },
    new { Label = "Broccoli", Value = "broccoli" },
    new { Label = "Spinach", Value = "spinach" },
};

return Ui.Select[
    Ui.SelectTrigger.Class("w-full max-w-48")[Ui.SelectValue.Placeholder("Select a fruit")],
    Ui.SelectContent[
        Ui.SelectGroup[
            Ui.SelectLabel["Fruits"],
            fruits.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ],
        Ui.SelectSeparator,
        Ui.SelectGroup[
            Ui.SelectLabel["Vegetables"],
            vegetables.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ]
    ]
];
```

## Scrollable

A select with many items that scrolls.

<!-- example:select-scrollable -->

```csharp
var northAmerica = new[]
{
    new { Label = "Eastern Standard Time", Value = "est" },
    new { Label = "Central Standard Time", Value = "cst" },
    new { Label = "Mountain Standard Time", Value = "mst" },
    new { Label = "Pacific Standard Time", Value = "pst" },
    new { Label = "Alaska Standard Time", Value = "akst" },
    new { Label = "Hawaii Standard Time", Value = "hst" },
};
var europeAfrica = new[]
{
    new { Label = "Greenwich Mean Time", Value = "gmt" },
    new { Label = "Central European Time", Value = "cet" },
    new { Label = "Eastern European Time", Value = "eet" },
    new { Label = "Western European Summer Time", Value = "west" },
    new { Label = "Central Africa Time", Value = "cat" },
    new { Label = "East Africa Time", Value = "eat" },
};
var asia = new[]
{
    new { Label = "Moscow Time", Value = "msk" },
    new { Label = "India Standard Time", Value = "ist" },
    new { Label = "China Standard Time", Value = "cst_china" },
    new { Label = "Japan Standard Time", Value = "jst" },
    new { Label = "Korea Standard Time", Value = "kst" },
    new { Label = "Indonesia Central Standard Time", Value = "ist_indonesia" },
};
var australiaPacific = new[]
{
    new { Label = "Australian Western Standard Time", Value = "awst" },
    new { Label = "Australian Central Standard Time", Value = "acst" },
    new { Label = "Australian Eastern Standard Time", Value = "aest" },
    new { Label = "New Zealand Standard Time", Value = "nzst" },
    new { Label = "Fiji Time", Value = "fjt" },
};
var southAmerica = new[]
{
    new { Label = "Argentina Time", Value = "art" },
    new { Label = "Bolivia Time", Value = "bot" },
    new { Label = "Brasilia Time", Value = "brt" },
    new { Label = "Chile Standard Time", Value = "clt" },
};

return Ui.Select[
    Ui.SelectTrigger.Class("w-full max-w-64")[Ui.SelectValue.Placeholder("Select a timezone")],
    Ui.SelectContent[
        Ui.SelectGroup[
            Ui.SelectLabel["North America"],
            northAmerica.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ],
        Ui.SelectGroup[
            Ui.SelectLabel["Europe & Africa"],
            europeAfrica.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ],
        Ui.SelectGroup[
            Ui.SelectLabel["Asia"],
            asia.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ],
        Ui.SelectGroup[
            Ui.SelectLabel["Australia & Pacific"],
            australiaPacific.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ],
        Ui.SelectGroup[
            Ui.SelectLabel["South America"],
            southAmerica.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
        ]
    ]
];
```

## Disabled

<!-- example:select-disabled -->

```csharp
var items = new[]
{
    new { Label = "Apple", Value = "apple", Disabled = false },
    new { Label = "Banana", Value = "banana", Disabled = false },
    new { Label = "Blueberry", Value = "blueberry", Disabled = false },
    new { Label = "Grapes", Value = "grapes", Disabled = true },
    new { Label = "Pineapple", Value = "pineapple", Disabled = false },
};

return Ui.Select.Disabled()[
    Ui.SelectTrigger.Class("w-full max-w-48")[Ui.SelectValue.Placeholder("Select a fruit")],
    Ui.SelectContent[
        Ui.SelectGroup[
            items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value).Disabled(item.Disabled)[item.Label])
        ]
    ]
];
```

## Invalid

```csharp
Ui.Field.Data(("invalid", "true"))[
    Ui.FieldLabel["Fruit"],
    Ui.SelectTrigger.Aria(("invalid", "true"))[Ui.SelectValue]
]
```

<!-- example:select-invalid -->

```csharp
var items = new[]
{
    new { Label = "Apple", Value = "apple" },
    new { Label = "Banana", Value = "banana" },
    new { Label = "Blueberry", Value = "blueberry" },
};

return Ui.Field.Class("w-full max-w-48").Data(("invalid", "true"))[
    Ui.FieldLabel["Fruit"],
    Ui.Select[
        Ui.SelectTrigger.Aria(("invalid", "true"))[Ui.SelectValue.Placeholder("Select a fruit")],
        Ui.SelectContent[
            Ui.SelectGroup[
                items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
            ]
        ]
    ],
    Ui.FieldError["Please select a fruit."]
];
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### SelectGroup

shadcn's `SelectGroup`: a `<div>`.

### SelectValue

shadcn's `SelectValue`: the words of what is chosen, or what is written in it.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |

### SelectTrigger

shadcn's `SelectTrigger`: the button that shows what is chosen and opens the list.

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` | How large it is. `default` when unset. |

### SelectContent

shadcn's `SelectContent`: the list. Left empty, it draws the rows the select was handed.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `4` when unset. |
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `center` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |
| `.AlignItemWithTrigger` | `bool` | Whether the chosen row opens over the trigger, its words where the trigger's stand, with a mouse and where there is room. `true` when unset. |

### SelectLabel

shadcn's `SelectLabel`: a `<div>`.

### SelectItem

shadcn's `SelectItem`: one row, and the tick of a chosen one. What is written in it is what is drawn; `Text` is what it is found by when that is more than words.

| Step | Takes | |
|---|---|---|
| `.Value` | `object` | What the member holds once this is chosen; the words written inside when unset. |
| `.None` | `bool` | Whether choosing it chooses nothing: the first item of a select that may be left empty. |
| `.Text` | `string` | The words it is found and named by, when it draws more than words. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |

### SelectSeparator

shadcn's `SelectSeparator`: a `<div>`.

### Select

shadcn's `Select`: one of a few. Inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while nothing is chosen. |
| `.Disabled` | `bool` | Whether it can't be opened. |
| `.Multiple` | `bool` | Whether it takes several answers. Bound to a member, a collection does. |
| `.Name` | `string` | The name its answer is posted under by a plain HTML form, a field for each of several. |
| `.Items` | `IEnumerable<ChoiceRow<TKey>>` | The rows. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
