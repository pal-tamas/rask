using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;

namespace Rask.SqlServer;

/// <summary>
///     Writes the obsolete <c>x.Name.InTextOrder()</c> of <c>Rask.Data</c> as <c>[Name] COLLATE Hungarian_100_CI_AS_SC</c>
///     — the app's language's collation — until an app takes it out (RASK200's quick-fix does).
/// </summary>
/// <remarks>
///     Matched by name: this package references nothing of <c>Rask.Data</c>, whose method it is.
/// </remarks>
/// <param name="textOrder">The app's language's order.</param>
internal sealed class SqlServerInTextOrderTranslator(SqlServerTextOrder textOrder) : IMethodCallTranslatorPlugin, IMethodCallTranslator
{
    private const string DeclaringType = "Rask.Data.TextOrderExtensions";

    public IEnumerable<IMethodCallTranslator> Translators => [this];

    public SqlExpression? Translate(
        SqlExpression? instance,
        MethodInfo method,
        IReadOnlyList<SqlExpression> arguments,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger) =>
        method is { Name: "InTextOrder", IsStatic: true } && arguments.Count == 1
        && string.Equals(method.DeclaringType?.FullName, DeclaringType, StringComparison.Ordinal)
            ? new CollateExpression(arguments[0], textOrder.Collation)
            : null;
}
