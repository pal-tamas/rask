using System.Text;

namespace Rask.Core.Phones;

/// <summary>The metadata's replacement templates (<c>$1 $2</c>, <c>9$1</c>) as a .NET <see cref="System.Text.RegularExpressions.Regex" /> reads them.</summary>
internal static class PhoneTemplate
{
    /// <summary><c>$1 $2</c> as <c>${1} ${2}</c>: a group a digit follows is never read as a group of two digits.</summary>
    public static string Braced(string template)
    {
        var text = new StringBuilder(template.Length + 8);
        var i = 0;
        while (i < template.Length)
        {
            if (template[i] == '$' && i + 1 < template.Length && char.IsAsciiDigit(template[i + 1]))
            {
                text.Append("${").Append(template[i + 1]).Append('}');
                i += 2;
            }
            else
            {
                text.Append(template[i]);
                i++;
            }
        }

        return text.ToString();
    }
}
