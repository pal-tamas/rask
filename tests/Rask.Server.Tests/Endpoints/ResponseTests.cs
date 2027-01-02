using Microsoft.AspNetCore.Http;

namespace Rask.Server.Tests.Endpoints;

/// <summary><c>Response.SeeOther(url)</c>: after a POST, the browser GETs the next page — 303 and its Location.</summary>
public sealed class ResponseTests
{
    [Fact]
    public async Task See_other_answers_303_with_where_to_go()
    {
        var http = new DefaultHttpContext();

        await Response.SeeOther("/orders/7").ExecuteAsync(http);

        Assert.Equal(StatusCodes.Status303SeeOther, http.Response.StatusCode);
        Assert.Equal("/orders/7", http.Response.Headers.Location.ToString());
    }

    [Fact]
    public void See_other_needs_somewhere_to_go()
    {
        Assert.Throws<ArgumentException>(() => Response.SeeOther(""));
    }
}
