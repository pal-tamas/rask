namespace Rask;

/// <summary>shadcn's <c>QuestionnaireItem</c>: one question with its answers. Only the one that is shown can be seen or reached.</summary>
public sealed partial class UiQuestionnaireItem : UiBlock
{
    /// <summary>What its answer is posted under.</summary>
    public string? Name { get; set; }

    /// <summary>Whether it has to be answered. One that hasn't may be skipped.</summary>
    public bool? Required { get; set; }

    /// <summary>Whether several of its answers may be chosen.</summary>
    public bool? Multiple { get; set; }

    /// <summary>Whether it is left out for now, as where an earlier answer makes it pointless.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether its answer was refused by the page: its error is shown, and it can't be left.</summary>
    public bool? Invalid { get; set; }

    /// <summary>Runs when it is answered, skipped, or neither any more.</summary>
    public Callback<Ui.QuestionnaireItemStatus> OnStatusChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private HTMLFieldSetElement Item(HTMLFieldSetElement box)
    {
        var isShown = Disabled != true && QuestionnaireScope.Here.IsShown(Name ?? "");
        return box.Hidden(!isShown).Inert(!isShown).Disabled(Disabled == true).TabIndex(-1).Data(Pairs.Of(
            (QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Item", ("name", Name ?? ""), ("required", Required == true ? true : null), ("multiple", Multiple == true ? true : null),
                ("disabled", Disabled == true ? true : null), ("invalid", Invalid == true ? true : null))),
            Pairs.When(isShown, "active", "")));
    }

    private Component Scoped(Component drawn) => Context.Provide(new QuestionnaireItemScope(Name ?? "", Required == true, Multiple == true, Disabled == true, Invalid == true))[drawn];

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => OnStatusChange.HasValue ? children.Append(Kit.Hears("rask-questionnaire-status", Hear)) : children;

    private ValueTask Hear(string said) => said switch
    {
        "answered" => OnStatusChange.Invoke(Ui.QuestionnaireItemStatus.Answered),
        "skipped" => OnStatusChange.Invoke(Ui.QuestionnaireItemStatus.Skipped),
        "unanswered" => OnStatusChange.Invoke(Ui.QuestionnaireItemStatus.Unanswered),
        _ => ValueTask.CompletedTask,
    };
}
