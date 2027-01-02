using Rask.Core.Live;

namespace Rask.Core.Forms;

/// <summary>What takes a form's submit, and which form that is: two forms over one model share everything else.</summary>
internal sealed class SubmitBridge(IPostedForm form, Func<FormData, Task> inner) : IHandlerAdapter
{
    public Delegate Inner => inner;

    /// <summary>The form.</summary>
    internal IPostedForm Form => form;

    internal Task Run(FormData posted) => inner(posted);
}
