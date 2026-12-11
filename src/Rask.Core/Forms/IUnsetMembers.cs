using System.ComponentModel;

namespace Rask.Core.Forms;

/// <summary>
///     A model that holds a number, a day, an enum or an id in a plain member that is empty until it is set — an entry's
///     generated request (<c>Company.CreateRequest</c>): a control bound to such a member shows nothing, and a member that
///     must be filled is refused as required, until something sets it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IUnsetMembers
{
    /// <summary>Whether nothing has set <paramref name="member" /> yet.</summary>
    /// <param name="member">The member's name.</param>
    /// <returns><see langword="true" /> while it is unset; <see langword="false" /> once set, and for a member never held empty.</returns>
    bool IsUnset(string member);
}
