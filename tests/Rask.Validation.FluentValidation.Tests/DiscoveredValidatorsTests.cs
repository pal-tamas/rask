using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Forms;

namespace Rask.FluentValidationTests;

public sealed class OutsideAFormModel
{
    public string Code { get; set; } = "";
}

public sealed class OutsideAFormModelValidator : AbstractValidator<OutsideAFormModel>
{
    public OutsideAFormModelValidator() => RuleFor(m => m.Code).NotEmpty().WithMessage("Code is required.");
}

// What a host asks of a whole object outside a form — a dispatched request, an API body — through Core's seam, which this
// package fills by itself once it is referenced: no host references FluentValidation.
public sealed class DiscoveredValidatorsTests
{
    [Fact]
    public async Task A_host_runs_the_discovered_validator_of_an_object_outside_a_form()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();

        var failures = await DiscoveredValidators.Check(new OutsideAFormModel(), services, TestContext.Current.CancellationToken);

        Assert.Equal([new KeyValuePair<string, string>("Code", "Code is required.")], failures);
    }

    [Fact]
    public async Task An_object_with_no_discovered_validator_has_no_failures()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();

        var failures = await DiscoveredValidators.Check(new object(), services, TestContext.Current.CancellationToken);

        Assert.Empty(failures);
    }
}
