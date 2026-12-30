using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component runs, declared as a member, so that the page can show how it stands: running, refused or done. A button and a form
///     take it as their handler.
/// </summary>
/// <remarks>
///     <para>
///         <c>Command</c> alone takes nothing, <c>Command&lt;TArg&gt;</c> the row it is about or a form's request, and
///         <c>Command&lt;TArg, TResult&gt;</c> answers too. After a save every <see cref="Query{T}" /> over what was saved reads again.
///     </para>
///     <list type="table">
///         <listheader><term>Write</term><description>For</description></listheader>
///         <item><term><c>.OnClick(Clear)</c>, <c>.OnSubmit(Save)</c></term><description>a button, a form</description></item>
///         <item><term><c>.OnClick(() => Remove.Run(id))</c></term><description>a button of one row</description></item>
///         <item><term><c>Remove.IsRunning(id)</c></term><description>whether it runs for that row</description></item>
///         <item><term><c>.OnSuccess(note => …)</c></term><description>what follows when it went well</description></item>
///         <item><term><c>Clear.Reset()</c></term><description>forgets how the last run ended</description></item>
///     </list>
///     <para>
///         <c>State</c> is <c>Idle</c>, <c>Running</c>, <c>Done</c>, <c>Refused</c> with the <c>Sentence</c> for the reader, or
///         <c>Faulted</c>. A refusal is also shown as a message by itself, so a page needs this only to say it in a place of its own.
///     </para>
///     <para>
///         A second press while it runs for the same row joins the first: the write is made once. Different rows run side by side.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Naming a command for every button. <c>.OnClick(() => Note.Delete(id))</c> makes the same write, and a refusal is
///         shown as well. Name one when the page shows its state, or two places run it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record NoteText(string Value) : Text(Value, MaxLength: 500);
///
/// public sealed partial class Note : Aggregate<NoteId>
/// {
///     public NoteText Text { get; private set; }
///
///     public static Task<Note> Create(CreateRequest r) => Create<Note>(r);
///
///     public new void Delete() => base.Delete();
/// }
///
/// [Route("/notes")]
/// public sealed partial class NotesPage : Component
/// {
///     private readonly Note.CreateRequest Model = new();
///
///     private Query<List<NoteRead>> Notes => Query(() => Note.OrderBy(n => n.Text));
///
///     private Command<Note.CreateRequest, Note> Save => Command((Note.CreateRequest r) => Note.Create(r))
///         .OnSuccess(note => Toast.Success($"{note.Text} saved."));
///
///     private Command<NoteId> Remove => Command((NoteId id) => Note.Delete(id));
///
///     protected override Component? Render() =>
///     [
///         Ui.Form.Model(Model).OnSubmit(Save)[r => [
///             Ui.Field.Bind(() => r.Text).Label("Note"),
///             Ui.Button.Primary.Submit["Add"]
///         ]],
///         Remove.State is Refused no ? P[no.Sentence] : null,
///         Ul[(Notes.Data ?? []).Select(n => Li.Key(n.Id)[
///             n.Text,
///             Button.Disabled(Remove.IsRunning(n.Id)).OnClick(() => Remove.Run(n.Id))["Delete"]
///         ])]
///     ];
/// }
///     ]]></code>
/// </example>
/// <page address="commands" title="Commands" group="Data" order="12" steps="none" description="Write from a C# component and show how it stands: a command runs an aggregate's method, once at a time for each row, and says running, refused or done." search="Commands in C# components: a write and its state" />
public sealed class Command
{
    private readonly CommandRuns _runs = new();
    private readonly Func<Task> _run;
    private Func<Task>? _onSuccess;

    internal Command(Func<Task> run) => _run = run;

    /// <summary>How the last run stands: <c>Close.State is Refused no ? P[no.Sentence] : null</c>.</summary>
    public CommandState State => _runs.State switch
    {
        Running running => running,
        Done done => done,
        Refused refused => refused,
        Faulted faulted => faulted,
        _ => Idle.Instance,
    };

    /// <summary>Whether it is running.</summary>
    public bool IsRunning => _runs.IsRunning(None.Value);

    /// <summary>Runs it, or joins the run on its way. A failure stays in <see cref="State" /> and is thrown on, for the handler to answer.</summary>
    /// <returns>The run.</returns>
    public Task Run() => _runs.Run(None.Value, Running.Instance, async () =>
    {
        // On the caller's own context, as OnSuccess is the page's code.
        await _run();
        if (_onSuccess is { } then)
        {
            await then();
        }

        return None.Value;
    }, static _ => Done.Instance);

    /// <summary>What follows a run that succeeded: <c>Command(() =&gt; Period.Close(Id)).OnSuccess(() =&gt; Toast.Success("Closed."))</c>.</summary>
    /// <param name="then">Runs before the command is <see cref="Done" />.</param>
    /// <returns>This command.</returns>
    public Command OnSuccess(Action then)
    {
        ArgumentNullException.ThrowIfNull(then);
        return OnSuccess(() =>
        {
            then();
            return Task.CompletedTask;
        });
    }

    /// <summary>What follows a run that succeeded, awaited before the command is <see cref="Done" />.</summary>
    /// <param name="then">What follows.</param>
    /// <returns>This command.</returns>
    public Command OnSuccess(Func<Task> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        _onSuccess = then;
        return this;
    }

    /// <summary>Forgets the last run: <see cref="State" /> is <see cref="Idle" /> again.</summary>
    public void Reset() => _runs.Reset();

    /// <summary>
    ///     A command is a handler: <c>.OnClick(Close)</c>. A delegate rather than a <see cref="Callback" />, so a
    ///     <c>null</c> handed to an event never reads as a command.
    /// </summary>
    /// <param name="command">The command to run on the event.</param>
    public static implicit operator Func<Task>(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Run;
    }

    /// <summary>The argument of a command that takes none.</summary>
    internal sealed class None
    {
        internal static readonly None Value = new();

        private None()
        {
        }
    }
}
