using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

/// <summary>
///     Background work — a job, an outbox handler, a mail — runs in the app's own culture (<c>RaskCultureScope.PushApp</c>),
///     whatever flow enqueued it: it has no visitor, and a bare <c>OrderBy</c> in it orders as the app's database does.
/// </summary>
public sealed class AppCultureScopeTests
{
    private static readonly string[] Names = ["Zoltán", "Ödön", "Csaba", "Oszkár", "Cukor", "Ábel"];

    [Fact]
    public void Work_in_the_app_s_culture_orders_bare_text_in_its_language_and_hands_the_flow_s_culture_back()
    {
        var flows = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var english = CultureInfo.GetCultureInfo("en-GB");
        CultureInfo.CurrentCulture = english;
        CultureInfo.CurrentUICulture = english;

        try
        {
            string[] ordered;
            string formatting;
            string text;
            using (RaskCultureScope.PushAppCulture(CultureInfo.GetCultureInfo("hu")))
            {
                ordered = [.. Names.OrderBy(static n => n)];
                formatting = CultureInfo.CurrentCulture.Name;
                text = CultureInfo.CurrentUICulture.Name;
            }

            Assert.Equal(["Ábel", "Cukor", "Csaba", "Oszkár", "Ödön", "Zoltán"], ordered);
            Assert.Equal("hu-HU", formatting);
            Assert.Equal("hu", text);
            Assert.Same(english, CultureInfo.CurrentCulture);
            Assert.Same(english, CultureInfo.CurrentUICulture);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = flows;
        }
    }
}
