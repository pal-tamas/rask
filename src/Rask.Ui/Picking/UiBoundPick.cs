namespace Rask;

/// <summary>What the kit's bound pickers share: the rows they are handed, the answers their member holds, and what a pick writes.</summary>
/// <typeparam name="T">The member's type: a value, a value or nothing, or a collection of them.</typeparam>
public abstract partial class UiBoundPick<T> : UiBound<T>, ILockedControl
{
    private readonly int _instance = InstanceNumbers.Next();

    // The form the member belongs to, as the last render found it: a pick is written from a handler, which runs outside any render and would find none.
    private EditContext? _form;
    private T? _own;
    private bool _kept;

    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>The name its answer is posted under by a plain HTML form; its member's when unset.</summary>
    public string? Name { get; set; }

    bool ILockedControl.Locked => IsLocked;

    string INamesDrawnControls.Called => Called;

    string? INamesDrawnControls.PostsUnder => DrawnDisabled.PostsUnder(Name, Bind);

    private protected abstract string Called { get; }

    private protected IOffered? Offered { get; private set; }

    /// <summary>Whether the member holds several answers.</summary>
    private protected static bool Several { get; } = Answers.Several(typeof(T));

    private protected UiBoundPick<T> Take(IOffered? items)
    {
        Offered = items;
        return this;
    }

    private protected InvalidOperationException NoRows() =>
        new($"{Called} of several answers takes its rows from .Items(…): .Items(Product.Choices(p => p.Name)), .Items(names).");

    /// <summary>What the control asks of the list, for the rows of <paramref name="items" />.</summary>
    private protected PickerAsk Asking(IOffered? items) => new()
    {
        ControlId = Bind is null && Id is null ? "ui-pick-" + _instance.ToString(CultureInfo.InvariantCulture) : ControlId,
        Items = items,
        Current = Chosen,
        Commit = Write,
        Many = Several,
        Locked = IsLocked,
        Placeholder = Placeholder,
        Bound = Bind,
        Look = Class,
        Names = Aria,
        Marks = Data,
        Attributes = Attributes,
        Posts = DrawnDisabled.PostsUnder(Name, Bind),
    };

    private IReadOnlyList<object?> Chosen()
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        return Answers.In(_kept ? _own : current, Several);
    }

    private T Held(IReadOnlyList<object?> picked)
    {
        if (Several)
        {
            // Of rows written out, the member's own type says what its answers are.
            var declared = Bind is { } bind ? ExpressionAccessor.Parse(bind).PropertyType : typeof(T);
            return (T)(Offered?.Collect(declared, picked) ?? Answers.Of(declared, picked));
        }

        return picked is [{ } only, ..] ? (T)only : default!;
    }

    private Task Write(IReadOnlyList<object?> picked)
    {
        var value = Held(picked);
        if (Bind is null && !OnChange.HasValue)
        {
            (_own, _kept) = (value, true); // nobody else keeps it
            return Task.CompletedTask;
        }

        var (accessor, context, current) = FormCommit.Resolve(this);
        var form = context ?? _form;
        return Answers.IsNoChange(accessor, form, current, value, Several) ? Task.CompletedTask : FormCommit.CommitAsync(this, accessor, form, value);
    }
}
