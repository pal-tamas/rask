using Rask.Core;

namespace Rask.Testing;

/// <summary>
///     The base of a test of a component or a page. It draws the markup without a browser and without a server, clicks in it, and reads
///     what it shows.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask new</c> writes a test project with a first test. A test class derives from this and is <c>partial</c>, so a component of
///         the app is there by its name. A test's name is a sentence that says what holds.
///     </para>
///     <list type="table">
///         <listheader><term>What you test</term><description>How</description></listheader>
///         <item><term>a component</term><description><c>Render(Counter)</c>, on this page</description></item>
///         <item><term>a page of the app</term><description><c>Visit("/products")</c>: <see href="https://rask.sh/docs/guides/testing-pages/">like a person</see></description></item>
///         <item><term>an aggregate</term><description>on <see href="https://rask.sh/docs/guides/testing-data/">a database of the test's own</see></description></item>
///         <item><term>a rule that refuses</term><description><c>Test.Refuses</c>: <see href="https://rask.sh/docs/guides/testing-refusals/">refusals</see></description></item>
///         <item><term>what only a browser shows</term><description><see href="https://rask.sh/docs/guides/testing-e2e/">in a real browser</see>: few of these, they are slow</description></item>
///     </list>
///     <para>
///         <c>page.On("button")</c> finds one element by a CSS selector and sends it an event: <c>Click()</c>, <c>Input("Ada")</c>,
///         <c>Change("42")</c>, <c>Submit()</c>. <c>page.Html</c> is the markup now. Of what a component loads by itself,
///         <c>page.Shows("2 orders")</c> waits until it is there.
///     </para>
///     <para><b>What a component asks for</b></para>
///     <para>
///         Hand it the services it takes: <c>Render(Copier, TestServiceProvider.With&lt;IClock&gt;(clock))</c>. <c>TestJSRuntime</c> stands
///         for the browser's scripts and records each call; <c>TestFileBackend</c> holds the files a reader would have picked.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>Task.Delay</c> before looking. It is too short on a slow machine and wasted on a fast one: <c>page.Shows(…)</c> waits for the
///         text, and <c>await page.Settled()</c> for everything the page has begun.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Testing;
/// using Xunit;
///
/// public sealed partial class Counter : Component
/// {
///     private int _count;
///
///     protected override Component? Render() => Button.OnClick(() => _count++)[$"Count: {_count}"];
/// }
///
/// public sealed partial class CounterTests : ComponentTest
/// {
///     [Fact]
///     public async Task A_click_counts_up()
///     {
///         var page = Render(Counter);
///
///         await page.On("button").Click();
///
///         Assert.Contains("Count: 1", page.Html);
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="testing" title="Testing" group="Testing" order="1" steps="none" search="Test C# components without a browser" />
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
