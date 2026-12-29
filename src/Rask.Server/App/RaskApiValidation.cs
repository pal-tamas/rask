using System.Buffers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Forms;
using Rask.Values;

namespace Rask;

// Validation on the HTTP seam, and why it is shaped like this.
//
// A body's single values are its value objects', refused as the JSON is read (UseRefusedBodies); what is about several
// members together, or has to ask the store, is the body's own IRules.Rules() — asynchronous, which is why the two
// filters below are. The same rules a form over the type and a job's payload are asked.
//
// Two seams, two mechanisms, ONE failure shape — the 422 documented at the validation page (ProblemType):
//
//   controllers    ModelState (model binding's own failures) + this IAsyncActionFilter for the body's rules,
//                  merged into one document.
//
//   minimal APIs   this endpoint filter.
//
// The minimal-API half deliberately does NOT switch on .NET's AddValidation(): the filter it installs is OUTERMOST, so
// it would short-circuit before anything of ours runs and answer in a shape no Rask client branches on. The group's
// DisableValidation() keeps it out of the way.

/// <summary>
///     Validation for HTTP endpoints: a body's own <c>IRules.Rules()</c>, and a value object refused as the body was
///     read, answered with one 422 on controller actions and minimal APIs alike.
///     <para>
///         Wired for you by the <c>Rask</c> package, always.
///     </para>
/// </summary>
public static class RaskApiValidation
{
    // The stable `type` a rejection carries — the point of the constant is that a client branches on it, so
    // ApiValidationTests.The_problem_type_is_the_documented_one pins it.
    internal const string ProblemType = DocsSite.Guides + "validation/#a-rejected-request";

    internal const string ProblemTitle = "Validation failed";

    /// <summary>
    ///     Adds the asynchronous validation pass for HTTP endpoints: a global action filter for
    ///     controllers, and the convention <see cref="RequireRaskValidation{TBuilder}" /> puts on minimal
    ///     APIs.
    /// </summary>
    /// <param name="services">The app's services.</param>
    /// <returns>The same collection, for chaining.</returns>
    /// <remarks>
    ///     Called for you by the <c>Rask</c> package whenever the validation battery is on. It also
    ///     suppresses MVC's own <c>ModelStateInvalidFilter</c> — not to weaken the check but to move it:
    ///     that filter answers at order -2000, before any asynchronous rule could run, and its
    ///     <c>ValidationProblemDetails</c> is a second failure shape for the same event. The filter added
    ///     here rejects the same requests, with the same <c>errors</c> map, in the
    ///     <see href="https://rask.sh/docs/guides/validation/#a-rejected-request">documented shape</see>.
    /// </remarks>
    public static IServiceCollection AddRaskApiValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Configure rather than a marker service: MvcOptions is built once, and the guard makes a second
        // AddRaskApiValidation() (or a hand-assembled app that also called it) idempotent per instance.
        services.Configure<MvcOptions>(static options =>
        {
            if (options.Filters.Any(static filter => filter is ActionFilter))
            {
                return;
            }

            options.Filters.Add(new ActionFilter());
        });

        services.Configure<ApiBehaviorOptions>(static options =>
            options.SuppressModelStateInvalidFilter = true);

        // A minimal API answers a body it could not read with ASP.NET's own 400 problem, written before anything of ours
        // runs again: a value object refused as the body was read rewords it, as it is written, into the documented 422.
        services.Configure<ProblemDetailsOptions>(static options =>
        {
            var before = options.CustomizeProblemDetails;
            options.CustomizeProblemDetails = context =>
            {
                before?.Invoke(context);
                Reword(context);
            };
        });

        // A body that will not deserialize: MVC would put the serializer's own sentence in ModelState, which
        // names the CLR type it was reading. Kept as the exception instead, the filter says its own.
        services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(static options =>
            options.AllowInputFormatterExceptionMessages = false);

        return services;
    }

    /// <summary>
    ///     Validates the bodies a minimal API endpoint binds with their own <c>IRules.Rules()</c>, rejecting a failure
    ///     with the <see href="https://rask.sh/docs/guides/validation/#a-rejected-request">documented 422</see>.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint, group or route builder being conventioned.</typeparam>
    /// <param name="builder">What to attach the filter to.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <remarks>
    ///     <para>
    ///         An app hosted by <c>RaskApp</c> gets this already: everything mapped through
    ///         <c>app.MapEndpoints(e =&gt; …)</c> is mapped into a group carrying it. Reach for this
    ///         directly only for endpoints mapped somewhere else — on the built
    ///         <see cref="WebApplication" />, or in a lean host with no <c>RaskApp</c>.
    ///     </para>
    ///     <para>
    ///         Controllers do not need it. They are validated by the global action filter
    ///         <see cref="AddRaskApiValidation" /> registers, because MVC runs its own filter pipeline
    ///         rather than the endpoint one.
    ///     </para>
    /// </remarks>
    public static TBuilder RequireRaskValidation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        // .NET's own endpoint validation (AddValidation()) steps aside here: this filter answers in the one shape a Rask
        // client reads.
        return builder.DisableValidation().AddEndpointFilter(ValidateEndpointAsync);
    }

    /// <summary>
    ///     Answers a value object its rules refused as a JSON body was read (<see cref="RefusedJsonValueException" />) with the
    ///     422 every other refusal gets, each sentence under the member it was read for — on EVERY endpoint, inside a
    ///     validation group or not. A refusal throws before any endpoint filter runs, and minimal-API binding answers a body
    ///     it cannot read with a bare 400 (or, where <c>RouteHandlerOptions.ThrowOnBadRequest</c> is on, throws it inside a
    ///     <see cref="BadHttpRequestException" />), so the request is watched from the pipeline. A controller's input
    ///     formatter puts the refusal in ModelState instead, where the action filter answers it.
    /// </summary>
    internal static void UseRefusedBodies(IApplicationBuilder app) => app.Use(static (HttpContext http, RequestDelegate next) =>
        http.Request.HasJsonContentType() ? AnswerRefusedBodyAsync(http, next) : next(http));

    // Only a JSON body is watched, so a page, an asset or a form post costs nothing. Anything but a refused value goes
    // on as it was.
    private static async Task AnswerRefusedBodyAsync(HttpContext http, RequestDelegate inner)
    {
        var watched = RefusedJsonValueException.Watch();
        try
        {
            await inner(http).ConfigureAwait(false);
        }
        catch (BadHttpRequestException malformed) when (malformed.InnerException is RefusedJsonValueException refused && !http.Response.HasStarted)
        {
            await AnswerRefusedAsync(http, refused).ConfigureAwait(false);
            return;
        }

        if (watched.Value is { } read && http.Response.StatusCode == StatusCodes.Status400BadRequest && !http.Response.HasStarted)
        {
            await AnswerRefusedAsync(http, read).ConfigureAwait(false);
        }
    }

    // ASP.NET's 400 for a body a value object refused, said as the 422 every other refusal is: each sentence under the
    // C# member it is about, in the documented shape.
    private static void Reword(ProblemDetailsContext context)
    {
        var http = context.HttpContext;
        if (http.Response.StatusCode != StatusCodes.Status400BadRequest || http.Response.HasStarted
            || RefusedJsonValueException.Seen is not { } refused)
        {
            return;
        }

        Dictionary<string, List<string>>? errors = null;
        AddRefused(refused, http.GetEndpoint()?.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType, ref errors);
        var said = (errors ?? new Dictionary<string, List<string>>(StringComparer.Ordinal)).ToDictionary(static e => e.Key, static e => e.Value.ToArray(), StringComparer.Ordinal);

        http.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        http.Response.Headers.CacheControl = "no-store";
        var problem = context.ProblemDetails;
        problem.Status = StatusCodes.Status422UnprocessableEntity;
        problem.Type = ProblemType;
        problem.Title = ProblemTitle;
        problem.Detail = null;
        problem.Extensions.Clear();
        if (problem is HttpValidationProblemDetails validation)
        {
            validation.Errors.Clear();
            foreach (var (field, messages) in said)
            {
                validation.Errors[field] = messages;
            }
        }
        else
        {
            problem.Extensions["errors"] = said;
        }
    }

    private static Task AnswerRefusedAsync(HttpContext http, RefusedJsonValueException refused)
    {
        Dictionary<string, List<string>>? errors = null;

        // The type a minimal API reads its body as, so each field is named as C# names the member.
        AddRefused(refused, http.GetEndpoint()?.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType, ref errors);
        return Reject(http, errors ?? new Dictionary<string, List<string>>(StringComparer.Ordinal)).ExecuteAsync(http);
    }

    // Each failure of a refused body under every field it names, or under the empty key for the body as a whole.
    private static void AddRefused(RefusedJsonValueException refused, Type? body, ref Dictionary<string, List<string>>? errors)
    {
        foreach (var failure in refused.FailuresIn(body))
        {
            foreach (var field in failure.Fields is { Count: > 0 } fields ? fields : [string.Empty])
            {
                Add(ref errors, field, failure.Message);
            }
        }
    }

    // ---- the two seams -------------------------------------------------------------------------

    private static async ValueTask<object?> ValidateEndpointAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var parameters = http.GetEndpoint()?.Metadata.GetMetadata<MethodInfo>()?.GetParameters();
        var isService = http.RequestServices.GetService<IServiceProviderIsService>();

        Dictionary<string, List<string>>? errors = null;

        for (var i = 0; i < context.Arguments.Count; i++)
        {
            if (context.Arguments[i] is not { } argument)
            {
                continue;
            }

            var parameter = parameters is not null && i < parameters.Length ? parameters[i] : null;
            if (!IsUserInput(argument, parameter, isService))
            {
                continue;
            }

            // The model's own Rules() (IRules), the same pass a form and a job's payload are asked.
            foreach (var error in await ModelRules.ErrorsOf(argument, http.RequestAborted).ConfigureAwait(false))
            {
                Add(ref errors, error.Field, error.Message);
            }
        }

        return errors is null
            ? await next(context).ConfigureAwait(false)
            : Reject(http, errors);
    }

    // MVC's own pipeline, because a controller is not an endpoint-filter endpoint: its filters run
    // inside the one RequestDelegate MVC installs, and ModelState is where model binding has already
    // put its findings by the time this runs.
    private sealed class ActionFilter : IAsyncActionFilter
    {
        // Model binding's own failures, already found: a conversion that failed, a body that would not read. Carried
        // over into the one document.
        private static void CarryOverModelState(ActionExecutingContext context, ref Dictionary<string, List<string>>? errors)
        {
            foreach (var (field, entry) in context.ModelState)
            {
                foreach (var error in entry.Errors)
                {
                    // A value object its rules refused as the body was read: its own sentences, under its member.
                    if ((error.Exception as RefusedJsonValueException ?? error.Exception?.InnerException as RefusedJsonValueException) is { } refused)
                    {
                        AddRefused(refused, BodyOf(context), ref errors);
                        continue;
                    }

                    // ErrorMessage is empty when the entry carries an EXCEPTION — a body that would not
                    // deserialize, say. That message is written for an operator and can name types and
                    // paths, so it is replaced rather than forwarded; the status and the field name are
                    // what the caller can act on.
                    var message = error.ErrorMessage;
                    Add(ref errors, field, string.IsNullOrEmpty(message) ? "The value is not valid." : message);
                }
            }
        }

        // The type the action reads its body as: named by MVC's binding (an [ApiController]'s complex parameter, a [FromBody]).
        private static Type? BodyOf(ActionExecutingContext context) =>
            context.ActionDescriptor.Parameters
                .FirstOrDefault(static parameter => parameter.BindingInfo?.BindingSource == Microsoft.AspNetCore.Mvc.ModelBinding.BindingSource.Body)
                ?.ParameterType;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(next);

            var http = context.HttpContext;
            var isService = http.RequestServices.GetService<IServiceProviderIsService>();

            Dictionary<string, List<string>>? errors = null;

            CarryOverModelState(context, ref errors);

            foreach (var argument in context.ActionArguments.Values)
            {
                if (argument is null || !IsUserInput(argument, parameter: null, isService))
                {
                    continue;
                }

                foreach (var error in await ModelRules.ErrorsOf(argument, http.RequestAborted).ConfigureAwait(false))
                {
                    Add(ref errors, error.Field, error.Message);
                }
            }

            if (errors is null)
            {
                await next().ConfigureAwait(false);
                return;
            }

            http.Response.Headers.CacheControl = "no-store";
            context.Result = new ContentResult
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "application/problem+json",
                Content = Problem(errors),
            };
        }
    }

    // ---- the shared pass -----------------------------------------------------------------------

    // Which bound arguments are things the CALLER supplied. Everything else — the DbContext, the
    // HttpContext, a ClaimsPrincipal — is the container's, and asking it for rules would be a mistake.
    //
    // IServiceProviderIsService is the same question minimal APIs ask themselves when deciding whether a
    // parameter comes from DI, and asking it costs nothing: unlike GetService it resolves nothing.
    private static bool IsUserInput(
        object argument, ParameterInfo? parameter, IServiceProviderIsService? isService)
    {
        var type = argument.GetType();

        // Nothing to ask: a primitive, a string or an enum has no rules of its own.
        if (type.IsPrimitive || type.IsEnum || argument is string)
        {
            return false;
        }

        // A framework type is never the caller's body. Named by namespace rather than by a list, so
        // HttpContext, ClaimsPrincipal, CancellationToken, IFormFile, Stream and everything like them are
        // covered without the list going stale.
        if (type.Namespace is { } ns
            && (ns.StartsWith("System", StringComparison.Ordinal)
                || ns.StartsWith("Microsoft", StringComparison.Ordinal)))
        {
            return false;
        }

        if (parameter is not null)
        {
            if (parameter.GetCustomAttributes(inherit: true).Any(static attribute => attribute is IFromServiceMetadata or FromKeyedServicesAttribute))
            {
                return false;
            }

            return isService?.IsService(parameter.ParameterType) != true;
        }

        return isService?.IsService(type) != true;
    }

    private static void Add(ref Dictionary<string, List<string>>? errors, string field, string message)
    {
        errors ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);

        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors[field] = messages;
        }

        messages.Add(message);
    }

    private static IResult Reject(HttpContext http, Dictionary<string, List<string>> errors)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Text(
            Problem(errors), "application/problem+json", statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    // RFC 9457, written by hand rather than through a serializer: it is four known fields.
    private static string Problem(Dictionary<string, List<string>> errors)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", ProblemType);
            writer.WriteString("title", ProblemTitle);
            writer.WriteNumber("status", StatusCodes.Status422UnprocessableEntity);
            writer.WriteStartObject("errors");

            foreach (var (field, messages) in errors)
            {
                writer.WriteStartArray(field);
                foreach (var message in messages)
                {
                    writer.WriteStringValue(message);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
