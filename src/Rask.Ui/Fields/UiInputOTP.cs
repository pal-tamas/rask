namespace Rask;

/// <summary>shadcn's <c>InputOTP</c>: a code of a few characters, each in a cell of its own. <c>Ui.InputOTP.Bind(() =&gt; r.Code)</c> writes it to a member.</summary>
public sealed partial class UiInputOTP : UiPlain
{
    /// <inheritdoc cref="UiBoundInputOTP{T}.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiBoundInputOTP{T}.Pattern" />
    public Ui.InputOTPPattern? Pattern { get; set; }

    /// <inheritdoc cref="UiBoundInputOTP{T}.Required" />
    public bool? Required { get; set; }

    /// <inheritdoc cref="UiBoundInputOTP{T}.OnComplete" />
    public Callback<string> OnComplete { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.InputOTP.Bind(bind).Id(Id).Class(Class).Disabled(Disabled).MaxLength(MaxLength).Pattern(Pattern).Required(Required).OnComplete(OnComplete)[Children ?? []];

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.InputOTP.Value("").Id(Id).Class(Class).Disabled(Disabled).MaxLength(MaxLength).Pattern(Pattern).Required(Required).OnComplete(OnComplete)[Children ?? []];
}
