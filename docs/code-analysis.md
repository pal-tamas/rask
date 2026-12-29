# Strict mode: `<RaskStrict>`

`<RaskStrict>` is a quality gate made only of what the .NET SDK and Rask already ship. A new app has it: `rask new` writes `<RaskStrict>errors</RaskStrict>` into its `Directory.Build.props`, and every template builds
clean under it. It belongs there, not in a csproj, so the test projects get it too:

```xml
<!-- Directory.Build.props, beside the .slnx -->
<Project>
  <PropertyGroup>
    <RaskStrict>warnings</RaskStrict>   <!-- day one; `errors` once the list is worked down -->
  </PropertyGroup>
</Project>
```

| | `warnings` | `errors` (or `true`) |
|---|---|---|
| `Nullable` `enable` (overrides a project's own `disable`) | ✓ | ✓ |
| .NET analyzers at `AnalysisLevel` `latest-recommended` (unless the app set a level) | ✓ | ✓ |
| `EnforceCodeStyleInBuild`: the `.editorconfig`'s IDE rules report in `dotnet build` | ✓ | ✓ |
| A documentation file, so IDE0005 (an unused `using`) runs in the build; CS1591 (no XML comment) stays off | ✓ | ✓ |
| [RASK116](diagnostics.md#rask116), a test named as a sentence, in every `*.Tests` / `IsTestProject` project | ✓ | ✓ |
| The domain rules, suggestions until strict: [RASK140](diagnostics.md#rask140) (the machine's clock in an aggregate, entity or value object — quick-fix to `Clock`), [RASK141](diagnostics.md#rask141) (`Current.Service<T>()` there), [RASK142](diagnostics.md#rask142) (`Task.WhenAll` over database work in `Db.Transaction`), [RASK143](diagnostics.md#rask143) (`[Key]` on an entity) | ✓ | ✓ |
| Off: CA1716 (a Visual Basic keyword such as `Shared` in a name), and CA1707 (underscores) in a test project | ✓ | ✓ |
| `TreatWarningsAsErrors`: every warning above, and Rask's own RASK warnings, fail the build | | ✓ |
| …except a NuGet audit finding (NU1901–NU1904, a dependency with a known vulnerability), which stays a warning — appended to the app's own `WarningsNotAsErrors` | | ✓ |
| …and a dependency's trim or AOT summary at publish (IL2104, IL3053: the app cannot fix a package's code); the app's own trim warnings (IL2026, IL3050, …) still fail | | ✓ |

Unset or `false` changes nothing; any other word stops the build and names the two levels. Start at `warnings`: the
build stays green and the list shows up in the IDE and in `dotnet build`. Move to `errors` once it is empty. A project
that is not ready yet sets `<RaskStrict>false</RaskStrict>` in its own csproj, which wins over the
`Directory.Build.props`. Write the switch in `Directory.Build.props` rather than a csproj: the documentation file is
settled before a csproj is read, so in a csproj alone IDE0005 reports only in the editor. Code a tool writes for you —
EF Core's `Migrations/` — is marked generated in the `.editorconfig` `rask new` writes (`[Migrations/**.cs]`,
`generated_code = true`), so the rules leave it alone; an older app adds that section too.

What it looks like in an app that turned nullable off and never ran the analyzers:

```csharp
public string Customer(int id) { string name = null; return name; }
// unset:    builds clean
// warnings: warning CS8600: Converting null literal or possible null value to non-nullable type.
// errors:   error CS8600: …  — the build stops
```

```csharp
[Fact] public void AddItem() { … }                     // ⚠ RASK116: 'AddItem' does not read as a sentence: fewer than three words
[Fact] public void Add_puts_the_item_in_the_cart() { … } // reads as what it proves
```

The formatting and style rules come from the app's `.editorconfig`, never from MSBuild: `rask new` writes one into every
app (`.editorconfig` at the root), and an app made before it copies that file from a fresh `rask new` app.
