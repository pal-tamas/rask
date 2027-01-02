namespace Rask.Server.Forms;

/// <summary>What a host needs to take a form without the page's runtime: the seal, the memory of what it has taken, and the last refusals.</summary>
internal sealed record FormPosts(FormStamps Stamps, UsedStamps Used, KeptPages Kept);
