namespace Rask;

/// <summary>Rask's own <see cref="Forbidden" />: an <c>[Authorize]</c> that does not admit the caller.</summary>
/// <remarks>
///     Its <see cref="Exception.Message" /> names what was required, for the log; what the person is told
///     (<see cref="Sentence" />) names nothing of the server's.
/// </remarks>
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
internal sealed class NotAdmitted : Forbidden
#pragma warning restore RCS1194
{
    private const string Unadmitted = "You are not permitted to do this.";

    private readonly string _detail;

    internal NotAdmitted(string detail, bool isAuthenticated = true)
        : base(null) =>
        (_detail, IsAuthenticated) = (detail, isAuthenticated);

    /// <summary>True when the caller was signed in and is not permitted (403); false when nobody was (401).</summary>
    internal bool IsAuthenticated { get; }

    /// <summary>True when the caller's roles are what is missing: no row of many is the reason, and none is named.</summary>
    internal bool ByRole { get; init; }

    public override string Sentence => Unadmitted;

    public override string Message => _detail;
}
