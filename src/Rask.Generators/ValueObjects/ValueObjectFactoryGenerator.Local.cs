using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Rask.Generators;

// `FromLocal(local, zone)` for a value object declared from Moment — `ParcelMoment(DateTime Value) : Moment(Value)`: a
// wall-clock time of a zone (a printer that reports its own local time, without an offset) made into the instant it names,
// by the one rule a Moment follows (GeneratedValueRules.MomentFromLocal), then made through Create, so its rules are asked
// as they are for any other value. One the record declares itself is left alone, and so is one over a nullable member.
public sealed partial class ValueObjectFactoryGenerator
{
    private static void AppendFromLocal(StringBuilder s, ValueObject value)
    {
        if (value.OwnFromLocal || !value.OneValue || value.Parameters[0].Nullable ||
            !string.Equals(value.ValueBase, "Moment", System.StringComparison.Ordinal) ||
            !string.Equals(value.Parameters[0].Iso, "yyyy-MM-ddTHH:mm:ss", System.StringComparison.Ordinal))
        {
            return;
        }

        var name = value.Name;
        s.AppendLine();
        s.Append("    /// <summary>The moment the clocks of <paramref name=\"zone\" /> showed as <paramref name=\"local\" />, as a <see cref=\"").Append(name)
            .AppendLine("\" />, once its rules accept it: a local time from a device that keeps its zone's time, made an instant.</summary>");
        s.AppendLine("    /// <remarks>A time the clock shows twice when summer time ends is its first occurrence; one it skips when summer time begins is moved forward by the jump.</remarks>");
        s.AppendLine("    /// <param name=\"local\">The local time; one of <c>DateTimeKind.Utc</c> or <c>DateTimeKind.Local</c> is the instant it names.</param>");
        s.AppendLine("    /// <param name=\"zone\">The zone whose clocks showed it; null for the app's own, <c>Clock.Zone</c> (never the server's).</param>");
        AppendFieldParameter(s);
        s.AppendLine("    /// <returns>The value, its rules met.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.UnprocessableContent\">A rule refuses it.</exception>");
        s.Append("    public static ").Append(Hides(value)).Append(name)
            .AppendLine(" FromLocal(global::System.DateTime local, global::System.TimeZoneInfo? zone = null, string? field = null) =>");
        s.Append("        Create(").Append(Rules).AppendLine(".MomentFromLocal(local, zone), field);");
    }

    // A FromLocal of its own, declared in any part of the record.
    private static bool DeclaresFromLocal(INamedTypeSymbol type) =>
        type.GetMembers("FromLocal").OfType<IMethodSymbol>().Any(static m => !m.IsImplicitlyDeclared);
}
