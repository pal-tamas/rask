using Microsoft.AspNetCore.Mvc;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>
///     The one model <see cref="ApiValidationTests" /> sends everywhere: to a controller, to a minimal API, and through
///     a form's own <c>EditContext</c>. One type with its own rules is the whole point — "my rules run in the form but
///     not on the endpoint" is the failure being tested away.
/// </summary>
public sealed class Order : IRules
{
    /// <summary>What an order with no reference is told.</summary>
    public const string NoReference = "An order has a reference.";

    /// <summary>What an order of too few or too many is told.</summary>
    public const string OutOfRange = "An order is of 1 to 100.";

    /// <summary>What a reference already used is told.</summary>
    public const string Taken = "That reference is already used.";

    /// <summary>The order reference. Required, and checked for uniqueness asynchronously.</summary>
    public string? Reference { get; set; }

    /// <summary>How many. Between 1 and 100.</summary>
    public int Quantity { get; set; } = 1;

    /// <inheritdoc />
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Reference))
        {
            yield return Problem.At(Reference, NoReference);
        }

        if (Quantity is < 1 or > 100)
        {
            yield return Problem.At(Quantity, OutOfRange);
        }

        OrderRules.Ran();

        // A real rule here asks a database. Yielding is enough to make the point that this rule cannot run on a
        // synchronous pass.
        await Task.Yield();
        if (string.Equals(Reference, OrderRules.TakenReference, StringComparison.Ordinal))
        {
            yield return Problem.At(Reference, Taken);
        }
    }
}

/// <summary>What the asynchronous rule looks at, and the evidence that it ran.</summary>
/// <remarks>
///     Static rather than injected deliberately: the assertion this suite has to be able to make is "the asynchronous
///     rule actually executed", and a counter it increments is the only thing that can say so.
/// </remarks>
public static class OrderRules
{
    private static int _runs;

    /// <summary>The reference the asynchronous rule rejects.</summary>
    public const string TakenReference = "taken";

    /// <summary>How many times the asynchronous rule has run.</summary>
    public static int Runs => Volatile.Read(ref _runs);

    /// <summary>Counts one run of the asynchronous rule.</summary>
    public static void Ran() => Interlocked.Increment(ref _runs);
}

/// <summary>A service whose rules would refuse it if a service were ever asked for rules.</summary>
/// <remarks>
///     The guard for the rule that decides which bound arguments are the caller's: an endpoint that injects this must
///     still answer 200.
/// </remarks>
public sealed class Ledger : IRules
{
    /// <inheritdoc />
    public async IAsyncEnumerable<Problem> Rules()
    {
        yield return Problem.Whole("A ledger is never a body.");
    }
}

/// <summary>An ordinary API controller taking a body. Nothing here is validation-aware.</summary>
[ApiController]
[Route("external/api/orders")]
public sealed class OrdersController : ControllerBase
{
    /// <summary>Echoes the order back, so reaching the handler is observable.</summary>
    /// <param name="body">The order.</param>
    /// <returns>The same order.</returns>
    [HttpPost("")]
    public ActionResult<Order> Place(Order body) => body;
}
