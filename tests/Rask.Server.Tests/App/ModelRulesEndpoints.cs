using Microsoft.AspNetCore.Mvc;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>How many seats a shipment books: a value object of one whole number, at least one.</summary>
/// <param name="Value">The seats.</param>
public sealed partial record ShipmentSeats(int Value) : Integer(Value, Min: 1);

/// <summary>One leg of a shipment: the seats it books.</summary>
/// <param name="Seats">The seats.</param>
public sealed record ShipmentLeg(ShipmentSeats Seats);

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

    /// <summary>What a shipment of more than three legs is told, while it has them (a conditional problem).</summary>
    public const string TooManyLegs = "A shipment has at most three legs.";

    /// <summary>Goods whose rules cannot be asked: the rules throw, as one that loses its store would.</summary>
    public const string Unaskable = "Unaskable";

    /// <summary>What a second leg booking more seats than the first is told, under that leg's seats.</summary>
    public const string Grows = "A later leg books no more seats than the first.";

    /// <summary>The day it is picked up.</summary>
    public DateOnly Pickup { get; set; } = new(2026, 6, 1);

    /// <summary>The day it is delivered: after the pickup.</summary>
    public DateOnly Delivery { get; set; } = new(2026, 6, 2);

    /// <summary>The seats it books, when it books any.</summary>
    public ShipmentSeats? Seats { get; set; }

    /// <summary>What it carries; blank is refused about the whole shipment.</summary>
    public string Goods { get; set; } = "Pallets";

    /// <summary>Seats booked back, under a JSON name of the client's own: <c>return_seats</c>.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("return_seats")]
    public ShipmentSeats? ReturnSeats { get; set; }

    /// <summary>Its legs, each booking seats of its own.</summary>
    public IReadOnlyList<ShipmentLeg> Legs { get; set; } = [];

    /// <inheritdoc />
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.Equals(Goods, Unaskable, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The rules could not reach the store.");
        }

        if (Delivery <= Pickup)
        {
            yield return Problem.At(Delivery, Late);
        }

        if (string.IsNullOrWhiteSpace(Goods))
        {
            yield return Problem.Whole(Empty);
        }

        yield return Problem.When(() => Legs.Count > 3, TooManyLegs);

        for (var i = 1; i < Legs.Count; i++)
        {
            if (Legs[i].Seats.Value > Legs[0].Seats.Value)
            {
                var leg = i;
                yield return Problem.At(() => Legs[leg].Seats, Grows);
            }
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
