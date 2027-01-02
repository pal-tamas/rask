namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>InputOTP</c>: a code of a few characters, each in a cell of its own. <c>Ui.InputOTP.Bind(() =&gt; r.Code)</c> writes it to a member.</para>
///     <para><b>Controlled</b></para>
///     <para><c>Bind</c> writes the code to a member with every character.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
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
        Ui.InputOTP.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).MaxLength(MaxLength).Pattern(Pattern).Required(Required).OnComplete(OnComplete)[Children ?? []];

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.InputOTP.Value("").PostedUnder(Name).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).MaxLength(MaxLength).Pattern(Pattern).Required(Required).OnComplete(OnComplete)[Children ?? []];
}
