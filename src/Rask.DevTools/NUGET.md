<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.DevTools

Debug-only developer tools for Rask apps on ASP.NET Core and .NET WebAssembly. Referencing it attaches the tools to both hosts in a Debug build with no code in the app, and a Release publish carries none of it: the build strips the assembly and its deps.json entry, then fails if either remains. The in-page panel shows every frame the page and the app exchange, and the component tree with each component's props.

A panel in the page you are working on. It shows what page and app say to each other, which components the page is made of, which were drawn and why, how long it took, and what went wrong.

![A page with the Rask button in its bottom-left corner](../src/Rask.Site/wwwroot/img/devtools/pill.webp)

A new project has it: run it with `rask dev` and press the button in the corner, or Ctrl+Shift+D. It is there in a Debug build in Development, for a browser on the same machine, and in nothing you publish. For another machine set `RASK_DEVTOOLS_ALLOW_REMOTE=1` in the app's environment.

| Tab | Look here when |
|---|---|
| Wire | a click seems to do too much or nothing: every message, its size, and the time since the last |
| Tree | you want to know what a component was given. **Pick** finds the one you point at |
| Renders | the page draws more than it should: how often each component was drawn, and why |
| Perf | something is slow: the handler, the drawing, or the browser |
| Errors | something failed: the exception, its component, and a warning of Rask |

![The Tree tab: the components of the page, with the properties of the one selected](../src/Rask.Site/wwwroot/img/devtools/tree.webp)

In Renders, `props` means a property changed, `state` that a handler ran, `children` or `context` that it follows its parent. **Flash on the page** frames each component as it is drawn: a frame in which nothing changed is work you can save.

![The Renders tab: how often each component was drawn, and why](../src/Rask.Site/wwwroot/img/devtools/renders.webp)

## The common mistake

Sharing the screen with a secret in a property called `Code`. A property is hidden by its name (`Password`, `Token`, `Secret`) or its type; put `[PersonalData]` on any other.

## Install

```sh
dotnet add package Rask.DevTools
```

The whole guide: https://rask.sh/docs/devtools/
