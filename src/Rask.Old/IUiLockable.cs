using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
///     A kit control the reader can be shown disabled (<see cref="ILockedControl" />), which the log names as the kit does:
///     <c>Ui.Slider</c>, not an <c>input</c>.
/// </summary>
internal interface IUiLockable : ILockedControl
{
    /// <inheritdoc />
    string INamesDrawnControls.Called => UiRefusals.Called(this);

    /// <inheritdoc />
    string? INamesDrawnControls.PostsUnder => UiRefusals.PostsUnder(this);
}
