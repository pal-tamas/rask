using System.Text.Json;
using System.Text.RegularExpressions;

#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     The press a <c>.Confirm(…)</c> yes makes again, over a page drawn while the question was open: it runs the handler the
///     question was asked about, over the row as it was then, or nothing — and then the reader is told, once.
/// </summary>
/// <remarks>What the browser sends, and when, is <c>ConfirmClientTests</c> and <c>ConfirmOnAChangingListTests</c>.</remarks>
public partial class AskedPressTests
{
    private const string Changed = "This changed meanwhile.";

    private sealed record Person(string Name, int Version);

    // Three lists of the same people: what tells one row from the next is a key, or nothing but the row.
    public enum Rows
    {
        Keyed,
        Plain,
        Asynchronous,
        Twice,
    }

    [Theory]
    [InlineData(Rows.Keyed)]
    [InlineData(Rows.Plain)]
    [InlineData(Rows.Asynchronous)]
    public async Task A_yes_deletes_the_row_when_the_page_was_drawn_again_with_the_same_rows(Rows rows)
    {
        using var toasts = Toast.Fake();
        var list = new List(rows);
        list.Ask("Ada");

        list.Read(new("Ada", 1), new("Grace", 1));
        var ran = await list.Yes("Ada");

        Assert.True(ran);
        Assert.Equal(["Ada@1"], list.Deleted);
        toasts.Shown(Changed).Never();
    }

    [Theory]
    [InlineData(Rows.Keyed)]
    [InlineData(Rows.Plain)]
    [InlineData(Rows.Asynchronous)]
    public async Task A_yes_over_a_row_that_left_runs_no_other_rows_delete_and_says_so_once(Rows rows)
    {
        using var toasts = Toast.Fake();
        var list = new List(rows);
        list.Ask("Ada");

        list.Read(new Person("Grace", 1));
        var ran = await list.Yes("Grace");

        Assert.False(ran);
        Assert.Empty(list.Deleted);
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task A_yes_over_a_keyed_row_read_again_since_acts_on_the_row_as_it_was_asked_about()
    {
        var list = new List(Rows.Keyed);
        list.Ask("Ada");

        list.Read(new("Ada", 2), new("Grace", 1));
        list.Read(new("Ada", 3), new("Grace", 1));
        await list.Yes("Ada");

        Assert.Equal(["Ada@1"], list.Deleted);
    }

    // The same people twice on one page: one key names a row in each list.
    [Fact]
    public async Task A_yes_over_a_row_drawn_in_two_lists_acts_on_the_row_as_it_was_asked_about()
    {
        var list = new List(Rows.Twice);
        list.Ask("Ada");

        list.Read(new("Ada", 2), new("Grace", 1));
        await list.Yes("Ada");

        Assert.Equal(["Ada@1"], list.Deleted);
    }

    [Fact]
    public async Task A_yes_to_a_question_the_host_does_not_know_runs_nothing_and_says_so()
    {
        using var toasts = Toast.Fake();
        var list = new List(Rows.Keyed);
        list.Ask("Ada");

        var ran = await list.Yes("Ada", question: 2);

        Assert.False(ran);
        Assert.Empty(list.Deleted);
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public void Asking_runs_nothing_and_says_nothing()
    {
        using var toasts = Toast.Fake();
        var list = new List(Rows.Keyed);

        var heard = list.Ask("Ada");

        Assert.False(heard);
        Assert.Empty(list.Deleted);
        toasts.Shown(Changed).Never();
    }

    // The page a browser holds, its rows, and the presses and questions it sends about them.
    private sealed class List
    {
        private readonly StubComponent _page;
        private Person[] _people = [new("Ada", 1), new("Grace", 1)];
        private string _html = "";
        private int _version;

        internal List(Rows rows)
        {
            _page = new StubComponent(() => Div[Drawn(rows), rows == Rows.Twice ? Drawn(rows) : null]);
            Draw();
        }

        internal List<string> Deleted { get; } = [];

        private Component Drawn(Rows rows) =>
            Ul[_people.Select(person => rows switch
            {
                Rows.Keyed or Rows.Twice => Li.Key(person.Name)[Button.Class(person.Name).OnClick(() => Delete(person))["Delete"]],
                Rows.Plain => Li[Button.Class(person.Name).OnClick(() => Delete(person))["Delete"]],
                _ => Li[Button.Class(person.Name).OnClick(async () =>
                {
                    await Task.Yield();
                    Delete(person);
                })["Delete"]],
            })];

        internal void Read(params Person[] people)
        {
            _people = people;
            Draw();
        }

        // The question is about the page it was asked on, and is sent as that page stands.
        internal bool Ask(string name) => Send(name, "\"type\":\"asks\",\"asks\":1").GetAwaiter().GetResult();

        internal Task<bool> Yes(string name, int question = 1) => Send(name, $"\"type\":\"click\",\"asked\":{question}");

        private void Delete(Person person) => Deleted.Add($"{person.Name}@{person.Version}");

        private void Draw()
        {
            _html = _page.RenderAsLiveRoot();
            _version = _page.HandlerVersionToSend(whole: true)!.Value;
            _page.HandlersSent();
        }

        private async Task<bool> Send(string name, string what)
        {
            var id = Regex.Match(
                _html, $"<button class=\"{name}\" data-rask-on-click=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;
            using var payload = JsonDocument.Parse($"{{{what},\"v\":{_version}}}");
            return await _page.TryInvokeHandlerAsync(id, payload.RootElement);
        }
    }
}
