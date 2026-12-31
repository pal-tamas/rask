using Rask.Core.Live;

namespace Rask;

public abstract partial class Ui
{
    /// <summary>What pressing a button does. Unset, nothing of its own.</summary>
    public enum ButtonType
    {
        /// <summary>Submits the form it is in.</summary>
        Submit,
        /// <summary>Puts the form's fields back.</summary>
        Reset,
    }
}
