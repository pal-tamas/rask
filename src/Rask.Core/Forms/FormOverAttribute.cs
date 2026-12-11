using System.ComponentModel;

namespace Rask.Core.Forms;

/// <summary>
///     Names the aggregate a generated form's fields are the entry parameters of, so a field can read what the data
///     model says of the member of its name (a fixed currency). Written by generated code.
/// </summary>
/// <param name="aggregate">The aggregate the form writes.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FormOverAttribute(Type aggregate) : Attribute
{
    /// <summary>The aggregate the form writes.</summary>
    public Type Aggregate { get; } = aggregate;
}
