using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Messaging;
using Rask.Server.Tests.Infrastructure;
using static Rask.Markup;

namespace Rask.Server.Tests.Forms;

/// <summary>Which forms a browser may send alone, and what a handler can do when nobody is behind it.</summary>
public sealed class PostedFormShapesTests : IDisposable
{
    private readonly Drawing _drawing = new();
    private readonly Model _model = new();
    private readonly RaskTestHost _host;

    public PostedFormShapesTests() => _host = RaskTestHost.Create<DrawnApp>(configureServices: services =>
    {
        services.AddSingleton(_drawing);
        services.AddAuthentication("TestCookie").AddCookie("TestCookie", static o => o.Cookie.Name = "TestCookie");
    });

    public void Dispose() => _host.Dispose();

    private Component Plain(string id, params Component?[] more) => Form.Model(_model).OnSubmit(Ran).Id(id)[[Input.Bind(() => _model.Name), .. more, Button.Type(ButtonType.Submit)["Save"]]];

    private void Ran(Model model) => _drawing.Ran++;

    private async Task<ServedForm> OfAsync(Func<Component?> draw, string id = "it")
    {
        _drawing.Draw = draw;
        return (await ServedPage.OpenAsync(_host, "/"))[id];
    }

    // --- Which carry a stamp -------------------------------------------------------------------------------------------------------

    public static TheoryData<string, bool> Shapes => new()
    {
        { "plain", true },
        { "in a part of the page", true },
        { "with a file", false },
        { "whose button asks first", false },
        { "whose button does something first", false },
        { "with another button that does something", true },
        { "with a file nobody may choose", false },
        { "in a row of a list", false },
        { "in a row of a table", false },
        { "with markup of the app's that holds a field", false },
        { "with markup of the app's that is a picture", true },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task A_form_carries_a_stamp_when_the_browser_alone_does_all_of_it(string shape, bool carries)
    {
        var form = await OfAsync(() => shape switch
        {
            "in a part of the page" => Section[H2["Names"], Plain("it")],
            "with a file" => Plain("it", Input.Value<string>(null).Type(InputType.File).Name("file")),
            "with a file nobody may choose" => Plain("it", Input.Value<string>(null).Type(InputType.File).Name("file").Disabled(true)),
            "whose button asks first" => Form.Model(_model).OnSubmit(Ran).Id("it")[Button.Type(ButtonType.Submit).Confirm("Sure?")["Save"]],
            "whose button does something first" => Form.Model(_model).OnSubmit(Ran).Id("it")[Button.Type(ButtonType.Submit).OnClick(() => _model.Name = "x")["Save"]],
            "with another button that does something" => Plain("it", Button.Type(ButtonType.Button).OnClick(() => _model.Name = "x")["More"]),
            "in a row of a list" => Ul[Li[Plain("it")]],
            "in a row of a table" => Table[Tbody[Tr[Td[Plain("it")]]]],
            "with markup of the app's that holds a field" => Plain("it", Raw.Value("<input name=\"own\">")),
            "with markup of the app's that is a picture" => Plain("it", Raw.Value("<svg><title>A lamp</title></svg>")),
            _ => Plain("it"),
        });

        Assert.Equal(carries, form.Stamp is not null);
    }

    [Fact]
    public async Task Two_forms_that_look_the_same_carry_none()
    {
        _drawing.Draw = () => Div[Form.Model(_model).OnSubmit(Ran)[Input.Bind(() => _model.Name)], Form.Model(_model).OnSubmit(Ran)[Input.Bind(() => _model.Name)]];

        Assert.DoesNotContain("name=\"__rask\"", (await ServedPage.OpenAsync(_host, "/")).Html, StringComparison.Ordinal);
    }

    // What one form stands in is none of the next one's: a row that has ended holds nothing behind it.
    [Fact]
    public async Task A_form_behind_a_list_with_a_form_in_it_is_judged_by_where_it_stands_itself()
    {
        _drawing.Draw = () => Div[
            Section[Ul[Li[Form.Model(_model).OnSubmit(Ran).Id("row")[Button.Type(ButtonType.Submit)["Delete"]]]]],
            Section[H2["Names"], Fieldset.Disabled(true)[P["closed"]], Plain("it")],
            Section[Plain("last")]];
        var page = await ServedPage.OpenAsync(_host, "/");

        Assert.Equal((true, false, false), (page["row"].Stamp is null, page["it"].Stamp is null, page["last"].Stamp is null));
        using var answer = await ServedPage.SendAsync(_host, "/", page["last"]);
        Assert.Equal((HttpStatusCode.SeeOther, 1), (answer.StatusCode, _drawing.Ran));
    }

    // A list without keys that held one item, and now holds another: the handler there is over what the page has now.
    [Fact]
    public async Task The_form_of_an_item_is_not_taken_for_the_one_that_stands_in_its_place()
    {
        string[] items = ["Lamp"];
        List<string> deleted = [];
        var form = await OfAsync(() =>
        {
            var item = items[0];
            return Div[Div[Strong[item], Form.Model(_model).OnSubmit(_ => deleted.Add(item)).Id("it")[Button.Type(ButtonType.Submit)["Delete"]]]];
        });
        Assert.NotNull(form.Stamp);

        items = ["Chair"];
        using var answer = await ServedPage.SendAsync(_host, "/", form);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Empty(deleted);
    }

    [Fact]
    public async Task What_moves_by_itself_around_a_form_does_not_stop_it()
    {
        var at = 0;
        var form = await OfAsync(() => Div[Time[$"12:0{++at}"], Ul[Enumerable.Range(0, at).Select(static n => (Component)Li.Key(n)[$"order {n}"])], P.Role("status")[$"{at} here"], Plain("it")]);

        using var answer = await ServedPage.SendAsync(_host, "/", form);

        Assert.Equal((HttpStatusCode.SeeOther, 1), (answer.StatusCode, _drawing.Ran));
    }

    // --- What a handler does with nobody behind it ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_sign_in_is_written_into_the_answer()
    {
        var form = await OfAsync(() => Form.Model(_model).OnSubmit(static _ => Current.Service<IAuthSignIn>().SignIn(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "ada")], "TestCookie")), "/home", "TestCookie")).Id("it")[Button.Type(ButtonType.Submit)["Sign in"]]);

        using var answer = await ServedPage.SendAsync(_host, "/", form);

        Assert.Equal((HttpStatusCode.SeeOther, "/home"), (answer.StatusCode, answer.Headers.Location?.OriginalString));
        Assert.Contains(answer.Headers.GetValues("Set-Cookie"), static cookie => cookie.StartsWith("TestCookie=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_handler_that_asks_the_browser_is_called_off_and_the_form_is_not_taken()
    {
        var saved = false;
        var form = await OfAsync(() => Form.Model(_model).OnSubmit(async _ =>
        {
            await Current.Service<IJSRuntime>().InvokeAsync<string>("prompt", "How many?");
            saved = true;
        }).Id("it")[Button.Type(ButtonType.Submit)["Save"]]);

        using var answer = await ServedPage.SendAsync(_host, "/", form).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, false), (answer.StatusCode, saved));
        Assert.Contains("role=\"alert\"", (await ServedPage.ReadAsync(answer)).Html, StringComparison.Ordinal); // never without a word
    }

    [Fact]
    public async Task A_file_the_handler_makes_is_where_the_answer_leads()
    {
        var form = await OfAsync(() => Form.Model(_model).OnSubmit(static _ => Download.File("orders.csv", "a,b"u8.ToArray())).Id("it")[Button.Type(ButtonType.Submit)["Export"]]);

        using var answer = await ServedPage.SendAsync(_host, "/", form);
        using var file = await _host.Http.GetAsync(answer.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal("a,b", await file.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task What_a_refusing_handler_says_in_a_toast_is_on_the_page()
    {
        var form = await OfAsync(() => Form.Model(_model).OnSubmit(static _ => throw new InvalidOperationException("away")).Id("it")[Button.Type(ButtonType.Submit)["Save"]]);

        using var answer = await ServedPage.SendAsync(_host, "/", form);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
        Assert.Contains("role=\"alert\"", (await ServedPage.ReadAsync(answer)).Html, StringComparison.Ordinal);
    }

    // Called off by the handler itself: a live page says nothing, for its reader just answered a question. Here nobody was asked.
    [Fact]
    public async Task A_form_that_is_not_taken_is_never_without_a_word()
    {
        var form = await OfAsync(() => Form.Model(_model).OnSubmit(static _ => throw new OperationCanceledException()).Id("it")[Button.Type(ButtonType.Submit)["Save"]]);

        using var answer = await ServedPage.SendAsync(_host, "/", form);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
        Assert.Contains("That did not work. Please try again.", (await ServedPage.ReadAsync(answer)).Html, StringComparison.Ordinal);
    }

    private sealed class Model
    {
        public string Name { get; set; } = "Lamp";
    }
}
