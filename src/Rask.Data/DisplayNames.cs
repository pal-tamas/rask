using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Rask.Data;

/// <summary>
///     What a sentence calls a type or a member: its <c>[DisplayName]</c> or <c>[Display(Name = …)]</c>, else its name in
///     words (<c>VehicleCategory</c> → "Vehicle category").
/// </summary>
internal static class DisplayNames
{
    /// <summary>The name of <paramref name="type" />, as written: "Tartály", "Vehicle category".</summary>
    internal static string Of(Type type) => Named(type) ?? Words(type.Name);

    /// <summary>The name of <paramref name="member" />, as written: "Név", "Tax number".</summary>
    internal static string Of(MemberInfo member) => Named(member) ?? Words(member.Name);

    /// <summary>The name <paramref name="type" />'s <c>[DisplayName]</c> or <c>[Display(Name = …)]</c> gives it, or null.</summary>
    internal static string? Named(Type type)
    {
        if (type.GetCustomAttribute<DisplayNameAttribute>(inherit: true)?.DisplayName is { Length: > 0 } named)
        {
            return named;
        }

        return type.GetCustomAttribute<DisplayAttribute>(inherit: true)?.GetName() is { Length: > 0 } displayed ? displayed : null;
    }

    /// <summary>
    ///     The name <paramref name="member" />'s <c>[Display(Name = …)]</c> gives it — through its <c>ResourceType</c> when it
    ///     names one — or null. A member's <c>[DisplayName]</c> is RASK131's, never read.
    /// </summary>
    internal static string? Named(MemberInfo member) =>
        member.GetCustomAttribute<DisplayAttribute>(inherit: true)?.GetName() is { Length: > 0 } label ? label : null;

    /// <summary>VehicleCategory → "Vehicle category": a word at every capital that starts one.</summary>
    internal static string Words(string name)
    {
        var words = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var letter = name[i];
            if (i > 0 && char.IsUpper(letter) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                words.Append(' ').Append(char.ToLowerInvariant(letter));
                continue;
            }

            words.Append(letter);
        }

        return words.ToString();
    }

    /// <summary>"Jármű" → "jármű", "VIN" and "VIN number" kept: a name read inside a sentence.</summary>
    internal static string Lowered(string name) =>
        name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1])
            ? char.ToLower(name[0], CultureInfo.InvariantCulture) + name[1..]
            : name;
}
