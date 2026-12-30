namespace Rask.Core.Http;

/// <summary>
///     Says what the answer to a page's first request is, when only the page can know: that the product is not there, or that the
///     visitor belongs elsewhere.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>The page</term><description>Answer</description></listheader>
///         <item><term>no page has that address</term><description>the not-found page, with 404</description></item>
///         <item><term>throws <c>NotFound</c>, as <c>Product.Single(id)</c> does</term><description>the not-found page, with 404</description></item>
///         <item><term>calls <c>Go.To("/login")</c> in <c>OnMount</c></term><description>302, and nothing is drawn</description></item>
///         <item><term>calls <c>SetStatus(410)</c></term><description>that status, with the page as drawn</description></item>
///         <item><term>throws anything else</term><description>the error page, with 500</description></item>
///     </list>
///     <para>In an app that runs in the browser there is no answer to shape, and the call does nothing.</para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Calling it in a handler. The answer went out long ago, so it throws. A handler says what happened on the page, or goes to
///         another one.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Http;
///
/// [Route("/offers/{code}")]
/// public sealed partial class OfferPage(IPageResponse response) : Component
/// {
///     public required string Code { get; init; }
///
///     private bool _over;
///
///     protected override Task OnMount()
///     {
///         _over = Code == "summer";
///         if (_over)
///         {
///             response.SetStatus(StatusCodes.Status410Gone);
///         }
///
///         return Task.CompletedTask;
///     }
///
///     protected override Component? Render() => _over ? P["This offer is over."] : H1[Code];
/// }
///     ]]></code>
/// </example>
/// <page address="page-response" title="What a page answers" group="Frontend" order="7" search="Status codes and redirects of a C# web page" />
public interface IPageResponse
{
    /// <summary>
    ///     Answer with <paramref name="statusCode" /> instead of the framework's default.
    /// </summary>
    /// <remarks>
    ///     A faulted render still wins with <c>500</c> — a page that threw does not get to claim it
    ///     succeeded. Setting <c>200</c> on the not-found page is the supported way to express a
    ///     deliberate soft-404.
    /// </remarks>
    /// <param name="statusCode">An HTTP status in the 200–599 range.</param>
    void SetStatus(int statusCode);
}
