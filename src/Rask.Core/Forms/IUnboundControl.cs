using System.ComponentModel;
using System.Linq.Expressions;

namespace Rask.Core.Forms;

/// <summary>A control written with no <c>Bind</c> of its own, for a field to give its member. Written by the generator, on the chain of every control.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IUnboundControl
{
    /// <summary>The control over the field's member.</summary>
    /// <typeparam name="TMember">The member's type.</typeparam>
    /// <param name="bind">The member.</param>
    Component Over<TMember>(Expression<Func<TMember>> bind);
}
