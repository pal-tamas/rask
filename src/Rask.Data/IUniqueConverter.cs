using System.Reflection;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     A <c>Unique&lt;T&gt;</c> property's converter, seen without its types: what a query reading its value, and a read face
///     holding the value itself, read the column through.
/// </summary>
internal interface IUniqueConverter
{
    /// <summary>The value's own converter, from <c>T</c> to the column.</summary>
    ValueConverter Inner { get; }

    /// <summary>How two values of <c>T</c> compare.</summary>
    ValueComparer InnerComparer { get; }

    /// <summary><c>Unique&lt;T&gt;.Value</c>, the member a query reads the value through.</summary>
    PropertyInfo Value { get; }
}
