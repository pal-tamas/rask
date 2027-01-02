using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Reflection.Emit;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Rask.Wasm.Tasks.Tests;

/// <summary>Who has a use for <c>GetSchemaTable()</c> keeps it in the download: whoever names it, and whoever can't be read.</summary>
public sealed class SchemaTableUseTaskTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("rask-schema-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void An_app_that_names_nothing_of_it_has_no_use_for_it()
    {
        var app = Assembled("App", static il =>
        {
            il.Emit(OpCodes.Ldstr, "a text of its own");
            il.Emit(OpCodes.Pop);
        });

        Assert.Equal("", UsedBy(app, Named("Microsoft.Data.Sqlite"), Named("Microsoft.EntityFrameworkCore.Relational"), Named("System.Data.Common")));
    }

    public static TheoryData<string> WaysToUseIt() => ["calls it", "loads a DataTable", "fills by an adapter", "looks it up by its name"];

    [Theory]
    [MemberData(nameof(WaysToUseIt))]
    public void An_app_or_a_library_that_names_it_keeps_it(string way)
    {
        var library = Assembled("Library", il =>
        {
            switch (way)
            {
                case "calls it":
                    il.Emit(OpCodes.Ldnull);
                    il.Emit(OpCodes.Callvirt, typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetSchemaTable))!);
                    break;
                case "loads a DataTable":
                    il.Emit(OpCodes.Newobj, typeof(DataTable).GetConstructor(Type.EmptyTypes)!);
                    break;
                case "fills by an adapter":
                    il.Emit(OpCodes.Ldtoken, typeof(DbDataAdapter));
                    break;
                default:
                    il.Emit(OpCodes.Ldstr, "GetSchemaTable");
                    break;
            }

            il.Emit(OpCodes.Pop);
        });

        Assert.Equal("Library", UsedBy(Assembled("App", static _ => { }), library));
    }

    [Fact]
    public void An_assembly_that_cannot_be_read_keeps_it()
    {
        var broken = Path.Combine(_dir, "Broken.dll");
        File.WriteAllText(broken, "no assembly at all");

        Assert.Equal("Broken", UsedBy(broken));
        Assert.Equal("Gone", UsedBy(Path.Combine(_dir, "Gone.dll")));
    }

    private static string UsedBy(params string[] assemblies)
    {
        var task = new SchemaTableUseTask { Assemblies = [.. assemblies.Select(static path => (ITaskItem)new TaskItem(path))] };
        Assert.True(task.Execute());
        return task.UsedBy;
    }

    // One of those that name it and are no reason for it: they are not even opened.
    private string Named(string name) => Path.Combine(_dir, name + ".dll");

    private string Assembled(string name, Action<ILGenerator> body)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(name), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule(name).DefineType("Code", TypeAttributes.Public);
        var il = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static).GetILGenerator();
        body(il);
        il.Emit(OpCodes.Ret);
        type.CreateType();
        var path = Path.Combine(_dir, name + ".dll");
        assembly.Save(path);
        return path;
    }
}
