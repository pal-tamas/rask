using System.Collections;
using System.Runtime.CompilerServices;
using Rask.Core.Forms;

namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>A word or a number that marks something: a status, a count, a category.</para>
///     <para><b>With Icon</b></para>
///     <para>Before the words or after them: the badge spaces an icon by where it stands.</para>
///     <para><b>Link</b></para>
///     <para>With an address it is a link. <c>Ui.Badge.Href("/orders")["3 open orders"]</c></para>
///     <para><b>How it stands</b></para>
///     <para><c>Ui.Badge.Good["Filed"]</c>, <c>Ui.Badge.Warning["Late"]</c> and <c>Ui.Badge.Bad["Refused"]</c>: green, amber and red, as shadcn's badge page writes its custom colours.</para>
///     <para><b>A filter in force</b></para>
///     <para>
///         <c>Ui.Badge.Filter(Company, Companies)["Company"]</c> shows a filter the list is narrowed by and lets it go at a press: a link to the page's own address
///         without that member, and without the page. Its words are the label, then the member's value: a number, a day, a period, an enum's name, or, over the
///         field's own choices, the name of the row an id stands for (one id or many). Nothing is drawn while the member holds nothing, so a row of them draws
///         only the filters in force. The member's name in the address is the name written (<c>Company</c>); another is <c>key: "from-distributed"</c>.
///         <c>Ui.FilterChips[…]</c> holds them and adds a link that lets every one go, from two in force.
///     </para>
/// </remarks>
public sealed partial class UiBadge
{
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria) => UiDrawing.Space(Children);

    private bool _absent;
    private string? _says;
    private Component? _reads;
    private bool _letGo;
    private string? _member;

    /// <summary>Whether this is a filter that is in force, and the member it lets go of.</summary>
    internal bool InForce => _letGo && !_absent;

    internal string? Member => _member;

    /// <summary>How something stands: <c>Ui.Badge.Good</c>, <c>.Warning</c> or <c>.Bad</c>.</summary>
    public Ui.BadgeTone? Tone { get; set; }

    /// <inheritdoc />
    protected override string? ResolveClass() => Tone is { } tone
        ? Kit.Joined(base.ResolveClass(), "ui-badge-tone-" + tone.ToString().ToLowerInvariant(), " ")
        : base.ResolveClass();

    /// <summary>A filter in force, over its list: a press lets it go. Nothing is drawn while <paramref name="held" /> holds nothing.</summary>
    /// <param name="held">The member the page filters by: <c>Name</c>.</param>
    /// <param name="key">The member's key in the address where that is not its name.</param>
    /// <param name="said">Filled by the compiler: what was written for <paramref name="held" />.</param>
    public UiBadge Filter(object? held, string? key = null, [CallerArgumentExpression(nameof(held))] string said = "") =>
        Hold(held, key, said, Says(held), null);

    /// <summary>A filter in force that holds the id of a row, or several: its words are what the field's own <paramref name="choices" /> call them.</summary>
    /// <param name="held">The member the page filters by: an id, or a list of them.</param>
    /// <param name="choices">The rows the field picks from.</param>
    /// <param name="key">The member's key in the address where that is not its name.</param>
    /// <param name="said">Filled by the compiler: what was written for <paramref name="held" />.</param>
    public UiBadge Filter<TKey>(object? held, IChoiceSource<TKey> choices, string? key = null, [CallerArgumentExpression(nameof(held))] string said = "")
    {
        ArgumentNullException.ThrowIfNull(choices);
        IReadOnlyList<TKey> ids = held is TKey one ? [one] : [.. held as IEnumerable<TKey> ?? []];
        return Hold(held, key, said, null, ids.Count == 0 ? null : FilterNames.Of(choices).Ids(ids));
    }

    /// <summary>A filter in force that holds one of the few words a field offers.</summary>
    /// <param name="held">The member the page filters by.</param>
    /// <param name="choices">The rows the field picks from.</param>
    /// <param name="key">The member's key in the address where that is not its name.</param>
    /// <param name="said">Filled by the compiler: what was written for <paramref name="held" />.</param>
    public UiBadge Filter<TKey>(object? held, IReadOnlyList<ChoiceRow<TKey>> choices, string? key = null, [CallerArgumentExpression(nameof(held))] string said = "")
    {
        ArgumentNullException.ThrowIfNull(choices);
        return Hold(held, key, said, choices.Where(row => Equals(row.Id, held)).Select(static row => row.Text).FirstOrDefault(), null);
    }

    private UiBadge Hold(object? held, string? key, string said, string? words, Component? reads)
    {
        _absent = held is null or false or "" or ICollection { Count: 0 };
        if (_absent)
        {
            return this;
        }

        var member = _member = key ?? said[(said.LastIndexOf('.') + 1)..];
        Variant = Ui.BadgeVariant.Secondary;
        (_says, _reads, _letGo) = (words, reads, true);
        if (KitAddress.Route is { } route)
        {
            Href = KitAddress.Without(route, [member]);
        }

        return this;
    }

    // What a value is called in the words of a person: not a ticked box's, whose name says it.
    private static string? Says(object? held) => held switch
    {
        true => null,
        string text => text,
        int or long or short => Format.Number(Convert.ToInt64(held, System.Globalization.CultureInfo.InvariantCulture)),
        decimal number => Format.Number(number),
        DateOnly day => Format.Day(day),
        Rask.Values.DateRange days => days.ToString(),
        Enum named => EnumOptions.Of(named.GetType()).Where(option => Equals(option.Value, named)).Select(static option => option.Label).FirstOrDefault() ?? DisplayNames.Words(named.ToString()),
        IEnumerable many => string.Join(", ", many.Cast<object?>().Select(Says).Where(static word => word is not null)),
        null => null,
        var other => other.ToString(),
    };

    /// <inheritdoc />
    protected override string? TagName => _absent ? null : base.TagName;

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => _letGo || _absent ? null : base.ChildrenArray; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren()
    {
        if (_absent)
        {
            return [];
        }

        if (!_letGo)
        {
            return base.RenderChildren();
        }

        Component?[] drawn =
        [
            .. Children ?? [],
            _says is null ? null : (Component)$": {_says}",
            _reads is null ? null : (Component)": ",
            _reads,
            Lucide.X,
            Markup.Span.Class("sr-only")[RaskStrings.Get(RaskString.FilterLetGo, "Remove filter")],
        ];
        UiDrawing.Space(drawn.Where(static c => c is not null));
        return drawn;
    }

}
