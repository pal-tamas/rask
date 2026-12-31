// EF1001: IQueryCompiler is EF Core's own, in its Internal namespace; RangeQueryCompiler replaces it.
#pragma warning disable EF1001

using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.Internal;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Data;

/// <summary>
///     Registers <see cref="ValueObjectMemberTranslator" />, so a query reads a value object's one value from its column,
///     and <see cref="OptionalComplexValueValidator" />, so an optional value object whose members are all optional is held
///     in its row's columns whatever the provider — and, on SQLite, <see cref="LowerGuidTypeMapping" /> with
///     <see cref="SqliteGuidTextConvention" />, so every <see cref="Guid" /> is kept as one lower-case text.
/// </summary>
/// <remarks>
///     Registered whatever the provider: EF Core applies the extensions in no set order, and only a relational
///     provider ever asks for a member translator.
/// </remarks>
internal sealed class ValueObjectQueryOptionsExtension : IDbContextOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    /// <summary>Adds the extension to <paramref name="optionsBuilder" />, once.</summary>
    internal static void Add(DbContextOptionsBuilder optionsBuilder)
    {
        if (optionsBuilder.Options.FindExtension<ValueObjectQueryOptionsExtension>() is null)
        {
            ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(new ValueObjectQueryOptionsExtension());
        }
    }

    // EF Core's services builder activates the plugin by reflection without a trimming annotation, so its constructor
    // is kept here.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(ValueObjectMemberTranslator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(MomentDayTranslator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(UtcMomentConventionSetPlugin))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(SqliteGuidTextConventionSetPlugin))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(LowerGuidTypeMappingPlugin))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(CodeNames.Translator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RangeQueryCompiler))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RelationalModelUpFront))]
    public void ApplyServices(IServiceCollection services)
    {
        // The moment's day first: it refuses a part of the time read off a UTC moment's .Value, which the other reads.
        // On SQLite every Guid is lower-case text, in the rows, the parameters and the literals, its columns marked so
        // the first migration after the change lowers an existing database's rows.
        new EntityFrameworkRelationalServicesBuilder(services)
            .TryAdd<IMemberTranslatorPlugin, MomentDayTranslator>()
            .TryAdd<IMemberTranslatorPlugin, ValueObjectMemberTranslator>()
            .TryAdd<IConventionSetPlugin, UtcMomentConventionSetPlugin>()
            .TryAdd<IConventionSetPlugin, SqliteGuidTextConventionSetPlugin>()
            .TryAdd<IRelationalTypeMappingSourcePlugin, LowerGuidTypeMappingPlugin>()
            // X.UpdateWhere moves each row's Version on in its statement: RowVersion.Next() is "Version" + 1.
            .TryAdd<IMethodCallTranslatorPlugin, RowVersionTranslatorPlugin>()
            .TryAdd<IMethodCallTranslatorPlugin, CodeNames.Translator>();

        // `f.Vehicle == vehicleId` compares the reference's column.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(BelongsToQueryRewrite.Instance));

        // `f.Vehicle.Refund!.Contains(f.At)` compares the range's two columns, and `report.Period.Contains(f.At)` hands
        // the period's two ends: the compiler reads the range before EF Core makes parameters of what the query was handed.
        services.Replace(ServiceDescriptor.Scoped<IQueryCompiler, RangeQueryCompiler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(RangeQueryRewrite.Instance));

        // An optional value object whose members are all optional, on a provider Rask does not configure.
        OptionalComplexValueValidator.Register(services);

        // The relational model is built with the model, not raced for by the first saves and queries (RelationalModelUpFront).
        RelationalModelUpFront.Register(services);
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["Rask:ValueObjectQuery"] = "1";
    }
}
