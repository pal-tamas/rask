# Checkbox

A control that allows the user to toggle between checked and not checked.

<!-- example:checkbox-demo min-h-80 -->

```csharp
Ui.FieldGroup.Class("max-w-sm")[
    Ui.Field.Horizontal[
        Ui.Checkbox.Id("terms-checkbox").Name("terms-checkbox"),
        Ui.Label.For("terms-checkbox")["Accept terms and conditions"]
    ],
    Ui.Field.Horizontal[
        Ui.Checkbox.Id("terms-checkbox-2").Name("terms-checkbox-2").Checked(),
        Ui.FieldContent[
            Ui.FieldLabel.For("terms-checkbox-2")["Accept terms and conditions"],
            Ui.FieldDescription["By clicking this checkbox, you agree to the terms."]
        ]
    ],
    Ui.Field.Horizontal.Data(("disabled", "true"))[
        Ui.Checkbox.Id("toggle-checkbox").Name("toggle-checkbox").Disabled(),
        Ui.FieldLabel.For("toggle-checkbox")["Enable notifications"]
    ],
    Ui.FieldLabel[
        Ui.Field.Horizontal[
            Ui.Checkbox.Id("toggle-checkbox-2").Name("toggle-checkbox-2"),
            Ui.FieldContent[
                Ui.FieldTitle["Enable notifications"],
                Ui.FieldDescription["You can enable or disable notifications at any time."]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.Checkbox
```

## Checked State

```csharp
private bool Checked { get; set; }

protected override Component? Render() =>
    Ui.Checkbox.Bind(() => Checked);
```

`Ui.Checkbox.Bind(() => _isOpen)` keeps a member with the box. `.Checked()` ticks one that nothing keeps.

## Invalid State

<!-- example:checkbox-invalid -->

```csharp
Ui.FieldGroup.Class("mx-auto w-56")[
    Ui.Field.Horizontal.Data(("invalid", "true"))[
        Ui.Checkbox.Id("terms-checkbox-invalid").Name("terms-checkbox-invalid").Aria(("invalid", "true")),
        Ui.FieldLabel.For("terms-checkbox-invalid")["Accept terms and conditions"]
    ]
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Basic

Pair the checkbox with `Field` and `FieldLabel` for proper layout and labeling.

<!-- example:checkbox-basic -->

```csharp
Ui.FieldGroup.Class("mx-auto w-56")[
    Ui.Field.Horizontal[
        Ui.Checkbox.Id("terms-checkbox-basic").Name("terms-checkbox-basic"),
        Ui.FieldLabel.For("terms-checkbox-basic")["Accept terms and conditions"]
    ]
]
```

## Description

Use `FieldContent` and `FieldDescription` for helper text.

<!-- example:checkbox-description -->

```csharp
Ui.FieldGroup.Class("mx-auto w-72")[
    Ui.Field.Horizontal[
        Ui.Checkbox.Id("terms-checkbox-desc").Name("terms-checkbox-desc").Checked(),
        Ui.FieldContent[
            Ui.FieldLabel.For("terms-checkbox-desc")["Accept terms and conditions"],
            Ui.FieldDescription["By clicking this checkbox, you agree to the terms and conditions."]
        ]
    ]
]
```

## Disabled

<!-- example:checkbox-disabled -->

```csharp
Ui.FieldGroup.Class("mx-auto w-56")[
    Ui.Field.Horizontal.Data(("disabled", "true"))[
        Ui.Checkbox.Id("toggle-checkbox-disabled").Name("toggle-checkbox-disabled").Disabled(),
        Ui.FieldLabel.For("toggle-checkbox-disabled")["Enable notifications"]
    ]
]
```

`.Disabled()` on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.

## Group

Use multiple fields to create a checkbox list.

<!-- example:checkbox-group -->

```csharp
Ui.FieldSet[
    Ui.FieldLegend.Label["Show these items on the desktop:"],
    Ui.FieldDescription["Select the items you want to show on the desktop."],
    Ui.FieldGroup.Class("gap-3")[
        Ui.Field.Horizontal[
            Ui.Checkbox.Id("finder-pref-9k2-hard-disks-ljj-checkbox").Name("finder-pref-9k2-hard-disks-ljj-checkbox").Checked(),
            Ui.FieldLabel.For("finder-pref-9k2-hard-disks-ljj-checkbox").Class("font-normal")["Hard disks"]
        ],
        Ui.Field.Horizontal[
            Ui.Checkbox.Id("finder-pref-9k2-external-disks-1yg-checkbox").Name("finder-pref-9k2-external-disks-1yg-checkbox").Checked(),
            Ui.FieldLabel.For("finder-pref-9k2-external-disks-1yg-checkbox").Class("font-normal")["External disks"]
        ],
        Ui.Field.Horizontal[
            Ui.Checkbox.Id("finder-pref-9k2-cds-dvds-fzt-checkbox").Name("finder-pref-9k2-cds-dvds-fzt-checkbox"),
            Ui.FieldLabel.For("finder-pref-9k2-cds-dvds-fzt-checkbox").Class("font-normal")["CDs, DVDs, and iPods"]
        ],
        Ui.Field.Horizontal[
            Ui.Checkbox.Id("finder-pref-9k2-connected-servers-6l2-checkbox").Name("finder-pref-9k2-connected-servers-6l2-checkbox"),
            Ui.FieldLabel.For("finder-pref-9k2-connected-servers-6l2-checkbox").Class("font-normal")["Connected servers"]
        ]
    ]
]
```

## Table

<!-- example:checkbox-table p-4 md:p-8 -->

```csharp
private static TableDataRow[] TableData =>
[
    new("1", "Sarah Chen", "sarah.chen@example.com", "Admin"),
    new("2", "Marcus Rodriguez", "marcus.rodriguez@example.com", "User"),
    new("3", "Priya Patel", "priya.patel@example.com", "User"),
    new("4", "David Kim", "david.kim@example.com", "Editor"),
];
private HashSet<string> SelectedRows { get; set; } = ["1"];

protected override Component? Render()
{
    var selectAll = SelectedRows.Count == TableData.Length;

    return Ui.Table[
        Ui.TableHeader[
            Ui.TableRow[
                Ui.TableHead.Class("w-8")[
                    Ui.Checkbox.Id("select-all-checkbox").Name("select-all-checkbox").Checked(selectAll).OnCheckedChange(HandleSelectAll)
                ],
                Ui.TableHead["Name"],
                Ui.TableHead["Email"],
                Ui.TableHead["Role"]
            ]
        ],
        Ui.TableBody[
            TableData.Select(row => Ui.TableRow.Key(row.Id).Data("state", (SelectedRows.Contains(row.Id) ? "selected" : null))[
                Ui.TableCell[
                    Ui.Checkbox.Id($"row-{row.Id}-checkbox").Name($"row-{row.Id}-checkbox").Checked(SelectedRows.Contains(row.Id)).OnCheckedChange(on => HandleSelectRow(row.Id, on))
                ],
                Ui.TableCell.Class("font-medium")[row.Name],
                Ui.TableCell[row.Email],
                Ui.TableCell[row.Role]
            ])
        ]
    ];
}

private void HandleSelectAll(bool on)
{
    if (on)
    {
        SelectedRows = [.. TableData.Select(row => row.Id)];
    }
    else
    {
        SelectedRows = [];
    }
}

private void HandleSelectRow(string id, bool on)
{
    HashSet<string> newSelected = [.. SelectedRows];
    if (on)
    {
        newSelected.Add(id);
    }
    else
    {
        newSelected.Remove(id);
    }
    SelectedRows = newSelected;
}

private sealed record TableDataRow(string Id, string Name, string Email, string Role);
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Checkbox

shadcn's `Checkbox`: plain, or, inside `Ui.Field.Bind(…)`, over the field's member.

| Step | Takes | |
|---|---|---|
| `.Checked` | `bool` | Ticked at first. |
| `.Indeterminate` | `bool` | Neither ticked nor clear: some of what it stands for is chosen, as over a table with some of its rows chosen. A press ticks it. |
| `.OnCheckedChange` | `Callback<bool>` | Runs with whether it is ticked, once that changed. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
