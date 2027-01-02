using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Rask.Core;

/// <summary>
///     The JSON context a value of Rask's crosses to and from the browser with. Named on the value, so that a trimmed app keeps the contexts of the values it
///     uses: one context of them all answers for each in one method, and brought every one along.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Enum, Inherited = false)]
internal sealed class JsonWireAttribute(
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type context) : Attribute
{
    /// <summary>The <see cref="JsonSerializerContext" />.</summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type Context { get; } = context;
}
