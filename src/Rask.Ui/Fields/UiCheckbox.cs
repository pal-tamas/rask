namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Checkbox</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</para>
///     <para><b>Checked State</b></para>
///     <para><c>Ui.Checkbox.Bind(() =&gt; _isOpen)</c> keeps a member with the box. <c>.Checked()</c> ticks one that nothing keeps.</para>
///     <para><b>Invalid State</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
///     <para><b>Disabled</b></para>
///     <para><c>.Disabled()</c> on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.</para>
/// </remarks>
public sealed partial class UiCheckbox : UiPlain
{
    /// <summary>Ticked at first.</summary>
    public bool? Checked { get; set; }

    /// <summary>Neither ticked nor clear: some of what it stands for is chosen, as over a table with some of its rows chosen. A press ticks it.</summary>
    public bool? Indeterminate { get; set; }

    /// <summary>Runs with whether it is ticked, once that changed.</summary>
    public Callback<bool> OnCheckedChange { get; set; }

    private protected override bool Beside => true;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Checkbox.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var box = Drawn(Input.Of<bool>().Type(InputType.Checkbox).Id(Id).Name(Name).Data(Pairs.With(Data, Pairs.When(Indeterminate is not null, "rask-indeterminate", Indeterminate == true ? "true" : "false"))).Aria(Aria).Attributes(Attributes).Checked(Indeterminate == true ? false : Checked).Disabled(Disabled == true), Class);
        return OnCheckedChange.HasValue ? box.OnChange(OnCheckedChange) : box;
    }
}
