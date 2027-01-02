<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->
# Rask.Testing.Data

The half of Rask.Testing that needs Rask.Data, so a component-only test project never pulls in EF Core. User.SignIn("ann@x.io", Role.Admin) signs the test in as the app's own user row, written when it is missing — User.Current, the tenant filter and the audit stamps see them. database.Arrange<Period>(…) and database.ArrangeGone<User>(…) set up a state the aggregate itself would never make, one statement straight to the table; Company.IgnoreQueryFilters() reads what the table holds — every tenant, the archived rows too. A test makes its data the way the app does, through the aggregate's own entries. Reference it beside Rask.Testing from the test project of an app that stores data.

## Install

```sh
dotnet add package Rask.Testing.Data
```

The documentation: https://rask.sh/docs/
