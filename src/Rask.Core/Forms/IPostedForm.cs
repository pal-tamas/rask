using System.Reflection;

namespace Rask.Core.Forms;

/// <summary>A form over a model, as the host asks about it for a submit that came without the page's runtime.</summary>
internal interface IPostedForm
{
    /// <summary>The type of its model.</summary>
    Type Over { get; }

    /// <summary>The app's own method or lambda that takes the submit; null when it has none.</summary>
    MethodInfo? Takes { get; }

    /// <summary>How many times a handler of the app's has begun for a submit: one the rules refuse begins none.</summary>
    int Begun { get; }

    /// <summary>How many submits it has taken: every rule passed, and the handler came back without an error.</summary>
    int Taken { get; }
}
