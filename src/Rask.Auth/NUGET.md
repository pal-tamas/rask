<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Auth

Register, sign in and sign out for a Rask app, on by default. Accounts are the app's own User aggregate (PBKDF2 or bcrypt password hashing, passkeys beside the password, one revocable session row per signed-in device, sign-in throttling) and are exposed through Rask's own host-neutral surface — the same IUserProvider, Authorize component and [Authorize] routes work unchanged on the Server and WebAssembly hosts. rask new writes the /login, /register, /logout and /devices pages into the app, and the matching /api/auth endpoints serve the same flows over HTTP. Email confirmation and password reset go out through the app's own mail queue, with /confirm-email, /forgot-password and /reset-password pages scaffolded to match. The first account to register becomes the admin.

Signing in at another service: a company's Keycloak or Entra, Auth0, Cognito, Google. The service asks who it is; the session afterwards is the app's own cookie.

```cs
// Program.cs
builder.Services.AddAuthentication().AddOpenIdConnect(o =>
{
    o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    o.Authority = "https://login.example.com/realms/shop";
    o.ClientId = "shop";
    o.ClientSecret = builder.Configuration["Login:ClientSecret"];
    o.ResponseType = "code";
    o.TokenValidationParameters.NameClaimType = "preferred_username";
    o.TokenValidationParameters.RoleClaimType = "roles";
});

app.MapGet("/login", (string? returnUrl) => Results.Challenge(
    new() { RedirectUri = returnUrl ?? "/" }, [OpenIdConnectDefaults.AuthenticationScheme]));
app.MapPost("/logout", () => Results.SignOut(
    new() { RedirectUri = "/" }, [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
```

Add the service's scheme and sign in through the cookie Rask has. The package is ASP.NET's own, `Microsoft.AspNetCore.Authentication.OpenIdConnect`.

| Service | Its name claim, its role claim |
|---|---|
| Keycloak | `preferred_username`, `roles` with the scope `roles` |
| Auth0 | `name`, a claim an Action of yours adds |
| AWS Cognito | `cognito:username`, `cognito:groups` |
| Duende IdentityServer | `name`, `role` with a scope that carries it |

Say that this address is your sign-in page, `"Rask": { "Server": { "SignInPath": "/login" } }`, so that an open page goes there too. Nothing else changes: `[Authorize]` sends a visitor to `/login`, which sends them on, and the roles are the ones the service says. Keep the secret in the environment. How an open page learns that somebody's rights changed there is on [who a live page belongs to](https://rask.sh/docs/live-user/).

## The common mistake

A second `AddCookie()`. The cookie is there and Rask sets it up, so yours changes nothing; what [Rask:Auth](https://rask.sh/docs/authentication/#settings) does not say goes into `services.Configure<CookieAuthenticationOptions>(…)`.

## Install

```sh
dotnet add package Rask.Auth
```

The whole guide: https://rask.sh/docs/authentication-providers/
