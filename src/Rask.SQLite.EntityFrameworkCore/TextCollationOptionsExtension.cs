using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Data;

namespace Rask.SQLite;

/// <summary>
///     Says, to the model a <c>UseRaskSqlite</c> context builds, that every connection it opens registers the text
///     collation of the app's language — so its text columns are created with it, and its keys <c>BINARY</c>.
/// </summary>
/// <remarks>
///     Its one service, <see cref="SqliteCollationInterceptor" />, does the registering on each open, from the annotation
///     the model then carries. <c>UseRaskSqlite</c> adds it, and so does <c>UseRaskFullTextSearch</c> on a browser's plain
///     <c>UseSqlite</c>; a <c>UseSqlite</c> with neither keeps its columns as they are.
/// </remarks>
/// <param name="culture">The app's language, as a BCP&#160;47 tag.</param>
internal sealed class TextCollationOptionsExtension(string culture) : IDbContextOptionsExtension, ITextCollationEnforcer, IAppTextCulture
{
    private DbContextOptionsExtensionInfo? _info;

    public string Collation => SqliteCollations.TextOrder;

    public string SearchCollation => SqliteCollations.SearchOrder;

    // An id compares byte for byte, as on every other database: a key in another case is another key.
    public string KeyCollation => "BINARY";

    public string TextCulture { get; } = culture;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    // EF Core's services builder activates the translator by reflection without a trimming annotation.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors, typeof(MomentDayTranslator))]
    [System.Diagnostics.CodeAnalysis.DynamicDependency(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors, typeof(TextOrderConventionSetPlugin))]
    public void ApplyServices(IServiceCollection services)
    {
        // Every text column in the app's language.
        TextOrderConventionSetPlugin.Register(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(SqliteCollationInterceptor.Instance));

        // `f.Vehicle == vehicleId` compares the reference's column, as RaskDbContext's own extension makes it.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(ReferencesQueryRewrite.Instance));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMethodCallTranslatorPlugin, SqliteSearchTranslatorPlugin>());

        // A moment's day on the wall calendar, read in a query off a column that keeps it as UTC (MomentDayTranslator).
        services.TryAddScoped<IMomentDays, SqliteMomentDays>();
        // RaskDbContext adds the same translator (ValueObjectQueryOptionsExtension); it is added here too for a context
        // that is not one, and TryAdd keeps a single registration.
        new EntityFrameworkRelationalServicesBuilder(services).TryAdd<IMemberTranslatorPlugin, MomentDayTranslator>();
    }

    public void Validate(IDbContextOptions options)
    {
    }

    /// <summary>
    ///     Adds the extension for <paramref name="culture" /> to <paramref name="optionsBuilder" />, once however often it
    ///     is called; a call naming no language keeps the one an earlier call named, or else takes the app's.
    /// </summary>
    internal static void Add(DbContextOptionsBuilder optionsBuilder, string? culture)
    {
        var added = optionsBuilder.Options.FindExtension<TextCollationOptionsExtension>();
        var language = culture ?? added?.TextCulture ?? AppLanguage.Of(services: null);
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(
            added is not null && string.Equals(added.TextCulture, language, StringComparison.OrdinalIgnoreCase)
                ? added
                : new TextCollationOptionsExtension(language));
    }

    private sealed class ExtensionInfo(TextCollationOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        private string Culture { get; } = extension.TextCulture;

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => $"using Rask SQLite text collation of {Culture} ";

        // The language is the model's: another one builds another set of internal services, and so another model.
        public override int GetServiceProviderHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Culture);

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) =>
            other is ExtensionInfo info && string.Equals(info.Culture, Culture, StringComparison.OrdinalIgnoreCase);

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["Rask:SqliteTextCollation"] = Culture;
    }
}
