namespace Rask.Core.Forms;

/// <summary>
///     What every <c>Form.Model(query)</c> below it draws while its record is read, when it can't be, and when somebody changed it meanwhile: the
///     app's own look, said once.
/// </summary>
/// <remarks>
///     <para>
///         Provide one around the router. A step on a form, <c>.Loading(…)</c>, <c>.Failed(…)</c> or <c>.ChangedMeanwhile(…)</c>, wins over it
///         there, and a second one further in wins over the first below it. What is left out stays the framework's.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>Showing the exception's message in <see cref="Failed" />: it is written for the log.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Components;
/// using Rask.Core.Forms;
///
/// public sealed partial class Shell : Component
/// {
///     private static readonly QueryFormLook Forms = new()
///     {
///         Loading = () => P["Loading…"],
///         Failed = e => P.Role("alert")[e is NotFound gone ? gone.Sentence : "It could not be read."],
///         ChangedMeanwhile = reload => P.Role("status")["Someone changed this. ", Button.Type(ButtonType.Button).OnClick(reload)["Reload"]]
///     };
///
///     protected override Component? Render() => Context.Provide(Forms)[Router];
/// }
///     ]]></code>
/// </example>
public sealed record QueryFormLook
{
    /// <summary>What stands where the fields will, while the query reads.</summary>
    public Func<Component?>? Loading { get; init; }

    /// <summary>What stands in for the form when the query failed, given what it threw.</summary>
    public Func<Exception, Component?>? Failed { get; init; }

    /// <summary>What is drawn above the fields once somebody else changed the record, given the reload that takes it as it is now.</summary>
    public Func<Action, Component?>? ChangedMeanwhile { get; init; }
}
