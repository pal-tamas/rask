using System.Numerics;

namespace Rask;

/// <summary>A <c>[Flags]</c> enum's values as the bits they are.</summary>
internal static class FlagsEnum
{
    internal static bool Is(Type type) => Plain(type) is { IsEnum: true } kind && kind.IsDefined(typeof(FlagsAttribute), inherit: false);

    /// <summary>The named values of one bit each, in the order they are offered. None and a name for several together are no box.</summary>
    internal static IEnumerable<FieldOption> Single(Type type) => EnumOptions.Of(type).Where(static option => BitOperations.PopCount(Bits(option.Value)) == 1);

    /// <summary>Whether the enum names the value of no bit at all: then nothing ticked is an answer.</summary>
    internal static bool HasNone(Type type) => EnumOptions.Of(type).Any(static option => Bits(option.Value) == 0);

    internal static ulong Bits(object? value) => value switch
    {
        null => 0,
        Enum held when held.GetTypeCode() is TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 => unchecked((ulong)Convert.ToInt64(held, CultureInfo.InvariantCulture)),
        _ => Convert.ToUInt64(value, CultureInfo.InvariantCulture),
    };

    internal static object Of(Type type, ulong bits) => Enum.ToObject(Plain(type), bits);

    private static Type Plain(Type type) => Nullable.GetUnderlyingType(type) ?? type;
}
