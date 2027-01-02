namespace Rask.Server.Forms;

/// <summary>The page a refused form was answered with, for the same form sent once more at the same moment.</summary>
/// <param name="Status">Its status.</param>
/// <param name="Html">Its markup, as it left.</param>
/// <param name="SessionId">The session it belongs to.</param>
internal sealed record KeptPage(int Status, string Html, string SessionId);
