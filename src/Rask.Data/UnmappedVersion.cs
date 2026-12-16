using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     A context that maps an aggregate without Rask's model conventions: its <c>Version</c>, the <c>RowVersion</c> every
///     aggregate has, is no type EF Core maps on its own. Refused with the line to add, not EF Core's "could not be mapped".
/// </summary>
/// <remarks>Linked into Rask.SqlServer, which does not reference Rask.Data; internal in both.</remarks>
internal static class UnmappedVersion
{
    private const string Version = "Version";

    /// <summary>
    ///     Runs <paramref name="validate" /> — a provider validator's own <c>Validate</c> — and turns its refusal of an
    ///     aggregate's unmapped <c>Version</c> into one that names the fix.
    /// </summary>
    /// <param name="model">The model being validated.</param>
    /// <param name="validate">The validation.</param>
    /// <exception cref="InvalidOperationException">An aggregate's <c>Version</c> is not mapped.</exception>
    internal static void Validate(IModel model, Action validate)
    {
        try
        {
            validate();
        }
        catch (InvalidOperationException refused) when (Of(model, refused) is { } entity)
        {
            throw new InvalidOperationException(Explained(entity), refused);
        }
    }

    /// <summary>The sentence for the aggregate <paramref name="entity" />, whose <c>Version</c> the context left unmapped.</summary>
    /// <param name="entity">The aggregate's name.</param>
    /// <returns>The sentence, with the lines to add.</returns>
    internal static string Explained(string entity) =>
        $"{entity}.Version is the RowVersion every aggregate has, and this context does not map it: its model skips Rask's " +
        $"conventions. Derive the context from RaskDbContext, or call them yourself:{Environment.NewLine}" +
        $"    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>{Environment.NewLine}" +
        $"        ModelRegistry.ApplyConventions(configurationBuilder);{Environment.NewLine}" +
        "and modelBuilder.ApplyRaskConventions(this) at the end of OnModelCreating.";

    // EF Core's "The property 'Post.Version' could not be mapped because it is of type 'RowVersion'…", for an entity of
    // the model: the name it refused, or null for any other refusal.
    private static string? Of(IModel model, InvalidOperationException refused)
    {
        if (!refused.Message.Contains("'RowVersion'", StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var entity in model.GetEntityTypes())
        {
            var name = entity.DisplayName();
            if (refused.Message.StartsWith($"The property '{name}.{Version}' could not be mapped", StringComparison.Ordinal))
            {
                return name;
            }
        }

        return null;
    }
}
