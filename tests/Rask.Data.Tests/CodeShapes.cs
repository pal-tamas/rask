using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.Coded
{
    /// <summary>A fuel type kept in code, one of them retired.</summary>
    public sealed partial record FuelType : Code
    {
        [Display(Name = "Gázolaj")]
        public static readonly FuelType Diesel = new(1, "D");

        [Display(Name = "AdBlue")]
        public static readonly FuelType AdBlue = new(2, "AB");

        [Retired]
        [Display(Name = "Ólmozott benzin")]
        public static readonly FuelType Leaded = new(3, "L");
    }

    /// <summary>A kind of correction, stored as its letter.</summary>
    public sealed partial record Correction : Code<string>
    {
        [Display(Name = "Helyesbítés")]
        public static readonly Correction Amending = new("H");

        [Display(Name = "Önellenőrzés")]
        public static readonly Correction SelfCheck = new("O");
    }

    /// <summary>A transfer of a fuel type, corrected or not.</summary>
    public sealed class Transfer : Aggregate<int>
    {
        private Transfer() { } // EF materialization

        public FuelType FuelType { get; private set; } = FuelType.Diesel;

        public Correction? Correction { get; private set; }

        public int Pieces { get; private set; }

        public static Transfer In(FuelType fuelType, Correction? correction = null) => new() { FuelType = fuelType, Correction = correction };

        public void Tally(int pieces) => Pieces = pieces;

        public void Pay(FuelType fuelType) => FuelType = fuelType;
    }

    /// <summary>The transfer's model under Rask's conventions, its table named as the tabled one's.</summary>
    public sealed class CodedContext(DbContextOptions<CodedContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Transfer>().ToTable("Transfers");
            modelBuilder.ApplyRaskConventions();
        }
    }
}

namespace Rask.Data.Tests.Shapes.CodeTabled
{
    /// <summary>A fuel type kept as a row, as an app keeps one before it moves the set into code.</summary>
    public sealed class FuelTypeRow : Aggregate<int>
    {
        private FuelTypeRow() { } // EF materialization

        public string Name { get; private set; } = "";
    }

    /// <summary>The transfer before: a reference to the fuel type's row, its correction a letter.</summary>
    public sealed class TabledTransfer : Aggregate<int>
    {
        private TabledTransfer() { } // EF materialization

        public BelongsTo<FuelTypeRow> FuelType { get; private set; }

        [MaxLength(1)]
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
            modelBuilder.Entity<FuelTypeRow>().ToTable("FuelTypeRows");
            modelBuilder.Entity<TabledTransfer>().ToTable("Transfers");
            modelBuilder.ApplyRaskConventions();
        }
    }
}
