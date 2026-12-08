using System.Net;
using System.Text;

namespace Rask.Api.Client.Tests;

/// <summary>What a refused call throws: the same refusal the server's work threw, its sentence and fields intact.</summary>
public sealed class ApiCallRefusalTests
{
    [Fact]
    public async Task A_401_with_a_sentence_is_thrown_as_a_Forbidden_that_says_nobody_was_signed_in()
    {
        var error = await Refused(HttpStatusCode.Unauthorized, """{"detail":"Sign in first."}""");

        var refusal = Assert.IsAssignableFrom<Forbidden>(error);
        Assert.NotEmpty(refusal.Sentence);
    }

    [Fact]
    public async Task A_403_with_a_sentence_and_fields_is_thrown_as_a_Forbidden_that_names_them()
    {
        var error = await Refused(HttpStatusCode.Forbidden, """{"detail":"Not yours.","errors":{"Owner":["Not yours."]}}""");

        var refusal = Assert.IsAssignableFrom<Forbidden>(error);
        Assert.Equal("Not yours.", refusal.Sentence);
        Assert.Equal(["Owner"], refusal.Failures.Single().Fields);
    }

    [Fact]
    public async Task A_404_with_a_sentence_is_thrown_as_a_NotFound()
    {
        var error = await Refused(HttpStatusCode.NotFound, """{"detail":"No such post."}""");

        Assert.Equal("No such post.", Assert.IsAssignableFrom<NotFound>(error).Sentence);
    }

    [Fact]
    public async Task A_409_names_every_message_of_every_field_and_a_field_less_message_names_no_field()
    {
        var error = await Refused(
            HttpStatusCode.Conflict,
            """{"detail":"Taken.","errors":{"Code":["Taken.","Reserved."],"":["Whole form."]}}""");

        var refusal = Assert.IsAssignableFrom<Conflict>(error);
        Assert.Equal("Taken.", refusal.Sentence);
        Assert.Equal(3, refusal.Failures.Count);
        Assert.Equal(["Code"], refusal.Failures[0].Fields);
        Assert.Empty(refusal.Failures[2].Fields);
    }

    [Fact]
    public async Task A_409_that_names_no_fields_still_carries_its_sentence()
    {
        var error = await Refused(HttpStatusCode.Conflict, """{"detail":"Taken."}""");

        Assert.Equal("Taken.", Assert.IsAssignableFrom<Conflict>(error).Sentence);
    }

    [Fact]
    public async Task A_422_with_fields_is_thrown_as_UnprocessableContent_naming_them()
    {
        var error = await Refused(HttpStatusCode.UnprocessableEntity, """{"detail":"Bad.","errors":{"Name":["Required."]}}""");

        var refusal = Assert.IsAssignableFrom<UnprocessableContent>(error);
        Assert.Equal("Required.", refusal.Failures.Single().Message);
    }

    [Fact]
    public async Task A_422_with_only_a_sentence_is_thrown_as_UnprocessableContent_saying_it()
    {
        var error = await Refused(HttpStatusCode.UnprocessableEntity, """{"detail":"Bad."}""");

        Assert.Equal("Bad.", Assert.IsAssignableFrom<UnprocessableContent>(error).Sentence);
    }

    [Fact]
    public async Task A_refusal_without_a_sentence_stays_an_ApiException_with_its_status()
    {
        var error = await Refused(HttpStatusCode.Conflict, """{"title":"Conflict"}""");

        Assert.Equal(409, Assert.IsType<ApiException>(error).StatusCode);
    }

    [Fact]
    public async Task A_status_that_is_no_refusal_stays_an_ApiException_even_with_a_sentence()
    {
        var error = await Refused(HttpStatusCode.BadRequest, """{"detail":"Nope."}""");

        var api = Assert.IsType<ApiException>(error);
        Assert.Equal(400, api.StatusCode);
        Assert.Contains("Nope.", api.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_QUERY_method_is_named_QUERY_and_the_address_limit_is_a_plain_number()
    {
        Assert.Equal("QUERY", ApiCall.Query.Method);
        Assert.InRange(ApiCall.MaxAddress, 1, 8000);
    }

    private static async Task<Exception> Refused(HttpStatusCode status, string problem)
    {
        using var http = new HttpClient(new Answering(status, problem)) { BaseAddress = new Uri("https://api.example.com/") };

        return await Assert.ThrowsAnyAsync<Exception>(() => ApiCall.Send(
            http, new ApiClientOptions(), HttpMethod.Post, "posts", body: null, TestContext.Current.CancellationToken));
    }

    private sealed class Answering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/problem+json"),
            });
    }
}
