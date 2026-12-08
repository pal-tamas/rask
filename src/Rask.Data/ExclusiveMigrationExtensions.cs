using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>A migration no older version of the app may run beside: <c>b.Exclusive("…")</c>.</summary>
public static class ExclusiveMigrationExtensions
{
    /// <summary>
    ///     Marks the migration exclusive: <c>rask deploy</c> stops the old version before the new one applies it, instead of
    ///     running both side by side, and <c>rask db pending</c> says so.
    /// </summary>
    /// <param name="migrationBuilder">The migration's <c>Up</c> builder.</param>
    /// <param name="why">What the migration changes that an older version would misread — shown in the migration's SQL.</param>
    /// <remarks>
    ///     <para>
    ///         For a migration that changes what rows hold, so an instance still on the old code would misread or go on
    ///         writing the old form: a value moved to another column, a code renamed in every row. A migration Rask writes such
    ///         a change into itself — a key rebuilt, Guids rewritten, numbers turned into Guids — is exclusive already.
    ///     </para>
    ///     <para>
    ///         It adds a comment to the migration's SQL and changes nothing in the database. Where it stands in <c>Up</c> does
    ///         not matter. With plain <c>dotnet ef</c>, stop the old instances yourself first.
    ///     </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// protected override void Up(MigrationBuilder b)
    /// {
    ///     b.Exclusive("prices move from Price to the Prices table");
    ///     b.CreateTable(/* …what `rask db add` wrote… */);
    ///     b.Data(async () =&gt; await Product.UpdateEach(_ =&gt; true, p =&gt; p.MovePrice()));
    /// }
    /// </code>
    /// </example>
    public static void Exclusive(this MigrationBuilder migrationBuilder, string why)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(why);

        // One line: a line break would end the comment and run the rest as SQL.
        var line = string.Join(' ', why.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        migrationBuilder.Operations.Add(new SqlOperation { Sql = ExclusiveMigrations.Prefix + ": " + line });
    }
}
