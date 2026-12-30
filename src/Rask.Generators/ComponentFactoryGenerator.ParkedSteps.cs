using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Rask.Generators.Shared;

namespace Rask.Generators;

public sealed partial class ComponentFactoryGenerator
{
    // A STEP BEFORE THE TYPE IS KNOWN. `EditorSheet.Heading("Change").Model(order)`: the heading says nothing of T, and a
    // component of an unknown T cannot be made. So a chain that opens with such a step parks what it is given in a struct
    // that names no type, and the opening that does name one makes the component and hands it all over.
    //
    // One struct per set of REQUIRED steps already taken, as the states are, so the opening still knows by its type what the
    // chain owes; every struct holds all the values, the optional ones with a mark of which were written.
    //
    // For a component written by hand only: an element's steps are the whole of HTML. A form control parks too, whatever its type
    // says: `MoneyField.Class("w-40").Bind(() => r.Price)` is still no component until it knows where its value lives. A handler
    // (`Callback`) is given once the component is there, whose methods it may name.
    //
    // Not the controls of Rask.Old, whose pages open every chain with its Bind: three thousand lines of API for a kit that is finished.
    private static bool Parks(IReadOnlyCollection<Candidate> group, Candidate? container, string assemblyName) =>
        group.Count == 1 && container is null && !(group.First().FormControl is not null && string.Equals(assemblyName, "Rask_Old", StringComparison.Ordinal))
        && group.First() is { IsElement: false } c && (c.HasParameterlessCtor || c.HasDIConstructor) && (c.TypeParameters.Length != 0 || HasModeOpening(c))
        && Openings(c) is { Count: > 0 } openings && openings.All(static o => o.Count == 1);

    private static List<ParkedStep> ParkedSteps(Candidate c)
    {
        var names = ParseTypeParameters(c.TypeParameters);
        var required = RequiredSteps(c).Where(r => MentionedTypeParameters(r.ParamTypeFqn, names).Count == 0).ToList();
        var taken = new HashSet<string>(RequiredSteps(c).Select(static r => r.PropertyName).Concat(Openings(c).Select(static o => o[0].PropertyName)), StringComparer.Ordinal);
        var optional = OwnSetterProps(c).Where(p =>
            !taken.Contains(p.Name) && !p.IsDelegate && CarrierDelegates(p.TypeFqn).Count == 0
            && MentionedTypeParameters(p.TypeFqn, names).Count == 0);
        return
        [
            .. required.Select(static r => new ParkedStep(r.ParamName, r.ParamTypeFqn, r.Summary, r)),
            .. optional.Select(static p => new ParkedStep(p.Name, p.TypeFqn, p.Summary, null)),
        ];
    }

    private static List<HashSet<string>> ParkedStates(List<ParkedStep> steps)
    {
        List<HashSet<string>> states = [new(StringComparer.Ordinal)];
        foreach (var step in steps.Where(static s => s.Required is not null))
        {
            states.AddRange(states.Select(s => new HashSet<string>(s, StringComparer.Ordinal) { step.Name }).ToList());
        }

        return states;
    }

    private static string ParkedName(Candidate c, IEnumerable<string> satisfied) =>
        StateKey(satisfied) is { Length: > 0 } key ? "RaskParked_" + c.TypeName + "_" + key : "RaskParked_" + c.TypeName;

    // On the seed: every step that names no type, each the first of a parked chain — and, for a control, the chain with no step as a field takes it.
    private static void EmitParkingSteps(StringBuilder sb, Candidate c, string? unbound, string pad)
    {
        foreach (var step in ParkedSteps(c))
        {
            EmitParkedStep(sb, c, step, new HashSet<string>(StringComparer.Ordinal), "new " + ParkedName(c, []) + " { __key = _key }", pad);
        }

        if (unbound is not null)
        {
            EmitUnbound(sb, c, SeedName(c), unbound, pad);
        }
    }

    private static void EmitParkedStates(
        StringBuilder sb, Candidate c, string pad, string assemblyName, string runtimePrefix, string visibility, string hidden)
    {
        var steps = ParkedSteps(c);
        if (steps.Count == 0)
        {
            return;
        }

        // The seed's own holds nothing yet: a chain with no optional step leaves its fields as they are.
        sb.AppendLine("#pragma warning disable CS0649");
        foreach (var state in ParkedStates(steps))
        {
            sb.Append(pad).Append("/// <summary>").Append(c.TypeName).AppendLine(" before a step has said its type.</summary>");
            sb.Append(pad).AppendLine(hidden);
            var unbound = state.Count == RequiredSteps(c).Count ? UnboundType(c) : null;
            sb.Append(pad).Append(visibility).Append(" struct ").Append(ParkedName(c, state)).AppendLine(unbound is null ? "" : UnboundInterface);
            sb.Append(pad).AppendLine("{");
            sb.Append(pad).AppendLine("    internal object? __key;");
            sb.Append(pad).AppendLine("    internal ulong __written;");
            foreach (var step in steps)
            {
                sb.Append(pad).Append("    internal ").Append(step.Type).Append(" __").Append(step.Name).AppendLine(";");
            }

            sb.Append(pad).AppendLine();
            sb.Append(pad).AppendLine("    /// <summary>Sets the reconciliation identity — which item this is.</summary>");
            sb.Append(pad).Append("    public ").Append(ParkedName(c, state)).AppendLine(" Key(object? key) { var __p = this; __p.__key = key; return __p; }");
            foreach (var step in steps.Where(s => s.Required is null || !state.Contains(s.Name)))
            {
                EmitParkedStep(sb, c, step, state, "this", pad + "    ");
            }

            foreach (var opening in Openings(c))
            {
                EmitParkedOpening(sb, c, opening, steps, state, pad + "    ", assemblyName, runtimePrefix);
            }

            if (unbound is not null)
            {
                EmitUnbound(sb, c, ParkedName(c, state), unbound, pad + "    ");
            }

            sb.Append(pad).AppendLine("}");
        }

        sb.AppendLine("#pragma warning restore CS0649");
    }

    // The next parked chain, which holds all this one does. Two sets of required steps are two types, so the values are
    // carried over one by one.
    private static void EmitParkedStep(StringBuilder sb, Candidate c, ParkedStep step, HashSet<string> state, string from, string pad)
    {
        var steps = ParkedSteps(c);
        var next = step.Required is null ? state : new HashSet<string>(state, StringComparer.Ordinal) { step.Name };
        var name = CSharpNames.Escape(step.Name);
        var type = ParkedName(c, next);
        // The struct names no type, so neither may what it says of one.
        EmitDocComment(sb, TypeParameterReference.Replace(step.Summary, "<c>${name}</c>"), pad);
        sb.Append(pad).Append("public ").Append(type).Append(' ').Append(name).Append('(').Append(step.Type).AppendLine(" value)");
        sb.Append(pad).AppendLine("{");
        sb.Append(pad).Append("    var __f = ").Append(from).AppendLine(";");
        sb.Append(pad).Append("    return new ").Append(type).Append(" { __key = __f.__key, __written = __f.__written | ")
            .Append(ParkedBit(steps, step));
        foreach (var held in steps.Select(static s => s.Name))
        {
            sb.Append(", __").Append(held).Append(" = ").Append(string.Equals(held, step.Name, StringComparison.Ordinal) ? "value" : "__f.__" + held + "!");
        }

        sb.AppendLine(" };");
        sb.Append(pad).AppendLine("}");

        if (step.Type is "bool" or "bool?")
        {
            sb.Append(pad).Append("/// <summary>Sets <c>").Append(step.Name).AppendLine("</c> to <c>true</c>.</summary>");
            sb.Append(pad).Append("public ").Append(type).Append(' ').Append(name).Append("() => ").Append(name).AppendLine("(true);");
        }

        if (JoinsClasses(step.Name, step.Type))
        {
            sb.Append(pad).Append("/// <summary>Sets <c>").Append(step.Name).AppendLine("</c> to these names joined by one space; null and blank ones are left out.</summary>");
            sb.Append(pad).Append("public ").Append(type).Append(' ').Append(name)
                .Append("(params global::System.ReadOnlySpan<string?> parts) => ").Append(name).AppendLine("(global::Rask.Core.BuilderRuntime.JoinClasses(parts));");
        }
    }

    private static string ParkedBit(List<ParkedStep> steps, ParkedStep step) => "0x" + (1UL << steps.IndexOf(step)).ToString("X", System.Globalization.CultureInfo.InvariantCulture) + "UL";

    // The opening that names the type: the component is made and keyed, then given what was parked, then its own.
    private static void EmitParkedOpening(
        StringBuilder sb, Candidate c, List<EntryInference> opening, List<ParkedStep> steps, HashSet<string> state,
        string pad, string assemblyName, string runtimePrefix)
    {
        var satisfied = SatisfiedBy(c, opening);
        satisfied.UnionWith(steps.Where(s => s.Required is not null && state.Contains(s.Name)).Select(static s => s.Required!.Value.PropertyName));
        EmitBuildingStep(
            sb, c, pad, assemblyName, runtimePrefix, opening[0],
            [.. steps.Where(s => s.Required is not null && state.Contains(s.Name)).Select(static s => (s.Required!.Value, "__" + s.Name))],
            satisfied, carriesKey: true, key: "__key", then: build =>
            {
                foreach (var step in steps.Where(static s => s.Required is null))
                {
                    build.Append(pad).Append("    if ((__written & ").Append(ParkedBit(steps, step)).Append(") != 0) { global::RaskBuilderSetters").Append(assemblyName)
                        .Append('.').Append(CSharpNames.Escape(step.Name)).Append("(__c, __").Append(step.Name).AppendLine("); }");
                }
            });
    }

    private static readonly Regex TypeParameterReference = new("<typeparamref name=\"(?<name>[^\"]+)\"\\s*/>", RegexOptions.Compiled | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private readonly record struct ParkedStep(string Name, string Type, string Summary, EntryInference? Required);
}
