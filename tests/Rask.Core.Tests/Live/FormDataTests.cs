using System.Text.Json;
using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

public class FormDataTests
{
    [Fact]
    public void Getting_a_missing_key_gives_an_empty_string()
    {
        var data = new FormData(new Dictionary<string, string>());

        Assert.Equal(string.Empty, data.Get("nope"));
    }

    [Fact]
    public void Getting_a_present_key_gives_its_value()
    {
        var data = new FormData(new Dictionary<string, string> { ["a"] = "1" });

        Assert.Equal("1", data.Get("a"));
    }

    [Fact]
    public void The_indexer_gives_a_present_keys_value_and_throws_for_a_missing_key()
    {
        var data = new FormData(new Dictionary<string, string> { ["a"] = "1" });

        Assert.Equal("1", data["a"]);
        Assert.Throws<KeyNotFoundException>(() => data["b"]);
    }

    [Fact]
    public void The_surface_exposes_read_only_dictionary_semantics()
    {
        var data = new FormData(new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" });

        Assert.Equal(2, data.Count);
        Assert.True(data.ContainsKey("a"));
        Assert.False(data.ContainsKey("zz"));
        Assert.True(data.TryGetValue("b", out var b) && b == "2");
        Assert.Equal(new[] { "a", "b" }, data.Keys.OrderBy(k => k));
        Assert.Equal(new[] { "1", "2" }, data.Values.OrderBy(v => v));
        Assert.Equal(2, data.Count(_ => true));
    }

    [Fact]
    public void FromJson_reads_string_number_bool_and_null_values()
    {
        const string json = """
                            {
                              "form": {
                                "name": "alice",
                                "age": 30,
                                "active": true,
                                "verified": false,
                                "nickname": null
                              }
                            }
                            """;

        using var doc = JsonDocument.Parse(json);
        var data = FormData.FromJson(doc.RootElement);

        Assert.Equal("alice", data["name"]);
        Assert.Equal("30", data["age"]);
        Assert.Equal("true", data["active"]);
        Assert.Equal("false", data["verified"]);
        Assert.Equal(string.Empty, data["nickname"]);
    }

    [Fact]
    public void A_name_that_posted_several_values_gives_them_all_and_the_first_by_itself()
    {
        using var doc = JsonDocument.Parse("""{"form": {"tags": ["x", "y"], "name": "alice", "none": []}}""");

        var data = FormData.FromJson(doc.RootElement);

        Assert.Equal(["x", "y"], data.GetAll("tags"));
        Assert.Equal("x", data.Get("tags"));
        Assert.Equal(["alice"], data.GetAll("name"));
        Assert.Empty(data.GetAll("nope"));
    }

    [Fact]
    public void FromJson_without_a_form_property_gives_an_empty_form()
    {
        using var doc = JsonDocument.Parse("""{"id":"h0"}""");

        var data = FormData.FromJson(doc.RootElement);

        Assert.Empty(data);
    }

    [Fact]
    public void FromJson_with_a_form_that_is_not_an_object_gives_an_empty_form()
    {
        using var doc = JsonDocument.Parse("""{"form": "not-an-object"}""");

        var data = FormData.FromJson(doc.RootElement);

        Assert.Empty(data);
    }

    [Fact]
    public void FromJson_with_a_root_that_is_not_an_object_gives_an_empty_form()
    {
        using var doc = JsonDocument.Parse("[]");

        var data = FormData.FromJson(doc.RootElement);

        Assert.Empty(data);
    }
}
