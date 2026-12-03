using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>One <c>Problem.When(…)</c> of <typeparamref name="T" />, over its rows.</summary>
/// <typeparam name="T">The aggregate.</typeparam>
/// <param name="Refused">The rows it refuses: <c>row =&gt; row.HeldBy != null</c>.</param>
/// <param name="Message">What it says.</param>
internal sealed record QueryShapedRule<T>(Expression<Func<T, bool>> Refused, string Message);
