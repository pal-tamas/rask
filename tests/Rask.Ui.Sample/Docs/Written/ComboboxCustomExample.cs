namespace Parcels.Docs;

public sealed partial class ComboboxCustomExample : Component
{
    private static readonly (string Code, string Label, string Continent)[] Countries =
    [
        ("ar", "Argentina", "South America"), ("au", "Australia", "Oceania"), ("br", "Brazil", "South America"), ("ca", "Canada", "North America"),
        ("cn", "China", "Asia"), ("co", "Colombia", "South America"), ("eg", "Egypt", "Africa"), ("fr", "France", "Europe"), ("de", "Germany", "Europe"),
        ("it", "Italy", "Europe"), ("jp", "Japan", "Asia"), ("ke", "Kenya", "Africa"), ("mx", "Mexico", "North America"), ("nz", "New Zealand", "Oceania"),
        ("ng", "Nigeria", "Africa"), ("za", "South Africa", "Africa"), ("kr", "South Korea", "Asia"), ("gb", "United Kingdom", "Europe"),
        ("us", "United States", "North America"),
    ];

    protected override Component? Render() =>
        Ui.Combobox[
            Ui.ComboboxInput.Placeholder("Search countries..."),
            Ui.ComboboxContent[
                Ui.ComboboxEmpty["No countries found."],
                Ui.ComboboxList[
                    Countries.Select(country => Ui.ComboboxItem.Key(country.Code).Value(country.Code).Text(country.Label)[
                        Ui.Item.Xs.Class("p-0")[
                            Ui.ItemContent[
                                Ui.ItemTitle.Class("whitespace-nowrap")[country.Label],
                                Ui.ItemDescription[$"{country.Continent} ({country.Code})"]
                            ]
                        ]
                    ])
                ]
            ]
        ];
}
