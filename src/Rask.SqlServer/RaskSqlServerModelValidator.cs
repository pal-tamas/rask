using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.SqlServer.Infrastructure.Internal;
using Rask.Data;

namespace Rask.SqlServer;

// SqlServerModelValidator is EF Core's "internal" API, and the one place a provider's model is validated. The provider
// suite maps an optional value object whose members are all optional, so an upgrade that moves it goes red.
#pragma warning disable EF1001

/// <summary>
///     EF Core's SQL Server model validator, which lets an optional value object whose members are all optional be held
///     in its row's columns (<see cref="OptionalComplexValues" />), and refuses a model SQL Server would refuse for its
///     cascading deletes (<see cref="CascadePaths" />).
/// </summary>
/// <remarks>Registered by <see cref="RaskSqlServerOptionsExtension" />, which every <c>UseRaskSqlServer</c> context carries.</remarks>
internal sealed class RaskSqlServerModelValidator(
    ModelValidatorDependencies dependencies, RelationalModelValidatorDependencies relationalDependencies)
    : SqlServerModelValidator(dependencies, relationalDependencies)
{
    // Rask.Data.IReadModel by its name: this package does not reference Rask.Data.
    private const string ReadFace = "Rask.Data.IReadModel";

    /// <inheritdoc />
    /// <remarks>Then refuses the cascading paths SQL Server would refuse as the migration runs (<see cref="CascadePaths" />).</remarks>
    public override void Validate(IModel model, IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger)
    {
        UnmappedVersion.Validate(model, () => base.Validate(model, logger));
        CascadePaths.Refuse(model);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     How exact a decimal is kept is said where it is stored: a read face stores nothing, and one of an entity the context leaves
    ///     out has nobody to say it.
    /// </remarks>
    protected override void ValidateDecimalColumn(IProperty property, IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger)
    {
        if (property.DeclaringType.ContainingEntityType.ClrType.GetInterface(ReadFace) is null)
        {
            base.ValidateDecimalColumn(property, logger);
        }
    }

    protected override void ValidatePropertyMapping(
        IComplexProperty complexProperty, IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger) =>
        OptionalComplexValues.Validate(complexProperty, () => base.ValidatePropertyMapping(complexProperty, logger));
}
#pragma warning restore EF1001
