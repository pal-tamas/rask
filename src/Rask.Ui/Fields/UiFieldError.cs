namespace Rask;

/// <summary>shadcn's <c>FieldError</c>: your words, or, in a field around a bound control, what the form refuses it for. Nothing while there is nothing to say.</summary>
/// <remarks>
///     <para><b>Of a list</b></para>
///     <para>What the form refuses a whole list for, "at least one", stands under its rows: <c>Ui.FieldError.Bind(() =&gt; r.Pistols)</c>. What a row is refused for stays in the row.</para>
/// </remarks>
public sealed partial class UiFieldError : UiBlock
{
    private LambdaExpression? _member;

    /// <summary>The member whose message it shows, where no field stands around one: <c>Ui.FieldError.Bind(() =&gt; r.Pistols)</c>.</summary>
    /// <param name="member">The member: a list, or any other.</param>
    /// <typeparam name="T">Its type.</typeparam>
    public UiFieldError Bind<T>(Expression<Func<T>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        _member = member;
        return this;
    }

    private FieldScope? Said => _member is { } member ? new FieldScope(FieldId.Derive(this, null, member, null), member, locked: false, described: false) : FieldScope.Here;

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private IEnumerable<Component?> Content => Children ?? (Said?.Message is { } message ? [message] : []);

    private bool IsDrawn => Content.Any();

    private HTMLDivElement Root(HTMLDivElement message) => message.Id(Said?.ErrorId);
}
