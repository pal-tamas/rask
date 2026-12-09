using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.Coded
{
    /// <summary>A currency kept in code, named as Rask.Values.Currency is: the app's own wins in its namespace.</summary>
    public sealed partial record Currency : Code
    {
        [Display(Name = "Forint")]
        public static readonly Currency Huf = new(1, "HUF");

        [Display(Name = "Euró")]
        public static readonly Currency Eur = new(2, "EUR");

        [Retired]
        [Display(Name = "Fehérorosz rubel")]
        public static readonly Currency Byr = new(3, "BYR");
    }

    /// <summary>A kind of correction, stored as its letter.</summary>
    public sealed partial record Correction : Code<string>
    {
        [Display(Name = "Helyesbítés")]
        public static readonly Correction Amending = new("H");

        [Display(Name = "Önellenőrzés")]
        public static readonly Correction SelfCheck = new("O");
    }

    /// <summary>A transfer in a currency, corrected or not.</summary>
    public sealed class Transfer : Aggregate<int>
    {
        private Transfer() { } // EF materialization

        public Currency Currency { get; private set; } = Currency.Huf;

        public Correction? Correction { get; private set; }

        public int Pieces { get; private set; }

        public static Transfer In(Currency currency, Correction? correction = null) => new() { Currency = currency, Correction = correction };

        public void Tally(int pieces) => Pieces = pieces;

        public void Pay(Currency currency) => Currency = currency;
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
    /// <summary>A currency kept as a row, as an app keeps one before it moves the set into code.</summary>
    public sealed class CurrencyRow : Aggregate<int>
    {
        private CurrencyRow() { } // EF materialization

        public string Name { get; private set; } = "";
    }

    /// <summary>The transfer before: a reference to the currency's row, its correction a letter.</summary>
    public sealed class TabledTransfer : Aggregate<int>
    {
        private TabledTransfer() { } // EF materialization

        public BelongsTo<CurrencyRow> Currency { get; private set; }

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
            modelBuilder.Entity<CurrencyRow>().ToTable("CurrencyRows");
            modelBuilder.Entity<TabledTransfer>().ToTable("Transfers");
            modelBuilder.ApplyRaskConventions();
        }
    }
}
