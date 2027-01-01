using Rask.Testing;

namespace UiTests;

/// <summary>A test of the markup the kit writes: it looks into a closed window, menu or list too, which a reader does not see before opening it.</summary>
public abstract partial class MarkupTest : ComponentTest
{
    /// <inheritdoc cref="ComponentTest.Render{T}(T, IServiceProvider)" />
    protected static new Rendered<T> Render<T>(T component, IServiceProvider? services = null)
        where T : Component =>
        Into(ComponentTest.Render(component, services));

    /// <inheritdoc cref="ComponentTest.Render(Func{Component}, IServiceProvider)" />
    protected static new Rendered Render(Func<Component?> factory, IServiceProvider? services = null) => Into(ComponentTest.Render(factory, services));

    /// <inheritdoc cref="ComponentTest.Visit(string, IServiceProvider)" />
    protected static new Rendered Visit(string url, IServiceProvider? services = null) => Into(ComponentTest.Visit(url, services));

    /// <summary>The same page, its closed parts found too.</summary>
    protected static T Into<T>(T page)
        where T : Rendered
    {
        page.SeeClosed();
        return page;
    }
}
