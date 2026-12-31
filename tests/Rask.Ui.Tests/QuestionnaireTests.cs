using Rask.Core.Live;
using Rask.Testing;

namespace UiTests;

public sealed partial class QuestionnaireTests : ComponentTest
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items =
    [
        new("task", Required: true, Choices: [new("fix"), new("docs", Disabled: true), new("tests")]),
        new("cloud", Disabled: true),
        new("notes"),
    ];

    private string? _now;
    private Ui.QuestionnaireItemStatus? _status;
    private string?[] _posted = [];

    private static Component Asked(string name, bool required = false, bool multiple = false) =>
        Ui.QuestionnaireItem.Name(name).Required(required).Multiple(multiple)[
            Ui.QuestionnaireTitle[name],
            Ui.QuestionnaireChoices[Ui.QuestionnaireChoice.Value("fix")["Fix"], Ui.QuestionnaireChoice.Value("docs").Disabled()["Docs"], Ui.QuestionnaireChoice.Value("tests")["Tests"]],
            Ui.QuestionnaireError
        ];

    private static Component Buttons() => Ui.QuestionnaireActions[Ui.QuestionnairePrevious, Ui.QuestionnaireSkip, Ui.QuestionnaireNext, Ui.QuestionnaireSubmit];

    private static string[] Shown(Rendered page, string selector) => [.. page.FindAll(selector).Where(static node => node.Attribute("hidden") is null).Select(static node => node.TextContent)];

    [Fact]
    public void The_first_drawing_shows_the_first_question_with_its_line_and_its_buttons()
    {
        var page = Render(static () => Ui.Questionnaire.Items(Items)[Ui.QuestionnaireProgress, Asked("task", required: true), Asked("notes"), Buttons()]);

        Assert.Equal("Question 1 of 2", page.Find("[role=\"progressbar\"]").TextContent);
        Assert.Equal(["task"], Shown(page, "fieldset").Select(static words => words[..4]));
        Assert.Equal(["Next"], Shown(page, "button"));
    }

    [Fact]
    public void The_last_question_can_be_sent_and_one_that_is_not_required_can_be_skipped()
    {
        var page = Render(static () => Ui.Questionnaire.Items(Items).DefaultItem("notes")[Asked("task", required: true), Asked("notes"), Buttons()]);

        Assert.Equal(["Previous", "Skip", "Submit"], Shown(page, "button"));
        Assert.Equal("submit", page.Find("[data-slot=\"questionnaire-submit\"]").Attribute("type"));
        Assert.Equal("button", page.Find("[data-slot=\"questionnaire-skip\"]").Attribute("type"));
    }

    [Fact]
    public void Without_the_questions_nothing_is_shown_until_the_browser_knows_them()
    {
        var page = Render(static () => Ui.Questionnaire[Ui.QuestionnaireProgress, Asked("task"), Buttons()]);

        Assert.Empty(Shown(page, "fieldset"));
        Assert.Empty(Shown(page, "button"));
        Assert.Equal("", page.Find("[role=\"progressbar\"]").TextContent);
    }

    [Fact]
    public void The_answers_that_can_be_chosen_have_keys_in_their_order()
    {
        var page = Render(static () => Ui.Questionnaire.Items(Items).Shortcuts(Ui.QuestionnaireShortcutMode.Letters)[Asked("task", required: true)]);

        Assert.Equal(["A", null, "B"], page.FindAll("[data-slot=\"questionnaire-choice\"]").Select(static choice => choice.Attribute("data-shortcut")));
    }

    [Fact]
    public void An_answer_is_the_browsers_own_radio_or_its_checkbox_where_several_can_be_chosen()
    {
        var page = Render(static () => Ui.Questionnaire[Asked("one"), Asked("several", multiple: true)]);

        Assert.Equal(["one radio fix", "several checkbox fix"], page.FindAll("input[value=\"fix\"]").Select(static input => $"{input.Attribute("name")} {input.Attribute("type")} {input.Attribute("value")}"));
        Assert.Equal(2, page.FindAll("input[disabled]").Count);
    }

    [Fact]
    public void Each_part_says_shadcns_component_and_its_props()
    {
        var page = Render(static () => Ui.Questionnaire.DefaultItem("task")[
            Ui.QuestionnaireItem.Name("task").Required()[
                Ui.QuestionnaireChoice.Value("a").DefaultChecked()["A"], Ui.QuestionnaireChoice.Value("b").Checked(false)["B"], Ui.QuestionnaireInput.DefaultValue("mine")]]);

        Assert.Equal(
            [
                """Root {"defaultItem":"task"}""", """Item {"name":"task","required":true}""",
                """Choice {"value":"a","defaultChecked":true}""", "ChoiceInput", "ChoiceLabel", "ChoiceShortcut",
                """Choice {"value":"b","held":true}""", "ChoiceInput", "ChoiceLabel", "ChoiceShortcut",
                """Input {"defaultValue":"mine"}""",
            ],
            page.FindAll("[data-rask-questionnaire]").Select(static part => part.Attribute("data-rask-questionnaire")));
    }

    [Fact]
    public void A_cards_title_written_in_it_is_the_title_and_words_are_in_a_legend()
    {
        var page = Render(static () => Ui.QuestionnaireItem[Ui.QuestionnaireTitle[Ui.CardTitle["One"]], Ui.QuestionnaireTitle["Two"]]);

        Assert.Equal(["div One", "legend Two"], page.FindAll("[data-slot=\"questionnaire-title\"]").Select(static title => $"{title.Tag} {title.TextContent}"));
    }

    [Fact]
    public void An_error_without_words_says_whether_the_question_may_be_skipped()
    {
        var page = Render(static () => Ui.Questionnaire[Asked("task", required: true), Asked("notes"), Ui.QuestionnaireItem.Invalid()[Ui.QuestionnaireError["No."]]]);

        Assert.Equal(["Choose an answer to continue.", "Choose an answer or skip this question.", "No."], page.FindAll("[data-slot=\"questionnaire-error\"]").Select(static error => error.TextContent));
        Assert.Equal(["No."], Shown(page, "[data-slot=\"questionnaire-error\"]"));
    }

    [Fact]
    public async Task The_page_hears_which_question_is_shown_and_what_became_of_one()
    {
        var page = Render(() => Ui.Questionnaire.OnItemChange(item => _now = item)[Ui.QuestionnaireItem.Name("task").OnStatusChange(status => _status = status)]);

        await page.On("[data-rask-questionnaire-now]").Change("notes");
        await page.On("[data-rask-questionnaire-status]").Change("skipped");
        await page.On("[data-rask-questionnaire-status]").Change("nothing a browser says");

        Assert.Equal(("notes", Ui.QuestionnaireItemStatus.Skipped), (_now, _status));
    }

    [Fact]
    public async Task A_template_draws_the_line_again_as_the_browser_goes_on()
    {
        var page = Render(static () => Ui.Questionnaire.Items(Items)[Ui.QuestionnaireProgress.Template(static state => $"{state.Current} / {state.Total}")]);
        var before = page.Find("[role=\"progressbar\"]").TextContent;

        await page.On("[data-rask-questionnaire-state]").Change("""{"current":2,"first":false,"last":true,"total":2}""");
        await page.On("[data-rask-questionnaire-state]").Change("no JSON");

        Assert.Equal(("1 / 2", "2 / 2"), (before, page.Find("[role=\"progressbar\"]").TextContent));
    }

    [Fact]
    public async Task The_answers_are_handed_over_as_they_were_posted()
    {
        var page = Render(() => Ui.Questionnaire.OnSubmit(answers => _posted = [answers.Get("task"), .. answers.GetAll("signals"), answers.GetValueOrDefault("notes", "None")]));

        await page.On("form").Submit("""{"form":{"task":"fix","signals":["risks","progress"]}}""");

        Assert.Equal(["fix", "risks", "progress", "None"], _posted);
    }
}
