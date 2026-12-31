using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Rask.Core.Globalization;

namespace Rask.Core.Forms;

// What a model member is called where a reader sees it — a control's label, a filter's chip, the {0} of a validation
// message — read off its [Display] name (through its ResourceType when it names one), the one attribute .NET's
// Validator reads too. A member without one has no name of its own here, so each caller keeps its own fallback.
internal static class DisplayNames
{
    // A member's [Display], read once. Not the name itself: one a ResourceType names is in the reader's language,
    // which a live session can change between two reads. Bounded by the members of the models an app binds.
    private static readonly ConcurrentDictionary<MemberInfo, DisplayAttribute?> _declared = new();

    /// <summary>The name <paramref name="member" />'s <c>[Display]</c> gives it, or null.</summary>
    internal static string? Of(MemberInfo member) =>
        _declared.GetOrAdd(member, Read)?.GetName() is { Length: > 0 } displayed ? displayed : null;

    /// <summary>The name the member <paramref name="bound" /> reads gives it, or null for one that has none.</summary>
    internal static string? Of(LambdaExpression? bound) =>
        Declared(bound)?.GetName() is { Length: > 0 } displayed ? displayed : null;

    /// <summary>The help text the member <paramref name="bound" /> reads gives it — its <c>[Display(Description)]</c> — or null.</summary>
    internal static string? DescriptionOf(LambdaExpression? bound) =>
        Declared(bound)?.GetDescription() is { Length: > 0 } description ? description : null;

    /// <summary>The placeholder the member <paramref name="bound" /> reads gives it — its <c>[Display(Prompt)]</c> — or null.</summary>
    internal static string? PromptOf(LambdaExpression? bound) =>
        Declared(bound)?.GetPrompt() is { Length: > 0 } prompt ? prompt : null;

    /// <summary>
    ///     Whether <paramref name="member" />'s name comes from resources its <c>[Display]</c> names, so it is in the
    ///     reader's language already, and not a literal an app's own resources may translate.
    /// </summary>
    internal static bool FromResources(MemberInfo member) => _declared.GetOrAdd(member, Read)?.ResourceType is not null;

    /// <summary>VehicleCategory → "Vehicle category": a word at every capital that starts one, for a name nobody gave.</summary>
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
            ? char.ToLowerInvariant(name[0]) + name[1..]
            : name;

    /// <summary>
    ///     What a picker over <paramref name="bound" /> says of an id it was handed and no row it may show has — one the
    ///     address names, of a row that is gone or another tenant's: "No such depot." It names no row, so it tells of none.
    /// </summary>
    internal static string NoSuch(LambdaExpression bound)
    {
        var type = Nullable.GetUnderlyingType(bound.ReturnType) ?? bound.ReturnType;
        var member = Unwrapped(bound.Body) is MemberExpression { Member.Name: var called } ? called : type.Name;
        var name = Of(bound) ?? Words(TypedIds.Is(type) ? type.Name[..^"Id".Length] : member);
        return RaskStrings.Get(RaskString.ValidationNoSuch, "No such {0}.", Lowered(name));
    }

    private static DisplayAttribute? Declared(LambdaExpression? bound) =>
        Unwrapped(bound?.Body) is MemberExpression { Member: PropertyInfo or FieldInfo } member
            ? _declared.GetOrAdd(ExpressionAccessor.OwnMember(member), Read)
            : null;

    private static DisplayAttribute? Read(MemberInfo member) => member.GetCustomAttribute<DisplayAttribute>(inherit: true);

    // `() => (object)m.Count` names m.Count as much as `() => m.Count` does.
    private static Expression? Unwrapped(Expression? body) =>
        body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert ? convert.Operand : body;
}
