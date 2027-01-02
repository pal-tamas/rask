namespace Rask.Generators.Shared;

/// <summary>What an opener hands the base write: a draft the generator maps, or the aggregate built by hand.</summary>
internal enum OpenerKind
{
    /// <summary><c>Create&lt;X&gt;(draft)</c>, <c>Create&lt;X&gt;(draft, before)</c>, <c>base.Update(draft)</c>.</summary>
    Draft,

    /// <summary><c>Create&lt;X&gt;(() =&gt; …)</c>, <c>Create(async () =&gt; …)</c>.</summary>
    Build,
}
