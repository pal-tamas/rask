using Microsoft.EntityFrameworkCore;
using Todos;

namespace Rask.Site.Home;

public sealed class TodosDb(DbContextOptions<TodosDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Todo>();
        base.OnModelCreating(modelBuilder);
    }
}
