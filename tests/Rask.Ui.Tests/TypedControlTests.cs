using System.Reflection;
using Rask.Testing;

namespace UiTests;

/// <summary>What is typed into takes what the browser's own takes of the typing: over a member, bound to nothing, and written plainly inside a field.</summary>
public sealed partial class TypedControlTests : ComponentTest
{
    private static readonly Everything _all = new();

    public static TheoryData<string> Controls => [.. Every.Keys];

    private static Dictionary<string, Func<Component>> Every { get; } = new(StringComparer.Ordinal)
    {
        ["Input"] = static () => Ui.Input.Bind(() => _all.Name).Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9),
        ["Input bound to nothing"] = static () => Ui.Input.Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9),
        ["Input in its field"] = static () => Ui.Field.Bind(() => _all.Name)[Ui.Input.Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9)],
        ["InputGroupInput"] = static () => Ui.InputGroup[Ui.InputGroupInput.Bind(() => _all.Name).Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9)],
        ["SidebarInput"] = static () => Ui.SidebarInput.Bind(() => _all.Name).Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9),
        ["Textarea"] = static () => Ui.Textarea.Bind(() => _all.Notes).Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9),
        ["Textarea bound to nothing"] = static () => Ui.Textarea.Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9),
        ["Textarea in its field"] = static () => Ui.Field.Bind(() => _all.Notes)[Ui.Textarea.Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9)],
        ["InputGroupTextarea"] = static () => Ui.InputGroup[Ui.InputGroupTextarea.Bind(() => _all.Notes).Autocapitalize(Autocapitalize.None).Autocorrect(false).Spellcheck(false).InputMode(InputMode.Email).EnterKeyHint(EnterKeyHint.Go).Autocomplete("username").MinLength(2).MaxLength(9)],
    };

    [Theory]
    [MemberData(nameof(Controls))]
    public void It_says_of_the_typing_what_the_page_says(string control)
    {
        var typed = Render(Every[control]).Find("[autocapitalize]");

        (string Name, string Value)[] said =
        [
            ("autocapitalize", "none"), ("autocorrect", "off"), ("spellcheck", "false"), ("inputmode", "email"), ("enterkeyhint", "go"),
            ("autocomplete", "username"), ("minlength", "2"), ("maxlength", "9"),
        ];
        Assert.All(said, attribute => Assert.Equal(attribute.Value, typed.Attribute(attribute.Name)));
    }

    // A text shown to be read and copied: shadcn's <Input value={key} readOnly />.
    [Fact]
    public void An_input_shows_a_value_of_the_pages_own()
    {
        var page = Render(static () => Div[Ui.Input.Value("a-key").ReadOnly().Id("key"), Ui.Textarea.Value("two lines").ReadOnly().Id("note")]);

        Assert.Equal("a-key", page.Find("#key").Attribute("value"));
        Assert.True(page.Find("#key").Attributes.ContainsKey("readonly"));
        Assert.Equal("two lines", page.TextOf("#note"));
    }

    [Fact]
    public void An_input_of_a_number_takes_its_ends_and_its_step()
    {
        var input = Render(static () => Ui.Input.Type(InputType.Number).Min("1").Max("9").Step("0.5").List("sizes")).Find("input");

        Assert.Equal(("1", "9", "0.5", "sizes"), (input.Attribute("min"), input.Attribute("max"), input.Attribute("step"), input.Attribute("list")));
    }

    [Fact]
    public async Task A_key_pressed_in_it_is_heard_over_a_member_and_plainly()
    {
        List<string> heard = [];
        var page = Render(() => Div[
            Ui.Input.Bind(() => _all.Name).Id("bound").OnKeyDown(e => heard.Add("bound " + e.Key)),
            Ui.Input.Id("plain").OnKeyDown(e => heard.Add("plain " + e.Key)),
            Ui.Field.Bind(() => _all.Notes)[Ui.Textarea.Id("field").OnKeyDown(e => heard.Add("field " + e.Key))]
        ]);

        await page.On("#bound").Raise("keydown", """{"key":"Enter"}""");
        await page.On("#plain").Raise("keydown", """{"key":"Enter"}""");
        await page.On("#field").Raise("keydown", """{"key":"Enter"}""");

        Assert.Equal(["bound Enter", "plain Enter", "field Enter"], heard);
    }

    // An app may write the handler first: it is the same step wherever it stands in the chain.
    [Fact]
    public async Task A_handler_is_the_first_step_as_well()
    {
        List<string> heard = [];
        var files = new TestFileBackend();
        files.Add("a.csv", "1");
        var page = Rendered.Render(() => Div[
            Ui.Input.OnKeyDown(e => heard.Add(e.Key!)).Id("key"),
            Ui.Input.OnFiles(async files => { await Task.Yield(); heard.Add(files[0].Name); }).Id("file"),
            Ui.Checkbox.OnCheckedChange(on => heard.Add(on ? "on" : "off")).Id("box")
        ], TestServiceProvider.With<IBrowserFileBackend>(files));

        await page.On("#key").Raise("keydown", """{"key":"Enter"}""");
        await page.On("#file").Files(files);
        await page.On("#box").Change("true");

        Assert.Equal(["Enter", "a.csv", "on"], heard);
    }

    // The next step Core's elements get for the typing, or a control that forgets to pass one on, is met here and not by an app.
    [Theory]
    [InlineData(typeof(UiTextInput), typeof(UiBoundTextInput<>))]
    [InlineData(typeof(UiTextBox), typeof(UiBoundTextBox<>))]
    public void What_is_bound_to_nothing_and_what_is_bound_take_the_same_steps(Type plain, Type bound)
    {
        // A bound one has its name and its duty from the member.
        string[] theMembers = ["Name", "Required"];

        var missing = Steps(plain).Except(Steps(bound), StringComparer.Ordinal).Except(theMembers, StringComparer.Ordinal);

        Assert.Empty(missing);
    }

    private static IEnumerable<string> Steps(Type control) =>
        control.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(static p => p.SetMethod?.IsPublic == true && p.DeclaringType!.Namespace == nameof(Rask)).Select(static p => p.Name);
}
