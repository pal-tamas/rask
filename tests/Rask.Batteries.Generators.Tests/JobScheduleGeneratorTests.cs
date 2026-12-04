namespace Rask.Batteries.Generators.Tests;

/// <summary>Drives <see cref="JobScheduleGenerator"/>: a job's schedule found on the job, and the schedules it refuses.</summary>
public class JobScheduleGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(source, new JobScheduleGenerator(), "Rask.Jobs", "Rask.Cqrs");

    [Fact]
    public void A_job_every_minute_is_handed_to_the_schedules_with_its_interval()
    {
        var run = Run("""
            using Rask.Jobs;
            namespace Demo;
            [Every(Minutes = 1)]
            public sealed record PumpPoll : IJob;
            """);

        var source = run.GeneratedSource(JobScheduleGenerator.RegistryClassName);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Jobs.JobSchedules.Every<global::Demo.PumpPoll>(global::System.TimeSpan.FromTicks(600000000L))", source, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Calendar_schedules_carry_their_day_and_time_and_the_first_start_catch_up()
    {
        var run = Run("""
            using System;
            using Rask.Jobs;
            namespace Demo;
            [Daily("03:00", RunOnFirstStart = true)] public sealed record Backup : IJob;
            [Weekly(DayOfWeek.Monday, "9:30")] public sealed record Digest : IJob;
            [Monthly(31, "06:05")] public sealed record CloseBooks : IJob;
            """);

        var source = run.GeneratedSource(JobScheduleGenerator.RegistryClassName);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("JobSchedules.Daily<global::Demo.Backup>(3, 0, runOnFirstStart: true)", source, StringComparison.Ordinal);
        Assert.Contains("JobSchedules.Weekly<global::Demo.Digest>((global::System.DayOfWeek)1, 9, 30)", source, StringComparison.Ordinal);
        Assert.Contains("JobSchedules.Monthly<global::Demo.CloseBooks>(31, 6, 5)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_job_without_a_schedule_generates_nothing()
    {
        var run = Run("""
            using Rask.Jobs;
            namespace Demo;
            public sealed record AtPump(int Pump) : IJob;
            """);

        var generated = run.HasGeneratedSource(JobScheduleGenerator.RegistryClassName);

        Assert.False(generated);
        Assert.Empty(run.Diagnostics);
    }

    [Theory]
    [InlineData("public sealed record AtPump(int Pump) : IJob;", "no parameterless constructor")]
    [InlineData("public sealed record NotAJob;", "is not an IJob")]
    [InlineData("public abstract record Base : IJob;", "is abstract")]
    public void A_scheduled_type_no_run_can_make_is_refused(string declaration, string why)
    {
        var run = Run($$"""
            using Rask.Jobs;
            namespace Demo;
            [Every(Hours = 1)]
            {{declaration}}
            """);

        var refused = Assert.Single(run.Diagnostics, d => d.Id == "RASK236");

        Assert.Equal(DiagnosticSeverity.Error, refused.Severity);
        Assert.Contains(why, refused.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Every]", "names no interval")]
    [InlineData("[Every(Minutes = -5)]", "Minutes is negative")]
    [InlineData("[Daily(\"25:00\")]", "is not a time of day")]
    [InlineData("[Monthly(32, \"06:00\")]", "not a day of the month")]
    [InlineData("[Every(Minutes = 1)][Daily(\"03:00\")]", "carries 2 schedules")]
    public void A_schedule_that_cannot_run_is_refused(string attributes, string why)
    {
        var run = Run($$"""
            using Rask.Jobs;
            namespace Demo;
            {{attributes}}
            public sealed record Poll : IJob;
            """);

        var refused = Assert.Single(run.Diagnostics, d => d.Id == "RASK237");

        Assert.Contains(why, refused.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource(JobScheduleGenerator.RegistryClassName));
    }
}
