using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every script of <c>rask-hooks/</c> loads in a document that has next to nothing, and in a sandboxed frame, where reading a cookie or the
///     storage is an error: the panel of the developer tools is such a frame, and one script that throws as it loads keeps the ones after it from
///     running there.
/// </summary>
public sealed class HooksLoadAnywhereTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The scripts in turn, each with what it threw; what a browser that is older, or a test's document, does not have is taken away first.
    private const string Load = """
        async ([scripts, sandbox, bare]) => {
            const frame = document.createElement('iframe');
            if (sandbox) frame.setAttribute('sandbox', 'allow-scripts');
            const heard = new Promise(done => addEventListener('message', e => { if (e.source === frame.contentWindow) done(e.data); }));
            frame.srcdoc = `<!doctype html><body><script>
                if (${bare}) for (const name of ['ResizeObserver', 'IntersectionObserver', 'matchMedia', 'requestIdleCallback', 'visualViewport', 'cookieStore']) {
                    delete window[name];
                    if (window[name]) Object.defineProperty(window, name, {value: undefined});
                }
                const said = [];
                let now = '';
                addEventListener('error', e => said.push(now + ': ' + e.message));
                (async () => {
                    for (const src of ${JSON.stringify(scripts)}) {
                        now = src;
                        await new Promise(next => {
                            const script = document.createElement('script');
                            script.src = src;
                            script.onload = next;
                            script.onerror = () => { said.push(src + ': not there'); next(); };
                            document.head.append(script);
                        });
                    }
                    parent.postMessage(said, '*');
                })();
            </` + `script></body>`;
            document.body.append(frame);
            const said = await heard;
            frame.remove();
            return said;
        }
        """;

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task No_hook_throws_as_it_loads(bool sandbox, bool bare)
    {
        await using var app = await SampleApp.StartAsync();
        var context = await playwright.Browser.NewContextAsync();
        await using var closing = context;
        var page = await context.NewPageAsync();
        await page.GotoAsync(app.BaseUrl + "/view/button-demo");
        var folder = Path.Combine(Repository.Root, "src", "Rask.Core", "Resources", "rask-hooks");
        string[] scripts =
        [
            app.BaseUrl + "/rask/rask-hooks.js",
            .. Directory.EnumerateFiles(folder, "*.ts").Order(StringComparer.Ordinal)
                .Select(file => $"{app.BaseUrl}/rask/rask-hooks/{Path.GetFileNameWithoutExtension(file)}.js"),
        ];

        var thrown = await page.EvaluateAsync<string[]>(Load, new object[] { scripts, sandbox, bare });

        Assert.True(scripts.Length > 20);
        Assert.Empty(thrown);
    }
}
