using Rask.Core.Live;

namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Questionnaire</c>: a form that shows one question at a time. It is sent once every question is answered or skipped.</para>
///     <para>
///         <c>.OnSubmit(answers =&gt; …)</c> is given what was posted: <c>answers.Get("direction")</c> is the answer of the question of that <c>Name</c>,
///         <c>answers.GetAll("signals")</c> the answers of one that takes several.
///     </para>
///     <para>
///         The browser goes from one question to the next by itself. <c>.OnItemChange</c> tells the page which one is shown, and with <c>.Item</c> the page
///         says it.
///     </para>
/// </remarks>
public sealed partial class UiQuestionnaire : UiBlock
{
    /// <summary>The questions in their order. The first page is then drawn whole, with its progress, buttons and keys; without them the browser draws those once it is there.</summary>
    public IReadOnlyList<Ui.QuestionnaireItemDefinition>? Items { get; set; }

    /// <summary>The question shown first, by its <c>Name</c>. The first one when unset.</summary>
    public string? DefaultItem { get; set; }

    /// <summary>The question shown, kept by the page: with <c>OnItemChange</c>.</summary>
    public string? Item { get; set; }

    /// <summary>The keys that choose an answer. None when unset.</summary>
    public Ui.QuestionnaireShortcutMode? Shortcuts { get; set; }

    /// <summary>Whether the browser's own rules of a field, an e-mail address for example, are left out. They are unless this is <c>false</c>.</summary>
    public bool? NoValidate { get; set; }

    /// <summary>Runs with the name of the question shown, once it is another one.</summary>
    public Callback<string> OnItemChange { get; set; }

    /// <summary>Runs with the answers, once every question has one or was skipped.</summary>
    public Callback<FormData> OnSubmit { get; set; }

    /// <summary>Runs when the answers are put back to what they were at first, by a button of the type <c>Reset</c>.</summary>
    public Callback OnReset { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private string? First() => Item ?? (Items ?? []).Where(static item => !item.Disabled).Select(static item => item.Name).ToList() switch
    {
        var asked when DefaultItem is not null && (Items is null || asked.Contains(DefaultItem)) => DefaultItem,
        [var first, ..] => first,
        _ => null,
    };

    private System.Text.Json.Nodes.JsonArray? Told => Items is null ? null : new System.Text.Json.Nodes.JsonArray(Items.Select(static item => (System.Text.Json.Nodes.JsonNode?)new System.Text.Json.Nodes.JsonObject
    {
        ["name"] = item.Name,
        ["required"] = item.Required,
        ["disabled"] = item.Disabled,
        ["choices"] = new System.Text.Json.Nodes.JsonArray([.. item.Choices.Select(static choice => new System.Text.Json.Nodes.JsonObject { ["value"] = choice.Value, ["disabled"] = choice.Disabled })]),
    }).ToArray());

    private HTMLFormElement<NoModel> Root()
    {
        var keys = QuestionnaireScope.Word(Shortcuts);
        var form = Markup.Form.Model(NoModel.Value).OnAnySubmit(OnSubmit).NoValidate(NoValidate != false).Data(Pairs.Of(
            (QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Root", ("defaultItem", DefaultItem), ("item", Item), ("shortcuts", keys), ("noValidate", NoValidate == false ? false : null), ("items", Told))),
            Pairs.When(keys is not null, "shortcuts", keys)));
        return OnReset.HasValue ? form.OnReset(async () => await OnReset.Invoke()) : form;
    }

    private Component Scoped(Component drawn) => Context.Provide(new QuestionnaireScope(Items, First(), Shortcuts))[drawn];

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) =>
        OnItemChange.HasValue ? children.Append(Kit.Hears("rask-questionnaire-now", said => OnItemChange.Invoke(said))) : children;

    // A form of Rask's is over an object; these answers are read as they were posted.
    internal sealed class NoModel
    {
        internal static readonly NoModel Value = new();
    }
}
