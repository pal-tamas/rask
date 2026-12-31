using System.Text.Json.Nodes;

namespace Rask;

/// <summary>
///     What the parts of a questionnaire say to the browser, where shadcn's own components run (rask-hooks/questionnaire.ts): which of them an element is, and
///     its props by their own names. What is not said is not there.
/// </summary>
internal static class QuestionnairePrimitive
{
    internal const string Mark = "rask-questionnaire";

    internal static string Said(string part, params ReadOnlySpan<(string Name, JsonNode? Value)> props)
    {
        var said = new JsonObject();
        foreach (var (name, value) in props)
        {
            if (value is not null)
            {
                said[name] = value;
            }
        }

        return said.Count == 0 ? part : part + " " + said.ToJsonString();
    }

    internal static HTMLDivElement Choices(HTMLDivElement box)
    {
        var keys = QuestionnaireScope.Word(QuestionnaireScope.Here.Shortcuts);
        return box.Data(Pairs.Of((Mark, "Choices"), Pairs.When(keys is not null, "shortcuts", keys)));
    }

    internal static HTMLSpanElement ChoiceLabel(HTMLSpanElement words) => words.Data(Mark, "ChoiceLabel");

    /// <summary>The element a title or a description is: a part of the kit written in it alone, a card's title for example, or its own around the words.</summary>
    internal static Element Worded(IEnumerable<Component?>? children, Element written, Element own) =>
        written is UiPart and not UiDrawing ? written : (Element)own[children ?? []];

    /// <summary>A button that is there while there is something that way. What the browser changes of it is drawn as it is at first.</summary>
    internal static (string Name, string? Value)[] Button(string part, bool isShown, UiButtonBase button)
    {
        (string, string?)[] said =
        [
            ("data-" + Mark, Said(part, ("disabled", button.Disabled == true ? true : null), ("type", button.Type switch { Ui.ButtonType.Submit => "submit", Ui.ButtonType.Reset => "reset", Ui.ButtonType.Button => "button", _ => null }), ("children", true))),
        ];
        return isShown ? [.. said, ("data-visible", "")] : [.. said, ("data-hidden", ""), ("hidden", null), ("inert", null), ("aria-hidden", "true"), ("tabindex", "-1")];
    }
}
