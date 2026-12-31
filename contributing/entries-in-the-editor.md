# `<RaskEntries>Used</RaskEntries>`: what it does in the editor

Off by default. `All` gives every component every chain entry, as before; `Used` gives a component the entries its own
code names, which in a large app (Rask.Site: a thousand components) takes the generated code from 276 MB to under 1 MB.

What changes for a person typing, as Roslyn's completion service shows it (`tests/Rask.Generators.Editor.Tests`):

- A name typed for the first time is offered as the type, as always.
- Its steps (`Card.Title(…)`) are offered once the generator has run on the new text, a moment after the name is written. Before
  that `Card.` offers the type's own members. A component that already names `Card` anywhere has the steps at once.
- A chain in code another generator writes into a component is not read: name the component in the class's own code too (RASK397).

Rider completes with its own engine, which a test cannot ask. Try it in an app with `Used` and a component `Card`:
type `Card.` at once, then again a moment later, and report how long the steps took to come.
