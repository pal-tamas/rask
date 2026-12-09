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

## Signed in for the rest of the test: `User.SignIn`

```csharp
var ann = User.SignIn("ann@x.io", Role.Admin);
```

Ann is the app's own `User` row — written when it is missing, holding the roles given — signed in with the principal
Rask.Auth issues for it, so `User.Current`, `Current.IsInRole`, the tenant filter and the audit stamps all see her
until the next `User.SignIn`. Only this package has the overload: the app signs in with
`User.SignIn(email, password)`.

## A state the aggregate would not make: `database.Arrange` / `database.ArrangeGone`

Setup a test needs and no operation leads to — a legacy row, a user moved to another tenant, a period closed under a
note — written straight to the table, one statement each, the rows written handed back:

```csharp
await database.Arrange<Period>(p => p.Id == id, set => set.SetProperty(p => p.Closed, true));
await database.ArrangeGone<User>(u => u.Id == anna);
```

Every tenant's rows, no filter, no lock, no `UpdatedAt`/`Version` stamp, no live notice — setup, never the write under
test, which goes through the aggregate (`X.UpdateWhere`, `X.DeleteWhere`). RASK187 does not report them.

## What the table holds: `X.IgnoreQueryFilters()`

```csharp
var rows = await Company.IgnoreQueryFilters().OrderBy(c => c.Name);         // every tenant's, the soft-deleted ones too
var acme = await Company.Where(c => c.Name == name).IgnoreQueryFilters().Single();
```

Every filter lifted, untracked — Rails' `unscoped`, Laravel's `withoutGlobalScopes()` — for the check after a write.
Only a project referencing this package has it; the app's own code does not. The test's tenant is set once:
`TestDatabase.Start<AppDbContext>(tenant: acme)`, `database.InTenant(globex)`.

See the [testing guide](https://github.com/pal-tamas/rask/blob/main/docs/testing.md).
