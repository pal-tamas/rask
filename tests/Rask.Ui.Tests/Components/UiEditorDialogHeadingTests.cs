using Rask.Core;
using Rask.Core.Routing;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>A list whose editor's form names its record itself, once it has read it: the shape of both apps' editors.</summary>
[Route("/ui-editor-dialog-heading/drivers")]
public sealed partial class EditorDialogHeadingPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.EditorDialog.In("edit")[
                EditorDialogHeadingEditor.Name("Ada")
            ]
        ];
}

/// <summary>The form's own component, which draws the heading inside the dialog it is in.</summary>
public sealed partial class EditorDialogHeadingEditor : Component
{
    /// <summary>The record's name, as it was saved.</summary>
    public required string Name { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => [Ui.EditorDialogHeading[Name + " módosítása"], P.Id("form")["form"]];
}

/// <summary>An editor dialog titled by its own <c>.Heading(…)</c>.</summary>
[Route("/ui-editor-dialog-heading/titled")]
public sealed partial class EditorDialogTitledPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Main[Ui.EditorDialog.In("edit").Heading("Edit driver")[P["form"]]];
}

/// <summary><c>Ui.EditorDialogHeading[text]</c>: the editor dialog's heading, drawn once, naming the dialog it is in.</summary>
public sealed partial class UiEditorDialogHeadingTests
{
    [Fact]
    public void Outside_an_editor_dialog_it_is_the_dialogs_large_second_level_heading_with_no_id()
    {
        var heading = Ui.EditorDialogHeading["Edit driver"];

        var html = heading.ToHtml();

        Assert.Equal(Ui.Heading.Level(2).Lg.Class("mb-6 pe-8")["Edit driver"].ToHtml(), html);
        Assert.DoesNotContain(" id=", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void No_text_draws_nothing(string? text)
    {
        var heading = Ui.EditorDialogHeading[text];

        var html = heading.ToHtml();

        Assert.Equal("", html);
    }

    [Fact]
    public void Its_classes_join_its_own()
    {
        var heading = Ui.EditorDialogHeading.Class("text-red-600")["Edit driver"];

        var html = heading.ToHtml();

        Assert.Contains("mb-6 pe-8 text-red-600", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Drawn_by_the_form_inside_an_editor_dialog_it_names_the_dialog()
    {
        var page = Page.Visit("/ui-editor-dialog-heading/drivers?edit=7");

        var heading = page.Find("dialog h2");

        Assert.Equal("ui-editor-dialog-edit-heading", heading.Attribute("id"));
        Assert.Equal("Ada módosítása", page.TextOf("dialog h2"));
        Assert.Equal("ui-editor-dialog-edit-heading", page.Find("dialog").Attribute("aria-labelledby"));
    }

    [Fact]
    public void The_dialogs_own_heading_is_the_same_heading_and_names_it_too()
    {
        var page = Page.Visit("/ui-editor-dialog-heading/titled?edit=new");

        var heading = page.Find("dialog h2");

        Assert.Equal("ui-editor-dialog-edit-heading", heading.Attribute("id"));
        Assert.Contains("mb-6 pe-8", heading.Attribute("class") ?? "", StringComparison.Ordinal);
        Assert.Equal("ui-editor-dialog-edit-heading", page.Find("dialog").Attribute("aria-labelledby"));
        Assert.Single(page.FindAll("dialog h2"));
    }
}
