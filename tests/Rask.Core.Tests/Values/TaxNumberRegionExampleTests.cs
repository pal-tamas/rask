using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record RegionTaxNumberAT(string Value) : TaxNumber(Value, Region: "AT");
public sealed partial record RegionTaxNumberBE(string Value) : TaxNumber(Value, Region: "BE");
public sealed partial record RegionTaxNumberBG(string Value) : TaxNumber(Value, Region: "BG");
public sealed partial record RegionTaxNumberCY(string Value) : TaxNumber(Value, Region: "CY");
public sealed partial record RegionTaxNumberCZ(string Value) : TaxNumber(Value, Region: "CZ");
public sealed partial record RegionTaxNumberDE(string Value) : TaxNumber(Value, Region: "DE");
public sealed partial record RegionTaxNumberDK(string Value) : TaxNumber(Value, Region: "DK");
public sealed partial record RegionTaxNumberEE(string Value) : TaxNumber(Value, Region: "EE");
public sealed partial record RegionTaxNumberES(string Value) : TaxNumber(Value, Region: "ES");
public sealed partial record RegionTaxNumberFI(string Value) : TaxNumber(Value, Region: "FI");
public sealed partial record RegionTaxNumberFR(string Value) : TaxNumber(Value, Region: "FR");
public sealed partial record RegionTaxNumberGR(string Value) : TaxNumber(Value, Region: "GR");
public sealed partial record RegionTaxNumberHR(string Value) : TaxNumber(Value, Region: "HR");
public sealed partial record RegionTaxNumberHU(string Value) : TaxNumber(Value, Region: "HU");
public sealed partial record RegionTaxNumberIE(string Value) : TaxNumber(Value, Region: "IE");
public sealed partial record RegionTaxNumberIT(string Value) : TaxNumber(Value, Region: "IT");
public sealed partial record RegionTaxNumberLT(string Value) : TaxNumber(Value, Region: "LT");
public sealed partial record RegionTaxNumberLU(string Value) : TaxNumber(Value, Region: "LU");
public sealed partial record RegionTaxNumberLV(string Value) : TaxNumber(Value, Region: "LV");
public sealed partial record RegionTaxNumberMT(string Value) : TaxNumber(Value, Region: "MT");
public sealed partial record RegionTaxNumberNL(string Value) : TaxNumber(Value, Region: "NL");
public sealed partial record RegionTaxNumberPL(string Value) : TaxNumber(Value, Region: "PL");
public sealed partial record RegionTaxNumberPT(string Value) : TaxNumber(Value, Region: "PT");
public sealed partial record RegionTaxNumberRO(string Value) : TaxNumber(Value, Region: "RO");
public sealed partial record RegionTaxNumberSE(string Value) : TaxNumber(Value, Region: "SE");
public sealed partial record RegionTaxNumberSI(string Value) : TaxNumber(Value, Region: "SI");
public sealed partial record RegionTaxNumberSK(string Value) : TaxNumber(Value, Region: "SK");

// Every member state as a declared Region: a refusal shows an example of that country's own, and the example it shows
// is one the country issues — kept, read back in its domestic form, and of that country.
public sealed class TaxNumberRegionExampleTests
{
    private static readonly Dictionary<string, (Func<string, IEnumerable<string>> Check, Func<string, TaxNumber?> Make)> Regions = new(StringComparer.Ordinal)
    {
        ["AT"] = (RegionTaxNumberAT.Check, static t => RegionTaxNumberAT.TryCreate(t, out var n, out _) ? n : null),
        ["BE"] = (RegionTaxNumberBE.Check, static t => RegionTaxNumberBE.TryCreate(t, out var n, out _) ? n : null),
        ["BG"] = (RegionTaxNumberBG.Check, static t => RegionTaxNumberBG.TryCreate(t, out var n, out _) ? n : null),
        ["CY"] = (RegionTaxNumberCY.Check, static t => RegionTaxNumberCY.TryCreate(t, out var n, out _) ? n : null),
        ["CZ"] = (RegionTaxNumberCZ.Check, static t => RegionTaxNumberCZ.TryCreate(t, out var n, out _) ? n : null),
        ["DE"] = (RegionTaxNumberDE.Check, static t => RegionTaxNumberDE.TryCreate(t, out var n, out _) ? n : null),
        ["DK"] = (RegionTaxNumberDK.Check, static t => RegionTaxNumberDK.TryCreate(t, out var n, out _) ? n : null),
        ["EE"] = (RegionTaxNumberEE.Check, static t => RegionTaxNumberEE.TryCreate(t, out var n, out _) ? n : null),
        ["ES"] = (RegionTaxNumberES.Check, static t => RegionTaxNumberES.TryCreate(t, out var n, out _) ? n : null),
        ["FI"] = (RegionTaxNumberFI.Check, static t => RegionTaxNumberFI.TryCreate(t, out var n, out _) ? n : null),
        ["FR"] = (RegionTaxNumberFR.Check, static t => RegionTaxNumberFR.TryCreate(t, out var n, out _) ? n : null),
        ["GR"] = (RegionTaxNumberGR.Check, static t => RegionTaxNumberGR.TryCreate(t, out var n, out _) ? n : null),
        ["HR"] = (RegionTaxNumberHR.Check, static t => RegionTaxNumberHR.TryCreate(t, out var n, out _) ? n : null),
        ["HU"] = (RegionTaxNumberHU.Check, static t => RegionTaxNumberHU.TryCreate(t, out var n, out _) ? n : null),
        ["IE"] = (RegionTaxNumberIE.Check, static t => RegionTaxNumberIE.TryCreate(t, out var n, out _) ? n : null),
        ["IT"] = (RegionTaxNumberIT.Check, static t => RegionTaxNumberIT.TryCreate(t, out var n, out _) ? n : null),
        ["LT"] = (RegionTaxNumberLT.Check, static t => RegionTaxNumberLT.TryCreate(t, out var n, out _) ? n : null),
        ["LU"] = (RegionTaxNumberLU.Check, static t => RegionTaxNumberLU.TryCreate(t, out var n, out _) ? n : null),
        ["LV"] = (RegionTaxNumberLV.Check, static t => RegionTaxNumberLV.TryCreate(t, out var n, out _) ? n : null),
        ["MT"] = (RegionTaxNumberMT.Check, static t => RegionTaxNumberMT.TryCreate(t, out var n, out _) ? n : null),
        ["NL"] = (RegionTaxNumberNL.Check, static t => RegionTaxNumberNL.TryCreate(t, out var n, out _) ? n : null),
        ["PL"] = (RegionTaxNumberPL.Check, static t => RegionTaxNumberPL.TryCreate(t, out var n, out _) ? n : null),
        ["PT"] = (RegionTaxNumberPT.Check, static t => RegionTaxNumberPT.TryCreate(t, out var n, out _) ? n : null),
        ["RO"] = (RegionTaxNumberRO.Check, static t => RegionTaxNumberRO.TryCreate(t, out var n, out _) ? n : null),
        ["SE"] = (RegionTaxNumberSE.Check, static t => RegionTaxNumberSE.TryCreate(t, out var n, out _) ? n : null),
        ["SI"] = (RegionTaxNumberSI.Check, static t => RegionTaxNumberSI.TryCreate(t, out var n, out _) ? n : null),
        ["SK"] = (RegionTaxNumberSK.Check, static t => RegionTaxNumberSK.TryCreate(t, out var n, out _) ? n : null),
    };

    [Theory]
    [InlineData("AT", "U13585627")]
    [InlineData("BE", "0403019261")]
    [InlineData("BG", "175074752")]
    [InlineData("CY", "10259033P")]
    [InlineData("CZ", "25123891")]
    [InlineData("DE", "136695976")]
    [InlineData("DK", "13585628")]
    [InlineData("EE", "100931558")]
    [InlineData("ES", "B58378431")]
    [InlineData("FI", "20774740")]
    [InlineData("FR", "40303265045")]
    [InlineData("GR", "023456780")]
    [InlineData("HR", "33392005961")]
    [InlineData("HU", "12345676-2-41")]
    [InlineData("IE", "6433435F")]
    [InlineData("IT", "00743110157")]
    [InlineData("LT", "119511515")]
    [InlineData("LU", "15027442")]
    [InlineData("LV", "40003521600")]
    [InlineData("MT", "11679112")]
    [InlineData("NL", "004495445B01")]
    [InlineData("PL", "8567346215")]
    [InlineData("PT", "501964843")]
    [InlineData("RO", "18547290")]
    [InlineData("SE", "123456789701")]
    [InlineData("SI", "50223054")]
    [InlineData("SK", "2022749619")]
    public void A_refusal_in_each_member_state_shows_an_example_the_state_issues(string region, string example)
    {
        var (check, make) = Regions[region];

        var refused = check("0").ToList();
        var made = make(example);

        Assert.Equal([$"Enter a valid tax number, e.g. {example}."], refused);
        Assert.NotNull(made);
        Assert.Equal(region, made.Country.Code);
        Assert.Equal(region, made.Region.Code);
        Assert.Empty(check(example));
    }

    [Fact]
    public void Every_member_state_is_asked()
    {
        var states = Regions.Count;

        Assert.Equal(27, states);
    }
}
