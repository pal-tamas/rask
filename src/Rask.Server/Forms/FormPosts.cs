namespace Rask.Server.Forms;

/// <summary>What a host needs to take a form without the page's runtime: the seal, and the memory of what it has taken.</summary>
internal sealed record FormPosts(FormStamps Stamps, UsedStamps Used);
