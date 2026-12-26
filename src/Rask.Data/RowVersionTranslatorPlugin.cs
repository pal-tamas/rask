using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Writes a <see cref="RowVersion" />'s next — <c>EF.Property&lt;RowVersion&gt;(e, "Version").Next()</c> — as
///     <c>"Version" + 1</c>: what <c>X.UpdateWhere</c> moves every row it changes on by, as a save moves the one it writes.
/// </summary>
/// <remarks>
///     The column is an <see cref="int" /> through a converter, and a <see cref="RowVersion" /> has no arithmetic of its own,
///     so the one step is written here, on every provider: the column plus an <see cref="int" /> one, read back as a version.
///     Linked into Rask.SqlServer as Rask's migration differ is, and registered beside it.
/// </remarks>
internal sealed class RowVersionTranslatorPlugin(IRelationalTypeMappingSource typeMappings) : IMethodCallTranslatorPlugin
{
    public IEnumerable<IMethodCallTranslator> Translators { get; } = [new NextVersion(typeMappings.FindMapping(typeof(int))!)];

    private sealed class NextVersion(RelationalTypeMapping number) : IMethodCallTranslator
    {
        public SqlExpression? Translate(
            SqlExpression? instance,
            MethodInfo method,
            IReadOnlyList<SqlExpression> arguments,
            IDiagnosticsLogger<DbLoggerCategory.Query> logger) =>
            instance is not null && method.DeclaringType == typeof(RowVersion) &&
            string.Equals(method.Name, nameof(RowVersion.Next), StringComparison.Ordinal)
                ? new SqlBinaryExpression(
                    ExpressionType.Add,
                    instance,
                    new SqlConstantExpression(1, typeof(int), number),
                    typeof(RowVersion),
                    instance.TypeMapping)
                : null;
    }
}
