namespace Rask.Api.Generators;

internal enum ApiBinding
{
    Route,

    Query,

    Body,

    Header,

    /// <summary>One member of the JSON body object an <c>Api</c> class's settable properties make up.</summary>
    Member,
}
