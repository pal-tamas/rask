using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A fixed set of values declared in code (<c>Rask.Values.Code</c>, <c>Code&lt;TValue&gt;</c>) as the Batteries
///     generators read it: a field holding one is a choice, it is stored as its value — never a value object of
///     columns — and it crosses the wire as that value.
/// </summary>
public sealed class CodeShapeTests
{
    private const string Source = """
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record Package : Code;
            public sealed partial record Kind : Code<string>;
            public sealed partial record Grade : Code<long>;
            public abstract record Kinds : Code<string>;
            public sealed partial record Sub : Kinds;
            public sealed record Plain(string Value);
            public sealed class Holder { public Package? Maybe { get; set; } public int? Count { get; set; } }
        }
        """;

    private static readonly Lazy<Compilation> Compiled = new(static () =>
        GeneratorHarness.Run(Source, new ValueObjectFactoryGenerator()).Compilation);

    private static INamedTypeSymbol Type(string name) => Compiled.Value.GetTypeByMetadataName("Shop." + name)!;

    private static ITypeSymbol Special(SpecialType special) => Compiled.Value.GetSpecialType(special);

    [Fact]
    public void A_field_holding_a_code_is_a_choice_and_one_holding_a_number_or_text_keeps_its_kind()
    {
        var maybe = Type("Holder").GetMembers("Maybe").OfType<IPropertySymbol>().Single().Type;
        var count = Type("Holder").GetMembers("Count").OfType<IPropertySymbol>().Single().Type;

        Assert.Equal("Choice", FieldShapeHints.KnownKindOf(Type("Package")));
        Assert.Equal("Choice", FieldShapeHints.KnownKindOf(Type("Kind")));
        Assert.Equal("Choice", FieldShapeHints.KnownKindOf(maybe));
        Assert.Equal("Integer", FieldShapeHints.KnownKindOf(count));
        Assert.Equal("Text", FieldShapeHints.KnownKindOf(Special(SpecialType.System_String)));
        Assert.Null(FieldShapeHints.KnownKindOf(Type("Plain")));
    }

    [Fact]
    public void A_code_is_stored_as_its_value_an_id_code_as_an_int_and_no_other_type_is_a_code()
    {
        Assert.Equal(SpecialType.System_Int32, AggregateShape.CodeStoredOf(Type("Package"))!.SpecialType);
        Assert.Equal(SpecialType.System_String, AggregateShape.CodeStoredOf(Type("Kind"))!.SpecialType);
        Assert.Equal(SpecialType.System_String, AggregateShape.CodeStoredOf(Type("Sub"))!.SpecialType);
        Assert.Null(AggregateShape.CodeStoredOf(Type("Kinds")));
        Assert.Null(AggregateShape.CodeStoredOf(Type("Plain")));
        Assert.Null(AggregateShape.CodeStoredOf(Special(SpecialType.System_Int32)));
        Assert.Null(AggregateShape.CodeStoredOf(null));
        Assert.True(AggregateShape.IsCode(Type("Kind")));
        Assert.False(AggregateShape.IsCode(Type("Plain")));
    }

    [Fact]
    public void A_codes_base_is_the_one_it_derives_from_directly_and_only_a_Code_is_an_id()
    {
        Assert.Equal("Code", AggregateShape.CodeBaseOf(Type("Package")));
        Assert.Equal("Code<string>", AggregateShape.CodeBaseOf(Type("Kind")));
        Assert.Null(AggregateShape.CodeBaseOf(Type("Sub")));
        Assert.Null(AggregateShape.CodeBaseOf(Type("Plain")));
        Assert.True(AggregateShape.IsIdCode(Type("Package")));
        Assert.False(AggregateShape.IsIdCode(Type("Kind")));
        Assert.False(AggregateShape.IsIdCode(null));
    }

    [Theory]
    [InlineData(SpecialType.System_String, true)]
    [InlineData(SpecialType.System_Int32, true)]
    [InlineData(SpecialType.System_Int64, true)]
    [InlineData(SpecialType.System_Int16, true)]
    [InlineData(SpecialType.System_Byte, true)]
    [InlineData(SpecialType.System_Decimal, false)]
    [InlineData(SpecialType.System_Boolean, false)]
    public void A_code_is_stored_as_text_or_a_whole_number_only(SpecialType stored, bool storable) =>
        Assert.Equal(storable, AggregateShape.IsCodeStorable(Special(stored)));

    [Fact]
    public void A_code_is_no_value_object_of_columns_and_crosses_the_wire_as_its_value()
    {
        var kind = WireShape.Classify(Type("Kind"), allowFile: false, compilation: Compiled.Value);
        var grade = WireShape.Classify(Type("Grade"), allowFile: false, compilation: Compiled.Value);

        Assert.False(AggregateShape.IsValueObjectType(Type("Kind")));
        Assert.Equal((WireKind.OneValue, true), (kind.Kind, kind.ValueObject));
        Assert.Equal("Value", Assert.Single(kind.Members).ClrName);
        Assert.Equal(WireKind.OneValue, grade.Kind);
    }
}
