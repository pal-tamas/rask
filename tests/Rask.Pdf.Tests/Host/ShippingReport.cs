using System.Globalization;

namespace Rask.Site.Features;

// A report written with the kit's pieces, as an app writes one to print: Pdf.From(Routes.ShippingReport(id)) on a server
// turns exactly this into the PDF the demo downloads. The table's heading is a <thead>, so Chromium repeats it on
// every printed page by itself; break-inside-avoid keeps a row from being cut across two.
public sealed partial class ShippingReport : Component
{
    private static readonly NumberFormatInfo Hungarian = new() { NumberGroupSeparator = " ", NumberDecimalSeparator = "," };

    protected override Component? Render() =>
        Div.Class("shipping-report")[
            H1["Szállítási költség — 2026. III. negyedév"],
            P.Class("mb-4")["Minta Kft. · Győr"],
            Ui.Table[
                Ui.TableHeader[Ui.TableRow[
                    Ui.TableHead["Dátum"],
                    Ui.TableHead["Számlaszám"],
                    Ui.TableHead["Átvevőhely"],
                    Ui.TableHead.Class("text-end")["Súly"],
                    Ui.TableHead.Class("text-end")["Szállítás"]
                ]],
                ShippingData.Vehicles.Select(Group)
            ],
            H2.Class("mt-6")[
                $"Összesen: {Amount(ShippingData.Vehicles.Sum(v => v.Rows.Sum(r => r.Shipping)))} Ft"]
        ];

    private static Component Group(ShippingData.Vehicle vehicle) =>
        Ui.TableBody.Key(vehicle.Plate)[
            Ui.TableRow.Class("break-inside-avoid")[
                Ui.TableCell.Class("font-medium")[vehicle.Plate],
                Ui.TableCell.Class("font-medium")[vehicle.Model],
                Ui.TableCell[""],
                Ui.TableCell[""],
                Ui.TableCell[""]
            ],
            vehicle.Rows.Select(row => Ui.TableRow.Key(row.Invoice).Class("break-inside-avoid")[
                Ui.TableCell[row.Day.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture)],
                Ui.TableCell[row.Invoice],
                Ui.TableCell[row.Station],
                Ui.TableCell.Class("text-end")[row.Kilos.ToString("N1", Hungarian)],
                Ui.TableCell.Class("text-end")[$"{Amount(row.Shipping)} Ft"]
            ]),
            Ui.TableRow.Class("break-inside-avoid")[
                Ui.TableCell[""],
                Ui.TableCell[""],
                Ui.TableCell.Class("font-medium")[$"{vehicle.Plate} összesen"],
                Ui.TableCell.Class("text-end font-medium")[
                    vehicle.Rows.Sum(r => r.Kilos).ToString("N1", Hungarian)],
                Ui.TableCell.Class("text-end font-medium")[
                    $"{Amount(vehicle.Rows.Sum(r => r.Shipping))} Ft"]
            ]
        ];

    private static string Amount(decimal value) => value.ToString("N0", Hungarian);
}
