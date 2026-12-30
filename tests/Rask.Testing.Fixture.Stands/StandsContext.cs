using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Testing.Fixture.Stands;

/// <summary>The app's own context over this assembly's model.</summary>
public sealed class StandsContext(DbContextOptions<StandsContext> options) : RaskDbContext(options);
