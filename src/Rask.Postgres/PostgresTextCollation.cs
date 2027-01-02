using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.Postgres;

/// <summary>
///     The SQL that makes the collation the app's language asks for on PostgreSQL: a nondeterministic ICU collation
///     (<c>hu-u-ks-level2</c> for <c>"hu"</c>), so <c>=</c>, a unique index, <c>ORDER BY</c> and <c>LIKE</c> on the text
///     columns ignore case and keep accents apart, in the language's alphabet.
/// </summary>
/// <remarks>
///     <para>
///         <c>LIKE</c> — what EF writes <c>Contains</c>, <c>StartsWith</c> and <c>EndsWith</c> as — refuses a
///         nondeterministic collation before PostgreSQL 18. So the statement first checks the server and stops the
///         migration there with the reason, rather than leaving every search to fail later.
///     </para>
///     <para>
///         <c>IF NOT EXISTS</c>: a later migration running it again changes nothing. A database whose <c>rask_text</c> was
///         made for another language — an app whose language changed —
///         stops the migration with the reason instead of ordering in a language the app no longer speaks.
///     </para>
/// </remarks>
internal static class PostgresTextCollation
{
    /// <summary>The <c>DO</c> block that checks the server and creates the collation, or null when the model needs none.</summary>
    internal static string? CreateFor(IReadOnlyList<MigrationOperation> operations, IModel? model)
    {
        if (model?.FindAnnotation(TextCollation.Annotation)?.Value is not string culture
            || !operations.Any(UsesTheCollation))
        {
            return null;
        }

        var collation = TextCollation.For(culture);
        var locale = collation.IcuLocale;
        var language = locale.Split('-')[0];
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
             DO $rask$
             BEGIN
                 IF current_setting('server_version_num')::int < 180000 THEN
                     RAISE EXCEPTION 'The app orders and compares text in "{culture}" case aside, which PostgreSQL does through a nondeterministic collation, and LIKE (Contains, StartsWith, EndsWith) on one needs PostgreSQL 18 or later; this server is %. Upgrade it.', current_setting('server_version');
                 END IF;
                 IF EXISTS (SELECT 1 FROM pg_collation WHERE oid = to_regcollation('{PostgresTextCollationOptionsExtension.Name}')
                            AND (split_part(colllocale, '-', 1) <> '{language}' OR position('ks-level2' in colllocale) = 0 OR collisdeterministic)) THEN
                     RAISE EXCEPTION 'This database''s {PostgresTextCollationOptionsExtension.Name} collation orders text as % does, and the app''s language is "{culture}" ({locale}): its columns would order in a language the app does not speak. Drop the collation and the columns made with it, or make "{culture}" what it was.', (SELECT colllocale FROM pg_collation WHERE oid = to_regcollation('{PostgresTextCollationOptionsExtension.Name}'));
                 END IF;
                 CREATE COLLATION IF NOT EXISTS {PostgresTextCollationOptionsExtension.Name} (PROVIDER = icu, LOCALE = '{locale}', DETERMINISTIC = false);
             END
             $rask$;
             """);
    }

    private static bool UsesTheCollation(MigrationOperation operation) =>
        operation switch
        {
            CreateTableOperation create => create.Columns.Exists(Collated),
            AddColumnOperation add => Collated(add),
            AlterColumnOperation alter => Collated(alter),
            _ => false,
        };

    private static bool Collated(ColumnOperation column) =>
        string.Equals(column.Collation, PostgresTextCollationOptionsExtension.Name, StringComparison.Ordinal);
}
