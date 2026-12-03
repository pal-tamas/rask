using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Testing.Fixture.LocalApp;

/// <summary>
///     A context of the app's own, which gets a generated design-time factory: its tests build it as <c>dotnet ef</c>
///     does, and its model compares text in the language appsettings.json names.
/// </summary>
public sealed class LocalDb(DbContextOptions<LocalDb> options) : RaskDbContext(options);
