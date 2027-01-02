namespace Rask.Generators.Interception;

/// <summary>One parameter of an intercepted method, as the interceptor and its accessor repeat it.</summary>
/// <param name="Type">The type as a signature writes it, nullability included.</param>
/// <param name="TypeOf">The type as <c>typeof</c> takes it, to find the method's <c>MethodInfo</c>.</param>
/// <param name="Modifier"><c>ref </c>, <c>out </c>, <c>in </c>, <c>params </c>, or empty.</param>
/// <param name="Name">The parameter's name, escaped.</param>
internal sealed record InterceptedParameter(string Type, string TypeOf, string Modifier, string Name)
{
    /// <summary>The modifier an argument for it takes: <c>ref </c>, <c>out </c>, <c>in </c>, or empty.</summary>
    public string ArgumentModifier => Modifier switch
    {
        "ref " or "out " or "in " => Modifier,
        "ref readonly " => "in ",
        _ => string.Empty,
    };
}
