using Microsoft.AspNetCore.Mvc;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>How many seats a shipment books: a value object of one whole number, at least one.</summary>
/// <param name="Value">The seats.</param>
public sealed partial record ShipmentSeats(int Value) : Integer(Value, Min: 1);

/// <summary>
///     A request with rules of its own across its members (<see cref="IRules" />), and a value object that refuses a bad
///     value as it is read: the body <see cref="ModelRulesEndpointTests" /> posts to a minimal API and a controller, and
///     sends as a command.
/// </summary>
[LocalOnly]
public sealed class Shipment : IRules, ICommand
{
    /// <summary>What a delivery before its pickup is told.</summary>
    public const string Late = "Delivery is after pickup.";

    /// <summary>What a shipment of no goods is told, about the shipment as a whole.</summary>
    public const string Empty = "A shipment carries something.";

    /// <summary>The day it is picked up.</summary>
    public DateOnly Pickup { get; set; } = new(2026, 6, 1);

    /// <summary>The day it is delivered: after the pickup.</summary>
    public DateOnly Delivery { get; set; } = new(2026, 6, 2);

    /// <summary>The seats it books, when it books any.</summary>
    public ShipmentSeats? Seats { get; set; }

    /// <summary>What it carries; blank is refused about the whole shipment.</summary>
    public string Goods { get; set; } = "Pallets";

    /// <inheritdoc />
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Delivery <= Pickup)
        {
            yield return Problem.At(Delivery, Late);
        }

        if (string.IsNullOrWhiteSpace(Goods))
        {
            yield return Problem.Whole(Empty);
        }
    }
}

/// <summary>Takes a shipment, so reaching the handler is observable.</summary>
public sealed class ShipmentHandler : ICommandHandler<Shipment>
{
    private static int _handled;

    /// <summary>How many shipments reached a handler.</summary>
    public static int Handled => Volatile.Read(ref _handled);

    /// <inheritdoc />
    public Task Handle(Shipment command)
    {
        Interlocked.Increment(ref _handled);
        return Task.CompletedTask;
    }
}

/// <summary>An ordinary API controller taking a shipment. Nothing here is validation-aware.</summary>
[ApiController]
[Route("external/api/shipments")]
public sealed class ShipmentsController : ControllerBase
{
    /// <summary>Echoes what it was sent.</summary>
    /// <param name="body">The shipment.</param>
    /// <returns>Its goods.</returns>
    [HttpPost("")]
    public ActionResult<string> Book(Shipment body) => body.Goods;
}
