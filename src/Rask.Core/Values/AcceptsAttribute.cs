namespace Rask.Values;

/// <summary>
///     The extensions a stored file type takes — <c>[Accepts(".pdf", ".jpg")]</c>, the dot and the case as you like — checked
///     in the browser before the upload (its picker's <c>accept</c>) and on the server as the value is made, bytes included:
///     a <c>.pdf</c> must start with <c>%PDF-</c>.
/// </summary>
/// <param name="extensions">The extensions; none for any file.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class AcceptsAttribute(params string[] extensions) : Attribute
{
    /// <summary>The extensions, as declared.</summary>
    public IReadOnlyList<string> Extensions { get; } = extensions ?? [];
}
