using System.Security.Claims;
using Rask.Server.Authentication;

namespace Rask.Server.Tests.Authentication;

/// <summary>Who a reader is to what was issued to them, when the sign-in says no id and no name.</summary>
public sealed class ReaderBindingTests
{
    private static readonly Claim Email = new("email", "ada@example.test", null, "https://a.example");

    private static byte[] Of(params Claim[] claims) => ReaderBinding.Of(new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")));

    [Fact]
    public void Nobody_and_somebody_of_whom_nothing_is_said_are_two() =>
        Assert.NotEqual(ReaderBinding.Of(new ClaimsPrincipal(new ClaimsIdentity())), Of());

    [Fact]
    public void The_order_of_the_claims_and_what_a_token_says_of_itself_make_no_difference() =>
        Assert.Equal(
            Of(Email, new Claim("role", "reader"), new Claim("exp", "1"), new Claim("jti", "a")),
            Of(new Claim("iat", "7"), new Claim("auth_time", "7"), new Claim("role", "reader"), Email));

    public static TheoryData<string> Differences => ["another value", "another type", "another issuer", "a role more", "another sign-in", "cut elsewhere"];

    [Theory]
    [MemberData(nameof(Differences))]
    public void Whatever_else_is_said_differently_makes_another_reader(string what)
    {
        var other = what switch
        {
            "another value" => Of(new Claim("email", "grace@example.test", null, "https://a.example")),
            "another type" => Of(new Claim("mail", "ada@example.test", null, "https://a.example")),
            "another issuer" => Of(new Claim("email", "ada@example.test", null, "https://b.example")),
            "a role more" => Of(Email, new Claim("role", "admin")),
            "another sign-in" => ReaderBinding.Of(new ClaimsPrincipal(new ClaimsIdentity([Email], "Cookies"))),
            _ => Of(new Claim("emaila", "da@example.test", null, "https://a.example")), // the same letters, cut between type and value elsewhere
        };

        Assert.NotEqual(Of(Email), other);
    }

    [Fact]
    public void An_id_alone_decides_where_there_is_one() =>
        Assert.Equal(Of(new Claim(ClaimTypes.NameIdentifier, "7"), Email), Of(new Claim(ClaimTypes.NameIdentifier, "7"), new Claim("role", "admin")));
}
