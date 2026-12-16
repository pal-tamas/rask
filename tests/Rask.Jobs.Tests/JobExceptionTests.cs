namespace Rask.Jobs.Tests;

/// <summary>The exceptions an awaited job throws, built the way a caller or a serializer builds them.</summary>
public sealed class JobExceptionTests
{
    [Fact]
    public void A_failed_job_exception_carries_what_it_is_given()
    {
        var inner = new InvalidOperationException("boom");

        Assert.NotNull(new JobFailedException().Message);
        Assert.Equal("it failed", new JobFailedException("it failed").Message);

        var failed = new JobFailedException("it failed", inner) { JobType = "import" };
        Assert.Equal("it failed", failed.Message);
        Assert.Same(inner, failed.InnerException);
        Assert.Equal("import", failed.JobType);
    }

    [Fact]
    public void A_stopped_job_exception_says_it_was_asked_unless_told_otherwise()
    {
        Assert.Equal(JobStop.Asked, new JobStoppedException().Stop);
        Assert.Equal(JobStop.Asked, new JobStoppedException("stopped").Stop);
        Assert.Equal("stopped", new JobStoppedException("stopped").Message);
        Assert.Equal(JobStop.TimeLimit, new JobStoppedException(JobStop.TimeLimit) { JobType = "import" }.Stop);
        Assert.Equal("import", new JobStoppedException { JobType = "import" }.JobType);
    }

    [Fact]
    public void A_stopped_job_exception_is_a_cancellation_that_keeps_its_token_and_cause()
    {
        using var source = new CancellationTokenSource();
        var inner = new InvalidOperationException("boom");

        var withInner = new JobStoppedException("stopped", inner);
        Assert.Same(inner, withInner.InnerException);

        var byToken = new JobStoppedException(source.Token);
        Assert.Equal(source.Token, byToken.CancellationToken);
        Assert.Equal(JobStop.Asked, byToken.Stop);

        var withMessage = new JobStoppedException("stopped", source.Token);
        Assert.Equal("stopped", withMessage.Message);
        Assert.Equal(source.Token, withMessage.CancellationToken);

        var withAll = new JobStoppedException("stopped", inner, source.Token);
        Assert.Same(inner, withAll.InnerException);
        Assert.Equal(source.Token, withAll.CancellationToken);
        Assert.IsAssignableFrom<OperationCanceledException>(withAll);
    }

    [Theory]
    [InlineData(JobStop.TimeLimit, "time limit")]
    [InlineData(JobStop.Idle, "no progress")]
    [InlineData(JobStop.DoneElsewhere, "outside the processor")]
    [InlineData(JobStop.Asked, "on request")]
    public void A_stopped_job_exception_says_why_in_words(JobStop stop, string part) =>
        Assert.Contains(part, new JobStoppedException(stop).Message, StringComparison.Ordinal);
}
