namespace Parcels.Docs;

public sealed partial class ComboboxGroupsExample : Component
{
    private static readonly (string Name, string[] Zones)[] Timezones =
    [
        ("Americas", ["(GMT-5) New York", "(GMT-8) Los Angeles", "(GMT-6) Chicago", "(GMT-5) Toronto", "(GMT-8) Vancouver", "(GMT-3) São Paulo"]),
        ("Europe", ["(GMT+0) London", "(GMT+1) Paris", "(GMT+1) Berlin", "(GMT+1) Rome", "(GMT+1) Madrid", "(GMT+1) Amsterdam"]),
        ("Asia/Pacific", ["(GMT+9) Tokyo", "(GMT+8) Shanghai", "(GMT+8) Singapore", "(GMT+4) Dubai", "(GMT+11) Sydney", "(GMT+9) Seoul"]),
    ];

    protected override Component? Render() =>
        Ui.Combobox[
            Ui.ComboboxInput.Placeholder("Select a timezone"),
            Ui.ComboboxContent[
                Ui.ComboboxEmpty["No timezones found."],
                Ui.ComboboxList[
                    Timezones.Select((group, i) => Ui.ComboboxGroup.Key(group.Name)[
                        Ui.ComboboxLabel[group.Name],
                        group.Zones.Select(zone => Ui.ComboboxItem.Key(zone)[zone]),
                        i < Timezones.Length - 1 ? Ui.ComboboxSeparator : null
                    ])
                ]
            ]
        ];
}
