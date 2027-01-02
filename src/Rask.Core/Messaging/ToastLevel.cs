namespace Rask.Core.Messaging;

/// <summary>
///     Severity of a <see cref="ToastMessage" />. Host-agnostic on purpose — Core carries no UI kit
///     dependency, so this is a plain enum rather than a kit type. A UI layer (e.g.
///     <c>Rask.Ui</c>'s <c>Ui.Toast</c>) maps each level onto its own colour/icon vocabulary.
/// </summary>
public enum ToastLevel
{
    Info,
    Success,
    Warning,
    Error,

    /// <summary>News of no kind, drawn with no icon: <c>Toast.Show("…")</c>.</summary>
    Plain,

    /// <summary>Work that is on its way: the toast stays until it says how it ended (<c>Toast.Promise</c>).</summary>
    Loading
}
