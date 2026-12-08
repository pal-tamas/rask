using System.ComponentModel;
using Microsoft.AspNetCore.Http;

namespace Rask.Api;

/// <summary>One <see cref="Api" /> class as the generated code hands it to the host: its type, verbs, address and handler.</summary>
/// <remarks>Built by generated code only; an app writes the <see cref="Api" /> class, never this.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ApiRoute
{
    /// <summary>Describes one generated API.</summary>
    /// <param name="type">The <see cref="Api" /> class, whose attributes become the endpoint's metadata.</param>
    /// <param name="methods">The HTTP methods it answers.</param>
    /// <param name="pattern">Its route pattern, starting with <c>/</c>.</param>
    /// <param name="handler">The generated handler: reads the inputs, runs the operation, writes the answer.</param>
    public ApiRoute(Type type, IReadOnlyList<string> methods, string pattern, RequestDelegate handler)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(methods);
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        ArgumentNullException.ThrowIfNull(handler);

        Type = type;
        Methods = methods;
        Pattern = pattern;
        Handler = handler;
    }

    /// <summary>The <see cref="Api" /> class.</summary>
    public Type Type { get; }

    /// <summary>The HTTP methods it answers.</summary>
    public IReadOnlyList<string> Methods { get; }

    /// <summary>Its route pattern.</summary>
    public string Pattern { get; }

    /// <summary>The generated handler.</summary>
    public RequestDelegate Handler { get; }
}
