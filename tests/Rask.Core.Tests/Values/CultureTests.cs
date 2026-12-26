using System.ComponentModel;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A culture is one of the members CLDR's locales make: named in code, read from a file by its tag in any case.</summary>
public sealed class CultureTests
{
    [Fact]
    public void A_tag_from_a_file_is_the_member_of_that_tag_in_any_letter_case()
    {
        var read = " EN-gb ";

        var culture = Culture.Of(read);

        Assert.Same(Culture.EnGB, culture);
        Assert.Equal(("en-GB", "en"), (culture.Tag, culture.Language));
    }

    [Fact]
    public void A_script_a_region_and_a_language_s_default_locale_each_have_their_member()
    {
        var named = new[] { Culture.ZhHant, Culture.PtBR, Culture.Hu, Culture.EnUS, Culture.Es419 };

        var tags = named.Select(static c => c.Tag);

        Assert.Equal(["zh-Hant", "pt-BR", "hu", "en-US", "es-419"], tags);
    }

    [Theory]
    [InlineData("xx")]
    [InlineData("")]
    [InlineData("en-XX")]
    public void A_tag_CLDR_has_no_culture_of_is_refused_as_unprocessable(string tag)
    {
        var read = tag;

        var refused = Assert.Throws<InvalidCulture>(() => Culture.Of(read));

        Assert.Equal(tag, refused.Tag);
        Assert.False(Culture.TryOf(read, out _));
    }

    [Fact]
    public void Its_info_is_the_dotnet_culture_of_its_tag()
    {
        var culture = Culture.Hu;

        var info = culture.Info;

        Assert.Equal("hu", info.Name);
    }

    [Fact]
    public void System_Text_Json_writes_the_tag_and_reads_it_back()
    {
        var value = new Settings(Culture.EnGB);

        var json = JsonSerializer.Serialize(value);

        Assert.Equal("""{"Language":"en-GB"}""", json);
        Assert.Equal(value, JsonSerializer.Deserialize<Settings>(json));
    }

    [Fact]
    public void A_type_converter_reads_the_tag_as_configuration_binding_does()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Culture));

        var culture = converter.ConvertFromInvariantString("hu");

        Assert.True(converter.CanConvertFrom(typeof(string)));
        Assert.Same(Culture.Hu, culture);
    }

    private sealed record Settings(Culture Language);
}
