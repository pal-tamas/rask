namespace Rask.Generators;

/// <summary>
///     The query key a <c>[QueryParam]</c> property is written and read under when it names none: its name in camelCase,
///     exactly as System.Text.Json's <c>JsonNamingPolicy.CamelCase</c> — which the router reads it with (PageBinder) —
///     makes it (<c>Dir</c> → <c>dir</c>, <c>DriverChip</c> → <c>driverChip</c>, <c>URLValue</c> → <c>urlValue</c>).
/// </summary>
internal static class QueryKeys
{
    public static string Camel(string name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0]))
        {
            return name;
        }

        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (i == 1 && !char.IsUpper(chars[i]))
            {
                break;
            }

            var hasNext = i + 1 < chars.Length;
            if (i > 0 && hasNext && !char.IsUpper(chars[i + 1]))
            {
                if (chars[i + 1] == ' ')
                {
                    chars[i] = char.ToLowerInvariant(chars[i]);
                }

                break;
            }

            chars[i] = char.ToLowerInvariant(chars[i]);
        }

        return new string(chars);
    }
}
