using Rask.Core;

namespace Rask.Testing;

/// <summary>
///     The base of a test that renders markup: it gives the test the chain entries a component has — the framework's
///     tags, the app's own components and every referenced component library's — and the calls that render them.
/// </summary>
/// <remarks>
///     <para>
///         Markup is written in a component, a test or a mail. A test class derives from this one and is declared
///         <c>partial</c>, as a component is, so Rask can write the app's entries into it:
///     </para>
///     <code>
///     public sealed partial class HomePageTests : ComponentTest
///     {
///         [Fact]
///         public void Home_page_greets_the_visitor() =>
///             Assert.Contains("Hello, Rask!", Render(HomePage).Html);
///     }
///     </code>
/// </remarks>
public abstract partial class ComponentTest : RaskMarkup
{
    internal sealed override bool IsWrittenInAComponentATestOrAMail => true;

    /// <summary>Renders <paramref name="component" /> as a live root: <c>Render(Counter.Start(3))</c>.</summary>
    /// <typeparam name="T">The component's type.</typeparam>
    /// <param name="component">The component under test, built from its chain.</param>
    /// <param name="services">Services the component takes; an empty provider when omitted.</param>
    /// <returns>The rendered component, with <see cref="Rendered{T}.Instance" /> the very object passed.</returns>
    protected static Rendered<T> Render<T>(T component, IServiceProvider? services = null)
        where T : Component =>
        Rendered.Render(component, services);

    /// <summary>
    ///     Renders what <paramref name="factory" /> builds, again on every render, so a re-render sees changed state:
    ///     <c>Render(() => Form.Model(model)[Input.Bind(() => model.Name)])</c>.
    /// </summary>
    /// <param name="factory">Builds the tree under test; invoked once per render.</param>
    /// <param name="services">Services the tree takes; an empty provider when omitted.</param>
    /// <returns>The rendered tree.</returns>
    protected static Rendered Render(Func<Component?> factory, IServiceProvider? services = null) =>
        Rendered.Render(factory, services);

    /// <summary>Renders <paramref name="app" /> the way a host does, with the whole document composed around it.</summary>
    /// <typeparam name="T">The app's root component.</typeparam>
    /// <param name="app">The app's root component, built from its chain.</param>
    /// <param name="services">Services the app takes; an empty provider when omitted.</param>
    /// <returns>The rendered document.</returns>
    protected static Rendered<T> RenderDocument<T>(T app, IServiceProvider? services = null)
        where T : Component =>
        Rendered.RenderDocument(app, services);

    /// <summary>Visits <paramref name="url" /> in the app under test, as a browser would: <c>Visit("/orders")</c>.</summary>
    /// <param name="url">The address to visit.</param>
    /// <param name="services">Services the page takes; the app's own when omitted.</param>
    /// <returns>The rendered page.</returns>
    protected static Rendered Visit(string url, IServiceProvider? services = null) => Rendered.Visit(url, services);
}
