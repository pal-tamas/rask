using Rask.Core.Live;

namespace Rask.Core.Forms;

/// <summary>A form open over a stored aggregate, whose fields are what its reader sees of it.</summary>
internal interface IShownForm
{
    /// <summary>What it shows of the <paramref name="aggregate" /> keyed <paramref name="key" />; null when it is not over that one.</summary>
    ShownPlace? Over(Type aggregate, object key);
}
