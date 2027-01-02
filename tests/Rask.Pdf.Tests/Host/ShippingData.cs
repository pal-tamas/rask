namespace Rask.Site.Features;

// The demo's parcels: three vans over a quarter, the same every time it is built.
public static class ShippingData
{
    private static readonly string[] Stations =
        ["Győr, Fehérvári út", "Mosonmagyaróvár, Lajta út", "Tatabánya, Csaba utca", "Budaörs, Szabadság út"];

    public static IReadOnlyList<Vehicle> Vehicles { get; } =
    [
        Van("ŐRZ-104", "Volvo FL", seed: 1),
        Van("ÜGY-731", "Scania P", seed: 2),
        Van("ÁRV-215", "MAN TGE", seed: 3),
    ];

    private static Vehicle Van(string plate, string model, int seed) =>
        new(plate, model, [.. Enumerable.Range(1, 15).Select(n => Sent(plate, seed, n))]);

    private static Row Sent(string plate, int seed, int n)
    {
        var kilos = 180 + ((n * 37 + seed * 11) % 220) + 0.5m;
        return new Row(
            new DateOnly(2026, 7, 1).AddDays((n * 3 + seed) % 92),
            $"SZ-{seed}{n:D4}-{plate[..3]}",
            Stations[(n + seed) % Stations.Length],
            kilos,
            decimal.Round(kilos * 33.4m));
    }

    public sealed record Vehicle(string Plate, string Model, IReadOnlyList<Row> Rows);

    public sealed record Row(DateOnly Day, string Invoice, string Station, decimal Kilos, decimal Shipping);
}
