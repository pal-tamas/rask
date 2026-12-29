using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK167 — a moment read off the app's own clock (<c>Clock.Now</c>) written into a member whose column is marked
///     <c>b.Property(x =&gt; x.RecordedAt).StoredInUtc()</c>.
/// </summary>
/// <remarks>
///     <para>
///         <c>StoredInUtc()</c> is for values that ARRIVE as UTC from outside the app — a data logger's download, whose
///         activity times are UTC — in an app that keeps its moments as the wall clock
///         (<c>StoredTimes.Local</c>). What the app makes itself, from its own clock, is stored as its other moments are;
///         a column that mixes the two is one nobody can read by eye. A warning; an error under <c>&lt;RaskStrict&gt;</c>.
///     </para>
///     <para>
///         The marks are collected over the whole compilation, so the diagnostic is reported as the compilation ends: a
///         build shows it, the editor's live analysis may not. A write whose value names <c>Clock.Now</c> (or the
///         machine's <c>UtcNow</c>/<c>Now</c>) anywhere in its expression is flagged — <c>x.RecordedAt =
///         RecordedAt.Create(Clock.Now.UtcDateTime)</c>, an object initializer's <c>RecordedAt = Moment.At(Clock.Now)</c>.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StoredInUtcClockAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK167";

    private const string MarkHost = "Rask.Data.StoredInUtcBuilderExtensions";

    /// <summary>A moment of the app's own clock is written into a column kept as UTC: '{0}' is marked StoredInUtc(), for times that arrive as UTC from outside the app, and is given a moment of the .</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ActivityAt(DateTime Value) : Moment(Value);
    ///
    /// public sealed partial class Activity : Aggregate<ActivityId>
    /// {
    ///     public ActivityAt StartedAt { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Activity> b) => b.Property(a => a.StartedAt).StoredInUtc();
    ///
    ///     public void Load() => StartedAt = ActivityAt.Create(Clock.Now.UtcDateTime);   // RASK167
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ActivityAt(DateTime Value) : Moment(Value);
    ///
    /// public sealed partial class Activity : Aggregate<ActivityId>
    /// {
    ///     public ActivityAt StartedAt { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Activity> b) => b.Property(a => a.StartedAt).StoredInUtc();
    ///
    ///     public void Load(DateTime utcOnTheCard) => StartedAt = ActivityAt.Create(utcOnTheCard);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A moment of the app's own clock is written into a column kept as UTC",
        "'{0}' is marked StoredInUtc(), for times that arrive as UTC from outside the app, and is given a moment of the "
        + "app's own clock — store the app's own moments as its other moments are, and keep StoredInUtc() for external UTC times",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In an app that keeps its moments as the wall clock (StoredTimes.Local), b.Property(x => x.At).StoredInUtc() "
                     + "marks a column whose values really arrive as UTC from an external source, such as a data logger's "
                     + "download. Everything the app makes — Clock.Now, a time a person typed, a wall time read off a file — "
                     + "is stored as its other moments are. A warning; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(MarkHost) is not { } host)
            {
                return;
            }

            var marked = new ConcurrentDictionary<IPropertySymbol, byte>(SymbolEqualityComparer.Default);
            var writes = new ConcurrentBag<(IPropertySymbol Property, Location Location)>();

            start.RegisterOperationAction(c => Mark(c, host, marked), OperationKind.Invocation);
            start.RegisterOperationAction(c => Write(c, writes), OperationKind.SimpleAssignment);
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var (property, location) in writes.Where(w => marked.ContainsKey(w.Property)))
                {
                    end.ReportDiagnostic(Diagnostic.Create(Rule, location, property.Name));
                }
            });
        });
    }

    // b.Property(x => x.RecordedAt).StoredInUtc(): the member the lambda names.
    private static void Mark(OperationAnalysisContext context, INamedTypeSymbol host, ConcurrentDictionary<IPropertySymbol, byte> marked)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        if (!string.Equals(method.Name, "StoredInUtc", StringComparison.Ordinal) || !SymbolEqualityComparer.Default.Equals(method.ContainingType, host))
        {
            return;
        }

        var receiver = call.Instance ?? call.Arguments.FirstOrDefault()?.Value;
        while (receiver is IConversionOperation conversion)
        {
            receiver = conversion.Operand;
        }

        if (receiver is IInvocationOperation { TargetMethod.Name: "Property" } property &&
            property.Arguments.Select(static a => Unwrapped(a.Value)).OfType<IAnonymousFunctionOperation>().FirstOrDefault() is { } lambda &&
            lambda.Body.Operations.OfType<IReturnOperation>().FirstOrDefault()?.ReturnedValue is { } returned &&
            Unwrapped(returned) is IPropertyReferenceOperation { Property: var member })
        {
            marked.TryAdd(member.OriginalDefinition, 0);
        }
    }

    // A write whose value reads the app's own clock, kept until the compilation's marks are all known.
    private static void Write(OperationAnalysisContext context, ConcurrentBag<(IPropertySymbol, Location)> writes)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is IPropertyReferenceOperation { Property: var property } && ReadsTheClock(assignment.Value))
        {
            writes.Add((property.OriginalDefinition, assignment.Syntax.GetLocation()));
        }
    }

    private static bool ReadsTheClock(IOperation value) =>
        value.DescendantsAndSelf().OfType<IPropertyReferenceOperation>().Any(static p => p.Property is
        {
            IsStatic: true,
            Name: "Now" or "UtcNow",
            ContainingType: { } type,
        } && (type.SpecialType == SpecialType.System_DateTime || type.ToDisplayString() is "Rask.Clock" or "System.DateTimeOffset"));

    private static IOperation Unwrapped(IOperation operation) => operation switch
    {
        IDelegateCreationOperation { Target: var target } => Unwrapped(target),
        IConversionOperation { Operand: var operand } => Unwrapped(operand),
        _ => operation,
    };
}
