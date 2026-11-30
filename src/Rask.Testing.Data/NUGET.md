# Rask.Testing.Data

The half of [Rask.Testing](https://www.nuget.org/packages/Rask.Testing) that needs `Rask.Data`, so a test project
that only renders components never pulls in EF Core. Reference it beside `Rask.Testing` from the test project of an
app that stores data.

```bash
dotnet add package Rask.Testing
dotnet add package Rask.Testing.Data
```

## Data the way the app makes it

A test makes its data the way the app does — through the aggregate's own generated entries, with the values the test
cares about written out: `await Supply.Create(acme, SupplyNumber.Create("S-1"), parts)`. There is no second,
test-only way to make an aggregate, so a test exercises the same rules a page does.

## Signed in for the rest of the test: `Test.SignIn`

```csharp
using var ann = Test.SignIn("ann@x.io", roles: ["Admin"], tenant: acme.Id);
```

`Current.UserId`, `Current.IsInRole`, the tenant filter and the audit stamps all see Ann until the scope is disposed.

## A state the aggregate would not make: `database.Arrange` / `database.ArrangeGone`

Setup a test needs and no operation leads to — a legacy row, a user moved to another tenant, a period closed under a
note — written straight to the table, one statement each, the rows written handed back:

```csharp
await database.Arrange<Period>(p => p.Id == id, set => set.SetProperty(p => p.Closed, true));
await database.ArrangeGone<User>(u => u.Id == anna);
```

Every tenant's rows, no filter, no lock, no `UpdatedAt`/`Version` stamp, no live notice — setup, never the write under
test, which goes through the aggregate (`X.UpdateWhere`, `X.DeleteWhere`). RASK187 does not report them.

See the [testing guide](https://github.com/pal-tamas/rask/blob/main/docs/testing.md).
