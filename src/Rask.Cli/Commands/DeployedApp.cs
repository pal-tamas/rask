using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
/// A live Rask-managed container, as read back from its own labels. <see cref="Port"/> is what the app
/// listens on inside the container — carried as a label so the proxy config can be regenerated for a
/// host running several apps that don't all listen on the same port. <see cref="Redirects"/> are the hosts the
/// proxy sends on to the app's primary domain (<c>--redirect</c>), as a site string; empty when there are none.
/// </summary>
/// <see cref="Rewrote"/> names the migrations that rewrote what the rows hold when this container's version was deployed
/// (<c>rask.rewrote</c>); empty when its deploy rewrote nothing. <c>rask deploy rollback</c> refuses to go back past them.
internal readonly record struct DeployedApp(string Container, string App, string Domain, string Color, int Port, string Redirects = "", string Rewrote = "");
