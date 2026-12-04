using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK244: a pair of properties that are the two ends of one range of days or of time.</summary>
public class RangePairAnalyzerTests
{
    [Fact]
    public async Task A_From_and_To_pair_of_one_day_or_moment_type_is_a_RASK244_suggestion_on_its_From_end()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed partial record RegistrationDay(DateOnly Value) : Day(Value);
            public sealed partial record ChipMoment(DateTime Value) : Moment(Value);
            public sealed partial record OtherDay(DateOnly Value) : Day(Value);
            public sealed class Vehicle : Aggregate<Guid>
            {
                private Vehicle() { }
                public RegistrationDay? RefundFrom { get; private set; }
                public RegistrationDay? RefundTo { get; private set; }
                public ChipMoment From { get; private set; }
                public ChipMoment? To { get; private set; }
                public RegistrationDay? ValidFrom { get; private set; }
                public OtherDay? ValidTo { get; private set; }
                public DateOnly? PaidFrom { get; private set; }
                public DateOnly? PaidTo { get; private set; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RangePairAnalyzer(), source);

        Assert.Equal(["RefundFrom", "From"], diagnostics.Select(d => d.Flagged()));
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
        Assert.Equal(
            "'Vehicle.RefundFrom' and 'RefundTo' are the two ends of one range — hold them as one value object, "
            + "'public sealed partial record RefundDays : DayRange<RegistrationDay>;' in a property 'Refund', stored in the same two columns",
            diagnostics[0].GetMessage());
        Assert.Contains("MomentRange<ChipMoment>", diagnostics[1].GetMessage(), StringComparison.Ordinal);
    }
}
