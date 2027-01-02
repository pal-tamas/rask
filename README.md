<!-- Written by scripts/docs/readme.cs from the site's identity, the Introduction and the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs). Edit those. -->
<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/rask-logo-dark.svg">
  <img alt="Rask" src="assets/rask-logo.svg" width="300">
</picture>

### Rask is the full-stack .NET web framework: UI, data, auth, background jobs, realtime and deploy in one C# codebase, for a team of one or fifty.

**[Site ↗](https://rask.sh/)** · **[Docs ↗](https://rask.sh/docs/)**

</div>

Components are plain C# classes that return a tree of HTML from `Render()`: state is a field, and an event handler is a delegate.

```csharp
[Route("/counter")]
public sealed partial class Counter : Component
{
    private int _count;

    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Current count: {_count}"];
}
```

Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.

```bash
curl -sSL https://rask.sh/rask.sh | sh
rask new MyApp
cd MyApp && rask dev
```

## The install

Nothing preinstalled: the installer brings the .NET SDK with it, under `$HOME`, with no `sudo`. On Windows it is `irm https://rask.sh/rask.ps1 | iex`. Add `--template wasm` to `rask new` for a standalone browser app. Accounts and cookie sign-in are already on.

## Guides

- [Installation](https://rask.sh/docs/installation/)
- [Getting started](https://rask.sh/docs/getting-started/)
- [Building with an AI assistant](https://rask.sh/docs/ai-agents/)
- [The tutorial: a whole shop](https://rask.sh/docs/00-overview/)

The rest, by subject:

- [Data](https://rask.sh/docs/domain/)
- [Auth](https://rask.sh/docs/authentication/)
- [Backend services](https://rask.sh/docs/jobs/)
- [Realtime](https://rask.sh/docs/webpush/)
- [Frontend](https://rask.sh/docs/building-components/)
- [Forms](https://rask.sh/docs/forms/)
- [Languages](https://rask.sh/docs/localization/)
- [Command line](https://rask.sh/docs/cli/)
- [Deploy & operate](https://rask.sh/docs/deployment/)
- [Testing](https://rask.sh/docs/testing/)
- [Browser & devices](https://rask.sh/docs/wasm/)
- [Advanced](https://rask.sh/docs/code-analysis/)

[All guides](https://rask.sh/docs/)

## Packages

Every package, with its description, is listed in [NUGET.md](NUGET.md).

## License

MIT License, © 2026 Tamas Pal and Rask contributors: see [LICENSE](LICENSE). To help, read [CONTRIBUTING](.github/CONTRIBUTING.md).
