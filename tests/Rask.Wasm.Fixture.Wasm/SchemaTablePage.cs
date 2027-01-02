using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>
///     Calls the one method of SQLite's reader that the publish leaves out of the download where no code names it, the only way that is left: by reflection, under a
///     name put together as it runs. A query beside it goes on working.
/// </summary>
[Route("/schema-table")]
public sealed partial class SchemaTablePage : Component
{
    private readonly string _said = Ask();

    protected override Component? Render() => P.Id("schema-table")[_said];

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "What a trimmed app answers to exactly this is the question.")]
    private static string Ask()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "select 7 as seven";
        using var reader = command.ExecuteReader();
        reader.Read();
        try
        {
            reader.GetType().GetMethods().First(static method => method.Name.EndsWith("SchemaTable", StringComparison.Ordinal)).Invoke(reader, null);
            return "answered";
        }
        catch (TargetInvocationException thrown)
        {
            return $"{thrown.InnerException!.GetType().Name}: {thrown.InnerException.Message} | {reader.GetInt32(0)}";
        }
    }
}
