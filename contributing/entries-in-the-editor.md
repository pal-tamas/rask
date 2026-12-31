# Entries in the editor

A component is given the chain entries its own code names (`ComponentFactoryGenerator.EntryUse.cs`), so the name
you type for the first time is the type until the generator has run on it, and the entry after. What Roslyn's
completion shows in both moments is pinned by `tests/Rask.Generators.Editor.Tests/EntryCompletionTests.cs`. Rider
completes with its own engine, which a test cannot ask, so try it by hand, in an app with a component `Card`:

1. In a component's `Render`, type `Car` and look at the list: `Card` is there, as the type.
2. Finish `Card` and type `.` at once. Note whether the list shows its steps (`Note(`) or only the type's members.
3. Wait a moment, delete the `.` and type it again: the steps are there.
4. Name `Card` in another part of the same component, or any component that has named it before: step 2 shows the steps at once.
5. Type `Card.` where the line does not compile yet (`var typing = Card.`): the steps still come.
6. Report what step 2 showed and how long step 3 took.
