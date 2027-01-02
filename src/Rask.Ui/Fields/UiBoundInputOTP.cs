namespace Rask;

/// <summary>shadcn's <c>InputOTP</c> over a member: a code of a few characters, each in a cell of its own.</summary>
/// <remarks>
///     <para>
///         With nothing written inside it is one group of <see cref="MaxLength" /> cells: <c>Ui.InputOTP.Bind(() =&gt; r.Code).MaxLength(6)</c>. Groups and separators are written:
///         <c>[Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot], Ui.InputOTPSeparator, Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot]]</c>.
///     </para>
///     <para>The browser moves from cell to cell; a code pasted, or filled in from a message, fills them all.</para>
/// </remarks>
/// <typeparam name="T"><c>string</c>.</typeparam>
[RaskChainEntry("UiInputOTP")]
public sealed partial class UiBoundInputOTP<T> : UiBound<T>
{
    /// <summary>How many characters the code has, where no cells are written; six when unset.</summary>
    public int? MaxLength { get; set; }

    /// <summary>What it is made of: <c>.Digits</c>, <c>.Chars</c>, or both.</summary>
    public Ui.InputOTPPattern? Pattern { get; set; }

    /// <summary>Whether the browser asks for every character before it submits.</summary>
    public bool? Required { get; set; }

    /// <summary>Whether the member hears every character. Unset, it hears the code with the next press or submit.</summary>
    public bool? Live { get; set; }

    /// <summary>Runs with the code once its last character is typed.</summary>
    public Callback<string> OnComplete { get; set; }

    private string? _posts;

    /// <summary>What an unbound code is posted under.</summary>
    internal UiBoundInputOTP<T> PostedUnder(string? name)
    {
        _posts = name;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] cells = Children is { } written ? [.. written] : [Ui.InputOTPGroup[Enumerable.Range(0, MaxLength ?? 6).Select(static at => (Component?)Ui.InputOTPSlot.Key(at))]];
        var total = UiInputOTPSlot.Count(cells);
        var code = Current() as string ?? "";
        var field = FieldScope.For(ControlId);
        var scope = new OtpScope(ControlId, total, Math.Min(code.Length, total), IsLocked, field?.Invalid == true, Required == true, Pattern);
        Func<T, Task>? heard = OnChange.HasValue || OnComplete.HasValue ? Changed : null;
        var hidden = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(Bound).Live(Live == true || OnComplete.HasValue) : Input.Value(Value).Name(_posts).OnChange(heard!);

        return UiInputOTP.Drawn(Said(Div.Role("group").Aria(Names().Where(static n => n.Key is "labelledby" or "describedby").ToDictionary(StringComparer.Ordinal))
            .Data("rask-otp", Pattern switch { Ui.InputOTPPattern.Digits => "", Ui.InputOTPPattern.Chars => "alpha", _ => "alphanumeric" })), Class)[
            hidden.Key("code").Type(InputType.Hidden).Disabled(IsLocked),
            Context.Provide(scope)[cells]
        ];

        async Task Changed(T value)
        {
            await OnChange.Invoke(value!);
            await Completed(value);
        }

        async Task Bound(T? value)
        {
            await AfterBind.Invoke(value!);
            await Completed(value);
        }

        Task Completed(T? value) => value is string whole && whole.Length == total ? OnComplete.Invoke(whole).AsTask() : Task.CompletedTask;
    }
}
