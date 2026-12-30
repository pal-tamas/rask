using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.Coded
{
    /// <summary>A package type kept in code, one of them retired.</summary>
    public sealed partial record PackageType : Code
    {
        [Display(Name = "Doboz")]
        public static readonly PackageType Box = new(1, "D");

        [Display(Name = "Bag")]
        public static readonly PackageType Bag = new(2, "AB");

        [Retired]
        [Display(Name = "Régi láda")]
        public static readonly PackageType Crate = new(3, "L");
    }

    /// <summary>A kind of correction, stored as its letter.</summary>
    public sealed partial record Correction : Code<string>
    {
        [Display(Name = "Helyesbítés")]
        public static readonly Correction Amending = new("H");

        [Display(Name = "Önellenőrzés")]
        public static readonly Correction SelfCheck = new("O");
    }

    /// <summary>A top-up of a package type, corrected or not.</summary>
    public sealed class TopUp : Aggregate<int>
    {
        private TopUp() { } // EF materialization

        public PackageType PackageType { get; private set; } = PackageType.Box;

        public Correction? Correction { get; private set; }

        public int Pieces { get; private set; }

        public static TopUp In(PackageType packageType, Correction? correction = null) => new() { PackageType = packageType, Correction = correction };

        public void Tally(int pieces) => Pieces = pieces;

        public void Pay(PackageType packageType) => PackageType = packageType;
    }

    /// <summary>The top-up's model under Rask's conventions, its table named as the tabled one's.</summary>
    public sealed class CodedContext(DbContextOptions<CodedContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TopUp>().ToTable("TopUps");
            modelBuilder.ApplyRaskConventions();
        }
    }
}

namespace Rask.Data.Tests.Shapes.CodeTabled
{
    /// <summary>A package type kept as a row, as an app keeps one before it moves the set into code.</summary>
    public sealed class PackageTypeRow : Aggregate<int>
    {
        private PackageTypeRow() { } // EF materialization

        public string Name { get; private set; } = "";
    }

    /// <summary>The top-up before: a reference to the package type's row, its correction a letter.</summary>
    public sealed class TabledTopUp : Aggregate<int>
    {
        private TabledTopUp() { } // EF materialization

        public BelongsTo<PackageTypeRow> PackageType { get; private set; }

        public string? Correction { get; private set; }

        public int Pieces { get; private set; }
    }

    /// <summary>The model before, its tables named as the coded model's.</summary>
    public sealed class TabledContext(DbContextOptions<TabledContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<PackageTypeRow>().ToTable("PackageTypeRows");
            modelBuilder.Entity<TabledTopUp>().ToTable("TopUps");
            modelBuilder.Entity<TabledTopUp>().Property(t => t.Correction).HasMaxLength(1);
            modelBuilder.ApplyRaskConventions();
        }
    }
}
