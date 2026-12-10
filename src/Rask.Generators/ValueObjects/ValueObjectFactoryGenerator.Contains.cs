using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Rask.Generators;

// A Range answers whether a value falls in it — `public bool InForce => Period.Contains(Clock.Now)` — the way an exclusive range
// counts it: half-open, from the start inclusive to the end exclusive, and an open end never ends. Written into the
// record with its ends' own type, so a moment is asked of a range of moments and nothing else; only where the two ends
// are of one type, and not when the record declares a Contains of its own.
public sealed partial class ValueObjectFactoryGenerator
{
    private static bool DeclaresContains(INamedTypeSymbol type) =>
        type.GetMembers("Contains").OfType<IMethodSymbol>().Any(static m => !m.IsImplicitlyDeclared);

    private static void AppendContains(StringBuilder s, ValueObject value)
    {
        if (!string.Equals(value.ValueBase, "Range", StringComparison.Ordinal) || value.DateRange is not null || value.OwnContains ||
            value.Parameters.Count != 2)
        {
            return;
        }

        var (start, end) = (value.Parameters[0], value.Parameters[1]);
        var type = start.Type.TrimEnd('?');
        if (!string.Equals(type, end.Type.TrimEnd('?'), StringComparison.Ordinal))
        {
            return;
        }

        var compare = "global::System.Collections.Generic.Comparer<" + type + ">.Default.Compare";
        var from = start.Nullable
            ? start.Name + " is { } __start && " + compare + "(value, __start) >= 0"
            : compare + "(value, " + start.Name + ") >= 0";
        var to = end.Nullable
            ? "(" + end.Name + " is not { } __end || " + compare + "(value, __end) < 0)"
            : compare + "(value, " + end.Name + ") < 0";

        s.AppendLine();
        s.Append("    /// <summary>Whether <paramref name=\"value\" /> falls in the range: from <see cref=\"").Append(start.Name)
            .Append("\" />, inclusive, to <see cref=\"").Append(end.Name)
            .AppendLine("\" />, exclusive — half-open, as an exclusive range counts it — and an open end never ends.</summary>");
        s.AppendLine("    /// <param name=\"value\">The value asked about: <c>period.Contains(Clock.Now)</c>.</param>");
        s.AppendLine("    /// <returns>Whether the range holds it.</returns>");
        s.Append("    public bool Contains(").Append(type).AppendLine(" value) =>");
        s.Append("        ").Append(from).Append(" && ").Append(to).AppendLine(";");
    }
}
