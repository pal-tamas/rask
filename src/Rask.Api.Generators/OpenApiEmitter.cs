using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>
///     Writes the OpenAPI 3.1 document of the app's outside APIs — the <c>Api</c> classes under <c>/external/</c> — at
///     compile time, so what a partner reads is what the code declares. Each operation's <c>operationId</c> is its class
///     name, the method a generated client calls.
/// </summary>
internal static class OpenApiEmitter
{
    public static string? Emit(IReadOnlyList<ApiClassModel> apis, string title)
    {
        var outside = apis.Where(a => a.Outside).OrderBy(a => a.Route, StringComparer.Ordinal).ToList();
        if (outside.Count == 0)
        {
            return null;
        }

        var schemas = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var paths = new StringBuilder();
        foreach (var group in outside.GroupBy(a => RouteTemplate.Bareize(a.Route), StringComparer.Ordinal))
        {
            if (paths.Length > 0)
            {
                paths.Append(',');
            }

            paths.Append(Str(group.Key)).Append(":{");
            paths.Append(string.Join(",", group.Select(a => Str(a.Verb.ToLowerInvariant()) + ":" + Operation(a, schemas))));
            paths.Append('}');
        }

        var json = new StringBuilder();
        json.Append("{\"openapi\":\"3.1.1\",\"info\":{\"title\":").Append(Str(title)).Append(",\"version\":\"1\"},");
        json.Append("\"paths\":{").Append(paths).Append("},");
        json.Append("\"components\":{\"schemas\":{");
        json.Append(string.Join(",", schemas.Select(s => Str(s.Key) + ":" + s.Value)));
        json.Append("},\"securitySchemes\":{\"bearer\":{\"type\":\"http\",\"scheme\":\"bearer\"}}}}");
        return json.ToString();
    }

    private static string Operation(ApiClassModel api, SortedDictionary<string, string> schemas)
    {
        var parts = new List<string> { "\"operationId\":" + Str(api.Name) };

        var parameters = api.Inputs
            .Where(i => i.Binding is ApiBinding.Route or ApiBinding.Query)
            .Select(i => "{\"name\":" + Str(i.WireName) + ",\"in\":" + Str(i.Binding == ApiBinding.Route ? "path" : "query")
                         + ",\"required\":" + (i.Optional ? "false" : "true")
                         + (i.Many ? ",\"explode\":true" : string.Empty)
                         + ",\"schema\":" + Schema(i.Type, schemas) + "}")
            .ToList();
        if (parameters.Count > 0)
        {
            parts.Add("\"parameters\":[" + string.Join(",", parameters) + "]");
        }

        var members = api.Inputs.Where(i => i.Binding == ApiBinding.Member).ToList();
        if (members.Count > 0)
        {
            var required = members.Where(m => !m.Optional).Select(m => Str(m.WireName)).ToList();
            parts.Add("\"requestBody\":{\"required\":true,\"content\":{\"application/json\":{\"schema\":{\"type\":\"object\",\"properties\":{"
                      + string.Join(",", members.Select(m => Str(m.WireName) + ":" + Schema(m.Type, schemas)))
                      + "}" + (required.Count > 0 ? ",\"required\":[" + string.Join(",", required) + "]" : string.Empty) + "}}}}");
        }

        var status = api.SuccessStatus.ToString(CultureInfo.InvariantCulture);
        var success = api.Result is { } result
            ? "{\"description\":\"OK\",\"content\":{" + Content(api, Schema(result, schemas)) + "}}"
            : "{\"description\":\"No content\"}";
        parts.Add("\"responses\":{" + Str(status) + ":" + success
                  + ",\"4XX\":{\"description\":\"Refused\",\"content\":{\"application/problem+json\":{\"schema\":{\"type\":\"object\"}}}}}");

        if (api.Authorized)
        {
            parts.Add("\"security\":[{\"bearer\":[]}]");
        }

        return "{" + string.Join(",", parts) + "}";
    }

    // The answer's content types: what its [Produces] names, else JSON.
    private static string Content(ApiClassModel api, string schema) =>
        api.Produces.Count == 0
            ? "\"application/json\":{\"schema\":" + schema + "}"
            : string.Join(",", api.Produces.Select(p => Str(p) + ":{\"schema\":" + schema + "}"));

    // An object's schema. Its name is held ("{}") while its members are described, so a type that holds itself refers
    // back instead of recursing.
    private static void Describe(WireType type, string name, SortedDictionary<string, string> schemas)
    {
        var properties = string.Join(",", type.Members.Select(m => Str(m.WireName) + ":" + Schema(m.Type, schemas)));
        schemas[name] = "{\"type\":\"object\",\"properties\":{" + properties + "}}";
    }

    private static string Schema(WireType type, SortedDictionary<string, string> schemas)
    {
        switch (type.Kind)
        {
            case WireKind.Nullable:
                return type.Inner is null ? "{}" : Schema(type.Inner, schemas);
            case WireKind.Enum:
                return "{\"type\":\"integer\"}";
            case WireKind.Bytes:
                return "{\"type\":\"string\",\"contentEncoding\":\"base64\"}";
            case WireKind.Sequence:
                return "{\"type\":\"array\",\"items\":" + (type.Inner is null ? "{}" : Schema(type.Inner, schemas)) + "}";
            case WireKind.Dictionary:
                return "{\"type\":\"object\",\"additionalProperties\":" + (type.Inner is null ? "{}" : Schema(type.Inner, schemas)) + "}";
            case WireKind.OneValue:
                if (type.Moment)
                {
                    return "{\"type\":\"string\",\"format\":\"date-time\"}";
                }

                return type.Inner is null ? "{}" : Schema(type.Inner, schemas);
            case WireKind.Object:
            {
                var name = SchemaName(type);
                if (!schemas.ContainsKey(name))
                {
                    schemas.Add(name, "{}");
                    Describe(type, name, schemas);
                }

                return "{\"$ref\":" + Str("#/components/schemas/" + name) + "}";
            }

            case WireKind.Scalar:
                return Scalar(type.Fqn);
            default:
                return "{}";
        }
    }

    private static string Scalar(string fqn)
    {
        var bare = fqn.Replace("global::", string.Empty).TrimEnd('?');
        return bare switch
        {
            "string" or "System.String" or "char" => "{\"type\":\"string\"}",
            "bool" => "{\"type\":\"boolean\"}",
            "int" or "short" or "byte" or "sbyte" or "ushort" => "{\"type\":\"integer\",\"format\":\"int32\"}",
            "long" or "uint" or "ulong" => "{\"type\":\"integer\",\"format\":\"int64\"}",
            "float" or "double" => "{\"type\":\"number\"}",
            "decimal" => "{\"type\":\"number\",\"format\":\"decimal\"}",
            "System.Guid" => "{\"type\":\"string\",\"format\":\"uuid\"}",
            "System.DateOnly" => "{\"type\":\"string\",\"format\":\"date\"}",
            "System.TimeOnly" => "{\"type\":\"string\",\"format\":\"time\"}",
            "System.DateTime" or "System.DateTimeOffset" => "{\"type\":\"string\",\"format\":\"date-time\"}",
            "System.TimeSpan" => "{\"type\":\"string\",\"format\":\"duration\"}",
            "System.Uri" => "{\"type\":\"string\",\"format\":\"uri\"}",
            _ => "{\"type\":\"string\"}",
        };
    }

    private static string SchemaName(WireType type)
    {
        var name = type.Name ?? type.Fqn.Replace("global::", string.Empty);
        var lt = name.IndexOf('<');
        var plain = lt >= 0 ? name.Substring(0, lt) : name;
        var dot = plain.LastIndexOf('.');
        return (dot >= 0 ? plain.Substring(dot + 1) : plain).TrimEnd('?');
    }

    private static string Str(string value)
    {
        var builder = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (c < ' ')
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.Append('"').ToString();
    }
}
