using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>A query that can say what it asks without a context: its operators over a stand-in for the table.</summary>
internal interface IAskedQuery
{
    /// <summary>The query's expression over <see cref="QuestionRows{T}" />: what <see cref="QueryQuestion" /> reads.</summary>
    Expression Asked { get; }
}
