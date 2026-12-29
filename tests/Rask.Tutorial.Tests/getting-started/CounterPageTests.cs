/*
## A test

`rask new` made a test project beside the app. A test opens the page in memory and presses its button.
*/

namespace Shop.Tests.Features.Counter;

public sealed partial class CounterPageTests : ComponentTest
{
    [Fact]
    public async Task Every_press_is_counted()
    {
        var page = Render(CounterPage);

        await page.Click("Press me");
        await page.Click("Press me");

        page.Shows("Pressed 2 times.");
    }
}

/*
```bash
dotnet test
```

## The common mistake

Believing the editor before the first build. `Routes`, and the steps after `Rating`, are written by the build: until it has run once they
are underlined in red. Build, and they are there.

## Where to go next

| You want to | Read |
|---|---|
| build a whole product, step by step | [the tutorial](https://rask.sh/docs/guides/00-overview/) |
| write components | [Writing components](https://rask.sh/docs/guides/building-components/) |
| take input from a reader | [Forms](https://rask.sh/docs/guides/forms/) |
| store something | [Saving and reading data](https://rask.sh/docs/guides/data/) |
| put it on a server | [Deploying](https://rask.sh/docs/guides/deployment/) |
*/
