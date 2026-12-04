using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Finds every job that carries its schedule — <c>[Every(Minutes = 1)]</c>, <c>[Daily("03:00")]</c>,
///     <c>[Weekly(DayOfWeek.Monday, "09:00")]</c>, <c>[Monthly(1, "06:00")]</c> — and emits a per-assembly
///     <c>[ModuleInitializer]</c> that hands them to <c>JobSchedules.Replace</c>, so nothing is registered in Program.cs and
///     no reflection reads an attribute at run time. RASK236 refuses a scheduled type no run can make; RASK237 a schedule
///     that cannot run.
/// </summary>
[Generator]
public sealed class JobScheduleGenerator : IIncrementalGenerator
{
    internal const string RegistryClassName = "__RaskJobSchedules";

    internal static readonly DiagnosticDescriptor Rask236 = new(
        "RASK236",
        "A scheduled job cannot be made for each run",
        "'{0}' carries a schedule, but {1} — a scheduled job is a non-abstract, non-generic IJob with a parameterless constructor",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A schedule enqueues a fresh job on each run, made with new(). The type must implement Rask.Jobs.IJob, "
                     + "be neither abstract nor generic, and have an accessible parameterless constructor — a job that needs "
                     + "arguments is enqueued by a scheduled job of its own that knows them.",
        helpLinkUri: DiagnosticHelp.Link("RASK236"));

    internal static readonly DiagnosticDescriptor Rask237 = new(
        "RASK237",
        "A job's schedule cannot run",
        "'{0}': {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A job runs on one schedule: one of [Every], [Daily], [Weekly] or [Monthly]. [Every]'s parts add up to "
                     + "an interval longer than zero, none of them negative; a time of day is hh:mm (00:00 to 23:59); a day of "
                     + "the month is 1 to 31.",
        helpLinkUri: DiagnosticHelp.Link("RASK237"));

    private const string AttributeNamespace = "Rask.Jobs";
    private const string JobInterface = "Rask.Jobs.IJob";
    private const string ScheduleBase = "Rask.Jobs.ScheduleAttribute";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var scheduled = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { AttributeLists.Count: > 0 }
                                    or RecordDeclarationSyntax { AttributeLists.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static job => job is not null)
            .Select(static (job, _) => job!);

        context.RegisterSourceOutput(scheduled.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static ScheduledJob? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((TypeDeclarationSyntax)ctx.Node, token) is not INamedTypeSymbol type)
        {
            return null;
        }

        var schedules = type.GetAttributes().Where(static a => IsSchedule(a.AttributeClass)).ToList();
        if (schedules.Count == 0)
        {
            return null;
        }

        var name = type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var location = SymbolLocation.From(type);
        if (WhyNotMade(type) is { } why)
        {
            return new ScheduledJob(name, null, Rask236, why, location);
        }

        if (schedules.Count > 1)
        {
            return new ScheduledJob(name, null, Rask237,
                $"it carries {schedules.Count} schedules ({string.Join(", ", schedules.Select(static s => "[" + s.AttributeClass!.Name.Replace("Attribute", "") + "]"))}); a job runs on one",
                location);
        }

        var (call, problem) = Call(schedules[0], SymbolRegistration.TypeExpression(type));
        return problem is null
            ? new ScheduledJob(name, call, null, null, location)
            : new ScheduledJob(name, null, Rask237, problem, location);
    }

    private static bool IsSchedule(INamedTypeSymbol? attribute)
    {
        for (var at = attribute; at is not null; at = at.BaseType)
        {
            if (at.ToDisplayString() == ScheduleBase)
            {
                return true;
            }
        }

        return false;
    }

    private static string? WhyNotMade(INamedTypeSymbol type)
    {
        if (!type.AllInterfaces.Any(static i => i.ToDisplayString() == JobInterface))
        {
            return "it is not an IJob";
        }

        if (type.IsAbstract)
        {
            return "it is abstract";
        }

        if (type.IsGenericType || type.ContainingType is { IsGenericType: true })
        {
            return "it is generic";
        }

        if (type.DeclaredAccessibility == Accessibility.Private || type.ContainingType is { DeclaredAccessibility: Accessibility.Private })
        {
            return "it is private";
        }

        var made = type.InstanceConstructors.Any(static c => c.Parameters.Length == 0
                                                             && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal);
        return made ? null : "it has no parameterless constructor";
    }

    // The JobSchedules call that declares it, or why its arguments cannot run.
    private static (string? Call, string? Problem) Call(AttributeData schedule, string job)
    {
        var first = Named(schedule, "RunOnFirstStart") is true ? ", runOnFirstStart: true" : "";
        switch (schedule.AttributeClass!.Name)
        {
            case "EveryAttribute":
                var parts = new[] { "Days", "Hours", "Minutes", "Seconds" }.Select(p => (Part: p, Value: Named(schedule, p) as int? ?? 0)).ToList();
                if (parts.FirstOrDefault(static p => p.Value < 0) is { Part: { } negative })
                {
                    return (null, $"[Every]'s {negative} is negative");
                }

                var ticks = parts.Sum(static p => p.Value * p.Part switch
                {
                    "Days" => System.TimeSpan.TicksPerDay,
                    "Hours" => System.TimeSpan.TicksPerHour,
                    "Minutes" => System.TimeSpan.TicksPerMinute,
                    _ => System.TimeSpan.TicksPerSecond,
                });
                return ticks <= 0
                    ? (null, "[Every] names no interval: say how often, as [Every(Minutes = 5)]")
                    : ($"global::Rask.Jobs.JobSchedules.Every<{job}>(global::System.TimeSpan.FromTicks({ticks.ToString(CultureInfo.InvariantCulture)}L){first})", null);
            case "DailyAttribute":
                return At(schedule, 0) is (int h, int m)
                    ? ($"global::Rask.Jobs.JobSchedules.Daily<{job}>({h}, {m}{first})", null)
                    : (null, NotATime(schedule, 0));
            case "WeeklyAttribute":
                var day = schedule.ConstructorArguments[0].Value is int d ? d : -1;
                if (day is < 0 or > 6)
                {
                    return (null, "[Weekly]'s day is not a DayOfWeek");
                }

                return At(schedule, 1) is (int wh, int wm)
                    ? ($"global::Rask.Jobs.JobSchedules.Weekly<{job}>((global::System.DayOfWeek){day}, {wh}, {wm}{first})", null)
                    : (null, NotATime(schedule, 1));
            default:
                var date = schedule.ConstructorArguments[0].Value is int md ? md : 0;
                if (date is < 1 or > 31)
                {
                    return (null, $"[Monthly]'s day {date} is not a day of the month (1 to 31)");
                }

                return At(schedule, 1) is (int mh, int mm)
                    ? ($"global::Rask.Jobs.JobSchedules.Monthly<{job}>({date}, {mh}, {mm}{first})", null)
                    : (null, NotATime(schedule, 1));
        }
    }

    private static object? Named(AttributeData attribute, string name) =>
        attribute.NamedArguments.FirstOrDefault(a => a.Key == name).Value.Value;

    private static (int Hour, int Minute)? At(AttributeData attribute, int index)
    {
        if (attribute.ConstructorArguments.Length <= index || attribute.ConstructorArguments[index].Value is not string at)
        {
            return null;
        }

        var parts = at.Split(':');
        return parts.Length == 2
               && parts[0].Length is 1 or 2 && parts[1].Length == 2
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hour) && hour is >= 0 and <= 23
               && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minute) && minute is >= 0 and <= 59
            ? (hour, minute)
            : null;
    }

    private static string NotATime(AttributeData attribute, int index) =>
        $"[{attribute.AttributeClass!.Name.Replace("Attribute", "")}]'s time "
        + $"'{(attribute.ConstructorArguments.Length > index ? attribute.ConstructorArguments[index].Value : null)}' is not a time of day: write it as hh:mm, '03:00' is three in the morning";

    private static void Emit(SourceProductionContext context, ImmutableArray<ScheduledJob> all)
    {
        var reported = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var job in all.Where(j => j.Problem is not null && reported.Add(j.Name)))
        {
            context.ReportDiagnostic(Diagnostic.Create(job.Rule!, job.Location?.ToLocation(), job.Name, job.Problem));
        }

        var calls = all.Where(static j => j.Call is not null).Select(static j => j.Call!).Distinct().OrderBy(static c => c, System.StringComparer.Ordinal).ToList();
        if (calls.Count == 0)
        {
            return;
        }

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine($"namespace {AttributeNamespace}.Generated");
        source.AppendLine("{");
        source.AppendLine($"    internal static class {RegistryClassName}");
        source.AppendLine("    {");
        // Init() only bootstraps; RefreshAll() is what a hot reload runs again (RaskHotReload.RefreshTargetTypeNames), and
        // Replace swaps this assembly's whole set, so a renamed or unscheduled job leaves the schedule with it.
        source.AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("        internal static void Init() => RefreshAll();");
        source.AppendLine();
        source.AppendLine($"        internal static void RefreshAll() => global::Rask.Jobs.JobSchedules.Replace(typeof({RegistryClassName}),");
        source.Append("            ").Append(string.Join(",\n            ", calls)).AppendLine(");");
        source.AppendLine("    }");
        source.AppendLine("}");
        context.AddSource(RegistryClassName + ".g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }

    private sealed record ScheduledJob(
        string Name, string? Call, DiagnosticDescriptor? Rule, string? Problem, SymbolLocation? Location);
}
