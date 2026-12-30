using System.Linq;
using System.Text;

namespace Rask.Batteries.Generators;

public sealed partial class ModelInputGenerator
{
    private const string TaskFqn = "global::System.Threading.Tasks.Task";

    private const string TokenFqn = "global::System.Threading.CancellationToken";

    private const string WritesFqn = "global::Rask.Data.GeneratedModelWrites";

    private const string DbParameter = "global::Microsoft.EntityFrameworkCore.DbContext? db = null, ";

    private const string DbDoc = "        /// <param name=\"db\">The context to work in, or <c>null</c> to open one. A given context is only STAGED — the caller saves it — and is not disposed.</param>";

    private const string NotFoundDoc = "        /// <exception cref=\"global::Rask.NotFound\">No row has the id.</exception>";

    private const string ConflictDoc = "        /// <exception cref=\"global::Rask.Stale\">The row was saved by someone else since it was read.</exception>";

    private const string VersionDoc = "        /// <param name=\"version\">The version last read, to refuse a write to a row saved since; <c>null</c> skips the check.</param>";

    // ---- the members on the entity ----
    // Every write ends in an optional `db`, a context to join instead of opening one.
    private static void AppendWrites(StringBuilder s, Entity entity, bool loadsById)
    {
        var entityType = entity.FullyQualifiedName;
        var idType = entity.IdTypeName!;
        s.Append("/// <summary>The writes Rask generates for <see cref=\"").Append(entityType).AppendLine("\" />.</summary>");
        // Partial: `X.Update(id, request)` stands beside `X.Update(id, x => …)` (OperationGenerator.RequestEntries.cs).
        s.Append(entity.Accessibility).Append(" static partial class ").Append(entity.Name).AppendLine(ExtensionsSuffix);
        s.AppendLine("{");

        s.Append("    extension(").Append(entityType).AppendLine(")");
        s.AppendLine("    {");
        AppendApplyUpdate(s, entity, idType);
        AppendDelete(s, entity, idType);
        AppendFind(s, entity, idType);
        foreach (var key in entity.UniqueKeys)
        {
            AppendUniqueKeyWrites(s, entity, key);
        }

        s.AppendLine("    }");
        s.AppendLine();

        // `product.Save()` and `product.Delete()` are not written here: they need no id type, so they are Rask.Data's own,
        // one generic block over every aggregate (ModelSet).
        if (loadsById)
        {
            AppendLoad(s, entity);
        }
    }

    // `await id.Load(version, forUpdate: true)` on a typed id one root alone is keyed by: the aggregate loaded whole
    // inside a static operation that writes it, its row locked first when asked.
    private static void AppendLoad(StringBuilder s, Entity entity)
    {
        var entityType = entity.FullyQualifiedName;
        s.Append("    extension(").Append(entity.IdTypeName!.TrimEnd('?')).AppendLine(" id)");
        s.AppendLine("    {");
        s.Append("        /// <summary>Loads the <see cref=\"").Append(entityType)
            .AppendLine("\" /> with this id, whole — its row locked first, to the end of the Db.Transaction, when <paramref name=\"forUpdate\" /> is true.</summary>");
        if (entity.Versioned)
        {
            s.AppendLine("        /// <param name=\"version\">The version the caller read, refused when it has moved on; <c>null</c> asks none.</param>");
        }

        s.AppendLine("        /// <param name=\"forUpdate\">Locks its row first, so nobody changes it before this transaction has.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load.</param>");
        s.AppendLine("        /// <returns>The aggregate and its children.</returns>");
        s.AppendLine(NotFoundDoc);
        if (entity.Versioned)
        {
            s.AppendLine(ConflictDoc);
        }

        s.AppendLine("        /// <exception cref=\"global::System.InvalidOperationException\"><paramref name=\"forUpdate\" /> outside a Db.Transaction.</exception>");
        s.Append("        public ").Append(TaskFqn).Append('<').Append(entityType).Append("> Load(")
            .Append(entity.Versioned ? "global::Rask.Values.RowVersion? version = null, " : "")
            .Append("bool forUpdate = false, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".Load<").Append(entityType).Append(">(id!, ")
            .Append(entity.Versioned ? "version" : "null").AppendLine(", forUpdate, cancellationToken);");
        s.AppendLine("    }");
    }

    // The write with no form behind it: `Product.Update(id, p => p.ShippedAt = now)`, and its awaited twin for a change
    // that reads first: `Supply.Update(id, async s => await s.Distribute(…), version: m.Version)`.
    private static void AppendApplyUpdate(StringBuilder s, Entity entity, string idType)
    {
        AppendApplyUpdate(s, entity, idType, "global::System.Action<" + entity.FullyQualifiedName + ">",
            "Sets the new values on the loaded row.");
        AppendApplyUpdate(s, entity, idType, "global::System.Func<" + entity.FullyQualifiedName + ", " + TaskFqn + ">",
            "Changes the loaded row; it may await reads of its own.");
    }

    private static void AppendApplyUpdate(StringBuilder s, Entity entity, string idType, string applyType, string applyDoc)
    {
        var entityType = entity.FullyQualifiedName;
        s.Append("        /// <summary>Loads the stored <see cref=\"").Append(entityType)
            .AppendLine("\" /> with <paramref name=\"id\" />, applies <paramref name=\"apply\" /> and saves — only the values that changed.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the row to update.</param>");
        s.Append("        /// <param name=\"apply\">").Append(applyDoc).AppendLine("</param>");
        if (entity.Versioned)
        {
            s.AppendLine(VersionDoc);
        }

        s.AppendLine(DbDoc);
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load and the save.</param>");
        s.AppendLine("        /// <returns>The updated entity.</returns>");
        s.AppendLine(NotFoundDoc);
        if (entity.Versioned)
        {
            s.AppendLine(ConflictDoc);
        }

        s.Append("        public static ").Append(TaskFqn).Append('<').Append(entityType).Append("> Update(")
            .Append(idType).Append(" id, ").Append(applyType).Append(" apply, ");
        if (entity.Versioned)
        {
            s.Append("global::Rask.Values.RowVersion? version = null, ");
        }

        s.Append(DbParameter).Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".Update<").Append(entityType).Append(">(id!, ")
            .Append(entity.Versioned ? "version" : "null").AppendLine(", apply, db, cancellationToken);");
        s.AppendLine();
    }

    // An aggregate that declares no public Delete() is cancelled or archived through its own methods, so a delete it
    // cannot be asked for is one nobody can call by mistake. The delete calls that Delete() — the app's — first.
    private static void AppendDelete(StringBuilder s, Entity entity, string idType)
    {
        var entityType = entity.FullyQualifiedName;
        var deleteMark = s.Length;
        s.Append("        /// <summary>Deletes the stored <see cref=\"").Append(entityType)
            .AppendLine("\" /> with <paramref name=\"id\" />, through the interceptors.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the row to delete.</param>");
        if (entity.Versioned)
        {
            s.AppendLine(VersionDoc);
        }

        s.AppendLine(DbDoc);
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load and the save.</param>");
        s.AppendLine(NotFoundDoc);
        s.Append("        public static ").Append(TaskFqn).Append(" Delete(").Append(idType).Append(" id, ");
        if (entity.Versioned)
        {
            s.Append("global::Rask.Values.RowVersion? version = null, ");
        }

        s.Append(DbParameter).Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".Delete<").Append(entityType).Append(">(id!, ")
            .Append(entity.Versioned ? "version" : "null").Append(", ").Append(OperationGenerator.OwnDelete).AppendLine(", db, cancellationToken);");
        s.AppendLine();
        Keep(s, entity.Deletable, deleteMark);
    }

    // The aggregate itself, to call its methods and `Save()`: detached, its snapshot remembered, so no `db:` — a
    // query by key, not EF's Find, so a another tenant's row is not found here either. `Find` throws
    // Rask's NotFound for an id no row has; `FindOrDefault` hands back null, for "maybe".
    private static void AppendFind(StringBuilder s, Entity entity, string idType)
    {
        var entityType = entity.FullyQualifiedName;
        s.Append("        /// <summary>Loads the <see cref=\"").Append(entityType)
            .AppendLine("\" /> with <paramref name=\"id\" />, whole, an archived one too, to change through its methods and <c>Save()</c>.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load.</param>");
        s.AppendLine("        /// <returns>The aggregate and its children.</returns>");
        s.AppendLine(NotFoundDoc);
        s.Append("        public static ").Append(TaskFqn).Append('<').Append(entityType).Append("> Find(")
            .Append(idType).Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".Find<").Append(entityType)
            .AppendLine(">(id!, cancellationToken);");
        s.AppendLine();

        s.Append("        /// <summary>Loads the <see cref=\"").Append(entityType)
            .AppendLine("\" /> with <paramref name=\"id\" />, whole, as <c>Find</c> does — or <c>null</c> when no row has that id.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load.</param>");
        s.AppendLine("        /// <returns>The aggregate and its children, or <c>null</c> when none has that id.</returns>");
        s.Append("        public static ").Append(TaskFqn).Append('<').Append(entityType).Append("?> FindOrDefault(")
            .Append(idType).Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".FindOrDefault<").Append(entityType)
            .AppendLine(">(id!, cancellationToken);");
        s.AppendLine();

        if (!entity.Versioned)
        {
            return;
        }

        // The form's version: a row saved since the form was filled is refused here, before anything is changed.
        s.Append("        /// <summary>Loads the <see cref=\"").Append(entityType)
            .AppendLine("\" /> with <paramref name=\"id\" />, whole — refused when it is no longer at <paramref name=\"version\" />, the one the form was filled from.</summary>");
        s.AppendLine("        /// <param name=\"id\">The id of the aggregate.</param>");
        s.AppendLine("        /// <param name=\"version\">The version the form was filled from.</param>");
        s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the load.</param>");
        s.AppendLine("        /// <returns>The aggregate and its children.</returns>");
        s.AppendLine(NotFoundDoc);
        s.AppendLine(ConflictDoc);
        s.Append("        public static ").Append(TaskFqn).Append('<').Append(entityType).Append("> Find(")
            .Append(idType).Append(" id, global::Rask.Values.RowVersion version, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(WritesFqn).Append(".Find<").Append(entityType)
            .AppendLine(">(id!, version, cancellationToken);");
        s.AppendLine();
    }

    // `Supply.CreateOrUpdate(source, externalId, create: () => Create(item), update: s => s.Take(item))` for a unique key:
    // one overload for each shape of the factory (built, or awaited) and of the change (a step, or one that awaits) — and
    // `Obu.FindOrCreate(number, create: () => Obu.Create(number, vehicle))`, the same without the change.
    private static void AppendUniqueKeyWrites(StringBuilder s, Entity entity, UniqueKey key)
    {
        var entityType = entity.FullyQualifiedName;
        string[] creates = ["global::System.Func<" + entityType + ">", "global::System.Func<" + TaskFqn + "<" + entityType + ">>"];
        string[] updates = ["global::System.Action<" + entityType + ">", "global::System.Func<" + entityType + ", " + TaskFqn + ">"];
        var columns = string.Join(", ", key.Columns.Select(static c => c.Property));

        foreach (var create in creates)
        {
            foreach (var update in updates)
            {
                s.Append("        /// <summary>Finds the <see cref=\"").Append(entityType).Append("\" /> by its unique key (").Append(columns)
                    .AppendLine(") and changes it through <paramref name=\"update\" />, or saves the new one <paramref name=\"create\" /> builds when none has it — one aggregate, one save.</summary>");
                AppendKeyDocs(s, key);
                s.AppendLine("        /// <param name=\"update\">Changes the stored one, through the aggregate's own method; also run on the row that won when another caller created it first.</param>");
                s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the read and the save.</param>");
                s.AppendLine("        /// <returns>The aggregate as saved, and whether it was created.</returns>");
                AppendKeyWrite(s, entityType, key, "CreateOrUpdate", create + " create, " + update + " update", "create, update");
            }
        }

        foreach (var create in creates)
        {
            s.Append("        /// <summary>The <see cref=\"").Append(entityType).Append("\" /> with this unique key (").Append(columns)
                .AppendLine("), as it is stored — or, when none has it, the new one <paramref name=\"create\" /> builds, saved; a caller that loses the race to create it is handed the row that won.</summary>");
            AppendKeyDocs(s, key);
            s.AppendLine("        /// <param name=\"cancellationToken\">Cancels the read and the save.</param>");
            s.AppendLine("        /// <returns>The aggregate found or saved, and whether it was created.</returns>");
            AppendKeyWrite(s, entityType, key, "FindOrCreate", create + " create", "create");
        }
    }

    private static void AppendKeyDocs(StringBuilder s, UniqueKey key)
    {
        foreach (var column in key.Columns)
        {
            s.Append("        /// <param name=\"").Append(column.Parameter.TrimStart('@')).Append("\">The ").Append(column.Property)
                .AppendLine(" the key holds.</param>");
        }

        s.AppendLine("        /// <param name=\"create\">Builds the new one, through the aggregate's factory; not called when one has the key.</param>");
    }

    private static void AppendKeyWrite(StringBuilder s, string entityType, UniqueKey key, string write, string parameters, string arguments)
    {
        s.Append("        public static ").Append(TaskFqn).Append("<(").Append(entityType).Append(" Row, bool Created)> ")
            .Append(write).Append(key.By).Append('(');
        foreach (var column in key.Columns)
        {
            s.Append(column.Type).Append(' ').Append(column.Parameter).Append(", ");
        }

        s.Append(parameters).Append(", ").Append(TokenFqn).AppendLine(" cancellationToken = default)");
        s.AppendLine("        {");
        foreach (var column in key.Columns.Where(static c => c.IsReference))
        {
            s.Append("            global::System.ArgumentNullException.ThrowIfNull(").Append(column.Parameter).AppendLine(");");
        }

        var match = "__row => " + string.Join(" && ", key.Columns.Select(static c => "__row." + c.Property + " == " + c.Parameter));
        if (key.Rows is { } rows)
        {
            match = WritesFqn + ".Within<" + entityType + ">(" + match + ", " + rows + ")";
        }

        s.Append("            return ").Append(WritesFqn).Append('.').Append(write).Append('<').Append(entityType).Append(">(")
            .Append(match).Append(", ").Append(arguments).AppendLine(", cancellationToken);");
        s.AppendLine("        }");
        s.AppendLine();
    }

    // A section is written and then dropped rather than guarded line by line.
    private static void Keep(StringBuilder s, bool wanted, int from)
    {
        if (!wanted)
        {
            s.Length = from;
        }
    }
}
