namespace Rask.Site.Kit;

/// <summary>What the table shows.</summary>
public sealed record Payment(string Id, decimal Amount, string Status, string Email);

/// <summary>What a list of them is ordered by.</summary>
public enum PaymentSort
{
    Email,
    Amount,
}

/// <summary>The payments at hand.</summary>
public static class Payments
{
    public static readonly IReadOnlyList<Payment> All =
    [
        new("m5gr84i9", 316, "success", "ken99@example.com"),
        new("3u1reuv4", 242, "success", "Abe45@example.com"),
        new("derv1ws0", 837, "processing", "Monserrat44@example.com"),
        new("5kma53ae", 874, "success", "Silas22@example.com"),
        new("bhqecj4p", 721, "failed", "carmella@example.com"),
    ];
}
