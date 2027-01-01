<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->
# Rask.Auth.Client

The browser half of Rask.Auth. Register it and a WebAssembly app gets the same IAuth and IUserProvider a server-rendered one has — register, sign in and sign out are the identical calls, and reading the current user is the identical property. It talks to the app's own /api/auth endpoints over a same-origin cookie, so no token is ever held in JavaScript. Deliberately free of ASP.NET Core Identity and Entity Framework: neither belongs in a trimmed browser publish.

## Install

```sh
dotnet add package Rask.Auth.Client
```

The documentation: https://rask.sh/docs/
