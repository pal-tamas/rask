using static Rask.Cqrs.Codecs.Tests.CodecWire;

namespace Rask.Cqrs.Codecs.Tests;

// A real aggregate crosses as its data face: the server writes it, a page reads the same wire into its own copy.
public sealed class DataFaceTests
{
    [Fact]
    public void An_aggregate_is_written_as_what_it_stores_with_its_money_version_and_children()
    {
        var json = WriteResult<GetCar>(Car.Built("Civic", 1270.5m, 1, 2));

        Assert.Contains("\"id\":\"", json, StringComparison.Ordinal);
        Assert.Contains("\"version\":0", json, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Civic\"", json, StringComparison.Ordinal);
        Assert.Contains("\"price\":{\"amount\":1270.5,\"currency\":\"HUF\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"notes\":\"kept\"", json, StringComparison.Ordinal);
        Assert.Contains("\"position\":2", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_computed_member_is_not_on_the_data_face()
    {
        var json = WriteResult<GetCar>(Car.Built("Civic", 1m));

        Assert.DoesNotContain("title", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_reads_the_written_face_into_its_own_copy_whole()
    {
        var json = WriteResult<GetCar>(Car.Built("Civic", 1270.5m, 1, 2));

        var face = (CarFace)ReadResult<GetCarFace>(json)!;

        Assert.Equal(CarName.Create("Civic"), face.Name);
        Assert.Equal(new Money(1270.5m, Currency.HUF), face.Price);
        Assert.Equal("kept", face.Notes);
        Assert.Equal([1, 2], face.Wheels.Select(static w => w.Position));
    }

    [Fact]
    public void An_aggregate_with_no_children_and_no_notes_is_written_and_read_empty()
    {
        var json = WriteResult<GetCar>(Car.Built("Civic", 0m));

        var face = (CarFace)ReadResult<GetCarFace>(json)!;

        Assert.Empty(face.Wheels);
        Assert.Equal(0m, face.Price.Amount);
    }

    [Fact]
    public void The_real_aggregate_is_never_read_off_the_wire_it_has_no_public_way_in()
    {
        var json = WriteResult<GetCar>(Car.Built("Civic", 1m));

        Assert.Throws<NotSupportedException>(() => ReadResult<GetCar>(json));
    }

    [Fact]
    public void A_refusal_nested_in_an_aggregate_keeps_its_data_and_its_exact_type_over_the_wire()
    {
        var original = new Report(new Car.NameTaken("Civic", 3), new Car.PlateTaken());

        var round = RoundTrip(original);

        Assert.Equal("Civic", round.Refusal.Name);
        Assert.Equal(3, round.Refusal.Count);
        Assert.Equal("Civic is taken 3 times.", round.Refusal.Sentence);
        Assert.IsType<Car.PlateTaken>(round.Plain);
    }

    [Fact]
    public void A_refusal_written_without_its_data_is_built_with_the_defaults_of_what_is_missing()
    {
        const string json = """{"refusal":{"name":"Civic"},"plain":{}}""";

        var read = (Report)Read(Contract<Report>(), json, []);

        Assert.Equal("Civic", read.Refusal.Name);
        Assert.Equal(0, read.Refusal.Count);
    }
}
