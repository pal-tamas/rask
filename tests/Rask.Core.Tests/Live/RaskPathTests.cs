using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>
///     Covers the PathBase normalization contract used across every hosting model
///     (Server, Wasm.Hosting, WASM standalone). The accessor on <see cref="LiveOptions" />
///     and the instance property on <see cref="RaskLiveOptions" /> both round-trip
///     values through <see cref="RaskPath.Normalize" />.
/// </summary>
public sealed class RaskPathTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData(" ", "")]
    [InlineData("/", "")]
    [InlineData("appA", "/appA")]
    [InlineData("/appA", "/appA")]
    [InlineData("/appA/", "/appA")]
    [InlineData("/appA//", "/appA")]
    [InlineData("/a/b", "/a/b")]
    [InlineData("/a/b/", "/a/b")]
    [InlineData("a/b/", "/a/b")]
    public void A_normalized_path_is_empty_or_has_a_leading_slash_and_no_trailing_one(string? input, string expected)
        => Assert.Equal(expected, RaskPath.Normalize(input));

    [Theory]
    [InlineData("/appA/", "/appA")]
    [InlineData("appA", "/appA")]
    [InlineData("/", "")]
    [InlineData("", "")]
    public void The_LiveOptions_path_base_normalizes_what_it_is_given(string given, string expected)
    {
        using var deployed = LiveOptions.Use(given);

        var pathBase = LiveOptions.PathBase;

        Assert.Equal(expected, pathBase);
    }

    [Fact]
    public void The_RaskLiveOptions_path_base_normalizes_on_assignment()
    {
        var opts = new RaskLiveOptions();
        Assert.Equal(string.Empty, opts.PathBase);

        opts.PathBase = "/sub/";
        Assert.Equal("/sub", opts.PathBase);

        opts.PathBase = "sub";
        Assert.Equal("/sub", opts.PathBase);

        opts.PathBase = string.Empty;
        Assert.Equal(string.Empty, opts.PathBase);
    }
}
