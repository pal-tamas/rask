<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Cli

The `rask` .NET tool: a productivity front-door for the Rask framework. Scaffold a new project (`rask new`), run it with hot reload (`rask dev`), manage EF Core migrations and back the database up (`rask db`), and deploy to a single host over SSH with auto-HTTPS (`rask deploy`) — a thin wrapper over the .NET SDK. Run it with no arguments for an interactive new-project wizard. Install with `dotnet tool install -g Rask.Cli`.

One line installs everything Rask needs: the .NET SDK, when there is none, the `rask` tool, and what it works with. It all goes into your home folder, without `sudo`.

```bash
curl -sSL https://rask.sh/rask.sh | sh
```

On Windows, in PowerShell:

```powershell
irm https://rask.sh/rask.ps1 | iex
```

Open a new terminal afterwards, so that it finds `rask`. An SDK you have is used and left as it is. Docker is not installed; you need it for the first [deploy](https://rask.sh/docs/deployment/).

To see each step without taking it, or to leave one out:

```bash
curl -sSL https://rask.sh/rask.sh | sh -s -- --dry-run
curl -sSL https://rask.sh/rask.sh | sh -s -- --no-wasm-tools
```

| Option | Effect |
|---|---|
| `--no-wasm-tools` | without the workload for apps that run in the browser |
| `--no-sdk`, `--no-ef` | without the SDK, without `dotnet-ef` |
| `--no-path` | leaves your shell's profile alone and prints the line for it |
| `--version <v>`, `--prerelease` | another version |
| `--dry-run` | prints every step and does none |

## By hand

```bash
dotnet tool install -g Rask.Cli
dotnet tool install -g dotnet-ef
dotnet workload install wasm-tools
rask doctor
```

## A newer version, or none

The same line again brings the tool up to date. To remove it, run `dotnet tool uninstall -g Rask.Cli` and delete the lines between `# >>> rask installer >>>` and `# <<< rask installer <<<` from your shell's profile.

## When it does not work

| You see | Do |
|---|---|
| `rask: command not found` | open a new terminal |
| `You must install .NET to run this application` | `export DOTNET_ROOT="$HOME/.dotnet"`, or the folder your SDK is in |
| `could not install the wasm-tools workload` | `sudo dotnet workload install wasm-tools`: your SDK belongs to the whole machine |

## The common mistake

Installing it again because a command is missing. `rask doctor` says what is not there, and how to get it.

More guides of this package:

- [The rask CLI](https://rask.sh/docs/cli/)
- [rask new](https://rask.sh/docs/rask-new/)
- [rask dev](https://rask.sh/docs/rask-dev/)
- [rask db](https://rask.sh/docs/rask-db/)
- [Rehearsing a migration](https://rask.sh/docs/rehearsal/)
- [rask doctor](https://rask.sh/docs/rask-doctor/)
- [rask ci](https://rask.sh/docs/rask-ci/)
- [Deploying to a server](https://rask.sh/docs/deployment/)

## Install

```sh
dotnet add package Rask.Cli
```

The whole guide: https://rask.sh/docs/installation/
