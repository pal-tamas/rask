using Rask.Core.Querying;
using Rask.Wire;

namespace Rask.Core.Tests.Querying;

/// <summary>Which failed reads a query tries again: a passing fault is, a refusal or a cancellation is the answer.</summary>
public sealed class QueryRetryTests
{
    [Fact]
    public void A_fault_the_next_attempt_may_not_meet_is_worth_another()
    {
        var fault = new InvalidOperationException("the network blinked");

        var worth = QueryRetry.IsWorthIt(fault);

        Assert.True(worth);
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("invalid, wrapped")]
    public void A_refusal_or_a_cancellation_is_the_answer_and_not_worth_another(string kind)
    {
        var refusal = Thrown(kind);

        var worth = QueryRetry.IsWorthIt(refusal);

        Assert.False(worth);
    }

    private static Exception Thrown(string kind) => kind switch
    {
        "cancelled" => new OperationCanceledException(),
        "missing" => new KeyNotFoundException(),
        "invalid" => Refused(),
        _ => new AggregateException(Refused()),
    };

    private static FieldsRefused Refused() => new([new FieldFailure("Name is required.", ["Name"])]);
}
