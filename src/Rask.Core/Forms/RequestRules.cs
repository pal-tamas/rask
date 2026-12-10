using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Wire;

namespace Rask.Core.Forms;

/// <summary>
///     What an entry's request is refused for by rules of its own, as the entry is called with it — the generated
///     overload asks this before it makes the request into the entry's arguments: the validators written for the
///     request type (an <c>AbstractValidator&lt;Company.CreateRequest&gt;</c>, MustAsync included), the attributes on
///     its members and its own <c>IRules.Rules()</c>, the same rules its form asked as it was filled in.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RequestRules
{
    /// <summary>Every failure of the request's own rules, under the member it names (<c>Parts[1].Quantity</c> for a row's).</summary>
    /// <param name="request">The request the entry is called with.</param>
    /// <param name="cancellationToken">Cancels an asynchronous rule.</param>
    /// <returns>The failures; empty when its rules let it through.</returns>
    public static async ValueTask<IReadOnlyList<FieldFailure>> Check(object request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var services = DispatchServicesScope.Current;
        var context = new EditContext(request);
        context.AddValidator(new DataAnnotationsFieldValidator(services));
        if (AsyncAnnotationRules.Reached(request.GetType()))
        {
            context.AddValidator(new DataAnnotationsAsyncValidator(services));
        }

        if (RulesFieldValidator.Applies(request))
        {
            context.AddValidator(new RulesFieldValidator());
        }

        if (RaskValidation.HasValidatorFor(request.GetType()))
        {
            context.AddValidator(new DiscoveredFieldValidator(request.GetType(), services));
        }

        if (await context.Validate(cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        var paths = Paths(request);
        return [.. context.FieldsWithMessages().SelectMany(field => context.GetValidationMessages(field)
            .Select(message => new FieldFailure(message, [paths.TryGetValue(field.Model, out var at) ? at + "." + field.FieldName : field.FieldName])))];
    }

    // Where each row of the request stands: `Parts[1]`.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A request's public properties, kept by the DynamicDependency its generated registration declares.")]
    private static Dictionary<object, string> Paths(object request)
    {
        var paths = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        foreach (var property in request.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetIndexParameters().Length == 0 && property.PropertyType != typeof(string)
                && property.GetValue(request) is IList rows)
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    if (rows[i] is { } row)
                    {
                        paths[row] = property.Name + "[" + i + "]";
                    }
                }
            }
        }

        return paths;
    }
}
