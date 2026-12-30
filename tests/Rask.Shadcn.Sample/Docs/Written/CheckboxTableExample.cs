using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class CheckboxTableExample : Component
{
    private static readonly (string Id, string Name, string Email, string Role)[] People =
    [
        ("1", "Sarah Chen", "sarah.chen@example.com", "Admin"),
        ("2", "Marcus Rodriguez", "marcus.rodriguez@example.com", "User"),
        ("3", "Priya Patel", "priya.patel@example.com", "User"),
        ("4", "David Kim", "david.kim@example.com", "Editor"),
    ];

    private readonly HashSet<string> _picked = ["1"];

    protected override Component? Render() =>
        Ui.Table[
            Ui.TableHeader[
                Ui.TableRow[
                    Ui.TableHead.Class("w-8")[Ui.Checkbox.Value(_picked.Count == People.Length).OnChange(PickAll).Id("select-all")],
                    Ui.TableHead["Name"],
                    Ui.TableHead["Email"],
                    Ui.TableHead["Role"]
                ]
            ],
            Ui.TableBody[
                People.Select(person => Ui.TableRow.Key(person.Id).Data("state", _picked.Contains(person.Id) ? "selected" : "")[
                    Ui.TableCell[Ui.Checkbox.Value(_picked.Contains(person.Id)).OnChange(on => Pick(person.Id, on)).Id($"row-{person.Id}")],
                    Ui.TableCell.Class("font-medium")[person.Name],
                    Ui.TableCell[person.Email],
                    Ui.TableCell[person.Role]
                ])
            ]
        ];

    private void PickAll(bool on)
    {
        _picked.Clear();
        if (on)
        {
            _picked.UnionWith(People.Select(person => person.Id));
        }
    }

    private void Pick(string id, bool on) => _ = on ? _picked.Add(id) : _picked.Remove(id);
}
