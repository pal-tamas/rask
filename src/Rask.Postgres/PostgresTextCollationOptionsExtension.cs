using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Data;

namespace Rask.Postgres;

/// <summary>
///     Says, to the model a <c>UseRaskPostgres</c> context builds, that its migrations create the text collation of the
///     app's language — a nondeterministic ICU collation, <see cref="Name" /> — so its text columns may use it.
/// </summary>
/// <remarks>
///     <see cref="RaskPostgresMigrationsSqlGenerator" /> writes the <c>CREATE COLLATION</c> before the first table that
///     needs it, and <see cref="PostgresTextTranslatorPlugin" /> writes the string operations PostgreSQL refuses on it. A
///     plain <c>UseNpgsql</c> has neither, and orders by the language's ICU collation alone.
/// </remarks>
/// <param name="culture">The app's language, as a BCP&#160;47 tag.</param>
internal sealed class PostgresTextCollationOptionsExtension(string culture) : IDbContextOptionsExtension, ITextCollationEnforcer, IAppTextCulture
{
    /// <summary>The collation's name in the schema.</summary>
    internal const string Name = "rask_text";

    private DbContextOptionsExtensionInfo? _info;

    public string Collation => Name;

    public string SearchCollation => PostgresSearchCollation.Name;

    public string KeyCollation => "C";

    public string TextCulture { get; } = culture;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    // The string operations PostgreSQL refuses on such a column, written in a form it runs; and every text column in
    // the app's language. EF Core's services builder activates the plugin by reflection without a trimming annotation.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(TextOrderConventionSetPlugin))]
    public void ApplyServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMethodCallTranslatorPlugin, PostgresTextTranslatorPlugin>());
        TextOrderConventionSetPlugin.Register(services);
    }

    public void Validate(IDbContextOptions options)
    {
    }

    /// <summary>Adds the extension for <paramref name="culture" />, replacing an earlier call's.</summary>
    internal static void Add(DbContextOptionsBuilder optionsBuilder, string culture) =>
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(
            optionsBuilder.Options.FindExtension<PostgresTextCollationOptionsExtension>() is { } added
            && string.Equals(added.TextCulture, culture, StringComparison.OrdinalIgnoreCase)
                ? added
                : new PostgresTextCollationOptionsExtension(culture));

    private sealed class ExtensionInfo(PostgresTextCollationOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        private string Culture { get; } = extension.TextCulture;

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => $"using Rask PostgreSQL text collation of {Culture} ";

        // The language is the model's: another one builds another set of internal services, and so another model.
        public override int GetServiceProviderHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Culture);

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) =>
            other is ExtensionInfo info && string.Equals(info.Culture, Culture, StringComparison.OrdinalIgnoreCase);

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["Rask:PostgresTextCollation"] = Culture;
    }
}
