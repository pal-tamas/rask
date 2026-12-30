using System.Linq.Expressions;

namespace Rask.Core.Forms;

/// <summary>What a field around a control asks it, whatever the type of its value: every <see cref="IFormControl{T}" /> answers.</summary>
public interface IFormControl
{
    /// <summary>The member it is bound to; <c>null</c> for one the page keeps the value of.</summary>
    LambdaExpression? Bound => null;

    /// <summary>Its id; <c>null</c> takes one from the member's name.</summary>
    string? Id => null;

    /// <summary>Whether it is drawn disabled.</summary>
    bool Locked => this is IFormControlElement { DrawnDisabled: true } or ILockedControl { Locked: true };
}
