---
name: add-diagnostic
description: Add a new RASK0xx compile-time diagnostic to the Rask Roslyn generators/analyzers. Use when introducing a new warning or error in src/Rask.Generators. Defines the DiagnosticDescriptor, wires DiagnosticHelp.Link, writes its two examples on the descriptor, and adds a generator test.
---

# add-diagnostic

## 1. Pick the next ID
**No number is written here, on purpose** — every one this skill ever named went stale, each time
because the id was already taken on a branch base ahead of the checkout it was picked against. Run the
grep, and run it again before you merge. A retired id (listed in `https://rask.sh/docs/guides/diagnostics/`) is absent from
the grep, so never take one for a gap: retired ids are never recycled. Several assemblies allocate in this space, and RS1019 only checks one compilation:

```bash
grep -rhoE '"RASK[0-9]{3}"' src/ | sort -u | tail   # ALL of src/ — the list of projects grows
```
Grep **all four** allocating assemblies (the grep over `src/` does). RS1019 only sees duplicate descriptor ids
*within* one assembly, so an id reused across them compiles clean and ships twice.

## 2. Define the descriptor
In the owning generator/analyzer under `src/Rask.Generators/` (factory rules in
`ComponentFactoryGenerator.cs`, route rules in `RoutesGenerator.cs`, scoped-asset rules in
`ComponentScoped{Css,Js}Generator.cs`, plus `Analyzers/`). Mirror the existing pattern:
```csharp
private static readonly DiagnosticDescriptor Rask023 = new(
    "RASK023",
    "Short title",
    "Message with {0} format args",
    "Rask.Generators",
    DiagnosticSeverity.Warning,   // Error | Warning | Hidden
    isEnabledByDefault: true,
    helpLinkUri: DiagnosticHelp.Link("RASK023"));   // see DiagnosticHelp.cs
```
Report it with `context.ReportDiagnostic(Diagnostic.Create(Rask023, location, args))`.

## 3. Document it: the comment on the descriptor
The page https://rask.sh/docs/guides/diagnostics/ is made from the descriptors: id, title, severity and `description:`. The `///` on the
descriptor's field adds an `<example>` of two `<code>`s, first what is reported, then what is right, and a `<summary>` when a reader needs
a sentence more. `DiagnosticExamplesTests` builds both as an app: the first must be reported, the second compile and not be. One about a
file or a project property has `lang="text"` and is not built. The site's build fails without the two.

## 4. Test it — `tests/Rask.Generators.Tests`
Add a generator test asserting the diagnostic is/ isn't produced for the trigger and the
non-trigger case.

## 5. Finish
Run the **`rask-ship`** gate. The descriptors are the source of truth.
