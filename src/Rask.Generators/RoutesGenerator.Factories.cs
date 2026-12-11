using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Generators;

public sealed partial class RoutesGenerator
{
    private static void EmitRouteFactory(SourceProductionContext spc, StringBuilder sb,
        Candidate c, Dictionary<string, Candidate> byFqn)
    {
        if (ResolveRoute(spc.ReportDiagnostic, c, byFqn) is not { } route)
        {
            EmitStub(sb, c);
            return;
        }

        EmitFactoryBody(sb, c, route.Parts, route.PathParams, route.QueryProps);
    }

    // What a page's URL is built from, or null — with the reason reported — when it cannot be built. Read by
    // the C# helper above and by the TypeScript one (RoutesGenerator.TypeScript.cs), so the two cannot disagree.
    private static ResolvedRoute? ResolveRoute(Action<Diagnostic> report, Candidate c,
        Dictionary<string, Candidate> byFqn)
    {
        var refused = ReportStrayOver(report, c);
        refused |= ReportUnbindable(report, c);
        refused |= ReportConstraints(report, c);
        refused |= ReportRedundantNames(report, c);
        if (refused)
        {
            return null;
        }

        // Multi-route: validate EVERY declared template (so RASK004/005/006 fire on any
        // misconfigured template) and aggregate the set of matched RouteParam property names
        // across all of them. A RouteParam that appears in at least one template's segments
        // is considered bound — RASK008 only fires for properties that no template references.
        List<ITemplatePart>? firstParts = null;
        List<ResolvedPathParam>? firstResolved = null;
        var matchedAcrossTemplates = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < c.Templates.Count; i++)
        {
            if (!TryResolveFullTemplate(report, c, byFqn, i, out var fullTemplate))
            {
                return null;
            }

            if (!TryParseTemplate(fullTemplate, out var parts, out var error))
            {
                report(Diagnostic.Create(Rask003, c.RouteAttrLocation.ToLocation(), fullTemplate,
                    c.FullyQualifiedName, error));
                return null;
            }

            if (ResolvePathParams(report, c, parts, matchedAcrossTemplates) is not { } resolved)
            {
                return null;
            }

            if (i == 0)
            {
                firstParts = parts;
                firstResolved = resolved;
            }
        }

        // RASK008: orphan [RouteParam("x")] = a name no template segment has.
        var orphan = c.Properties.FirstOrDefault(p => p.HasRouteParam && !matchedAcrossTemplates.Contains(p.Name));
        if (orphan.Name is not null)
        {
            report(Diagnostic.Create(Rask008, orphan.Location.ToLocation(), c.FullyQualifiedName,
                orphan.Name, orphan.RouteParamName ?? orphan.Name));
            return null;
        }

        // URL formatter is built from the first template only — see TryResolveFullTemplate's
        // index-0 comment for the rationale.
        return new ResolvedRoute(firstParts!, firstResolved!, c.Properties.Where(p => p.HasQueryParam).ToList());
    }

    // RASK268: a page over a list whose address does not start with the list's.
    private static bool ReportStrayOver(Action<Diagnostic> report, Candidate c)
    {
        if (c.OverStray?.Split('|') is not { Length: 3 } stray)
        {
            return false;
        }

        report(Diagnostic.Create(Rask268, c.RouteAttrLocation.ToLocation(), c.TypeName, stray[0], stray[2], stray[1]));
        return true;
    }

    // Binds each path parameter of one template to the property of its name (or the [RouteParam("x")] that names it),
    // or reports why one cannot be bound (RASK004/006/011) and returns null. The property's type is the segment's.
    private static List<ResolvedPathParam>? ResolvePathParams(
        Action<Diagnostic> report, Candidate c, List<ITemplatePart> parts, HashSet<string> matchedAcrossTemplates)
    {
        var resolved = new List<ResolvedPathParam>();
        foreach (var p in parts.OfType<ParamPart>())
        {
            var prop = c.Properties.FirstOrDefault(x => x.HasRouteParam &&
                string.Equals(x.RouteParamName, p.Name, StringComparison.OrdinalIgnoreCase));
            if (prop.Name is null)
            {
                prop = c.Properties.FirstOrDefault(x => !x.HasRouteParam &&
                    string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase));
            }

            if (prop.Name is null)
            {
                report(Diagnostic.Create(Rask004, c.RouteAttrLocation.ToLocation(), p.Name,
                    c.FullyQualifiedName));
                return null;
            }

            if (prop.HasQueryParam)
            {
                report(Diagnostic.Create(Rask006, prop.Location.ToLocation(), c.FullyQualifiedName,
                    prop.Name, p.Name));
                return null;
            }

            // A date range is a query value only: its `/` would split a path.
            if (!prop.IsParsable || prop.IsList || prop.IsRangeOfDays)
            {
                report(Diagnostic.Create(Rask011, prop.Location.ToLocation(), c.FullyQualifiedName,
                    prop.Name, prop.TypeFqn));
                return null;
            }

            matchedAcrossTemplates.Add(prop.Name);
            resolved.Add(new ResolvedPathParam(p, prop));
        }

        return resolved;
    }

    // RASK241 for every `{id:guid}` of the page's own templates: the property's type says what the segment is.
    private static bool ReportConstraints(Action<Diagnostic> report, Candidate c)
    {
        var any = false;
        for (var i = 0; i < c.Templates.Count; i++)
        {
            if (!TryParseTemplate(c.Templates[i], out var parts, out _))
            {
                continue;
            }

            foreach (var constrained in parts.OfType<ParamPart>().Where(static p => p.Constraint is not null))
            {
                var at = i < c.TemplateLocations.Count ? c.TemplateLocations[i] : c.RouteAttrLocation;
                report(Diagnostic.Create(Rask241, at.ToLocation(), c.Templates[i], c.FullyQualifiedName,
                    constrained.Name, constrained.Constraint));
                any = true;
            }
        }

        return any;
    }

    // RASK242 for every [RouteParam("Id")] on Id and [QueryParam("dir")] on Dir: the name is the one it would have anyway.
    private static bool ReportRedundantNames(Action<Diagnostic> report, Candidate c)
    {
        var any = false;
        foreach (var prop in c.Properties.Where(static p => p.RedundantNameAt.At is not null))
        {
            report(Diagnostic.Create(Rask242, prop.RedundantNameAt.ToLocation(), c.FullyQualifiedName, prop.Name,
                prop.HasRouteParam ? "[RouteParam]" : "[QueryParam]",
                prop.HasRouteParam ? prop.RouteParamName : prop.QueryParamName));
            any = true;
        }

        return any;
    }

    // The doc on a generated route helper. `Routes.UserPage(42)` is what a link is SUPPOSED to be written
    // as instead of "/users/42", and the reason is worth stating where it is read: the helper is the only
    // form in which a changed template becomes a compile error rather than a dead link found by a user.
    //
    // Summary only, deliberately — no <param>. CS1573 fires per undocumented parameter as soon as ANY is
    // documented, and these parameters come from the URL template rather than from anything the generator
    // can describe. Documenting none of them keeps a consumer's warnings-as-errors build clean.
    private static void EmitRouteDoc(StringBuilder sb, Candidate c)
    {
        var cref = c.FullyQualifiedName.Replace('<', '{').Replace('>', '}');
        sb.Append("    /// <summary>The URL of <see cref=\"").Append(cref).Append("\"/>");

        if (c.Templates.Count > 0)
        {
            sb.Append(" — <c>").Append(EscapeXml(c.Templates[0])).Append("</c>");
        }

        sb.AppendLine(".</summary>");
        sb.AppendLine("    /// <remarks>");
        sb.AppendLine("    ///     Prefer this over writing the path as a string: a template that changes then breaks the");
        sb.AppendLine("    ///     build here, rather than becoming a link that 404s for whoever clicks it.");
        sb.AppendLine("    /// </remarks>");
    }

    // A route template can legally contain characters that are markup inside a doc comment.
    private static string EscapeXml(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static void EmitStub(StringBuilder sb, Candidate c)
    {
        sb.Append("    public static ").Append(RouteUrlFullName).Append(' ').Append(c.TypeName).AppendLine("()");
        sb.AppendLine(
            "        => throw new global::System.InvalidOperationException(\"Route source generation failed; see diagnostics.\");");
    }

    private static void EmitFactoryBody(StringBuilder sb, Candidate c,
        List<ITemplatePart> parts, List<ResolvedPathParam> pathParams, List<RoutePropInfo> queryProps)
    {
        // Signature: required path params first (in declaration order), then optional, then query
        var orderedPath = pathParams.OrderBy(p => p.Part.Optional ? 1 : 0).ToList();

        EmitRouteDoc(sb, c);
        sb.Append("    public static ").Append(RouteUrlFullName).Append(' ').Append(c.TypeName).Append('(');
        AppendFactoryParameters(sb, orderedPath, queryProps);

        sb.AppendLine(")");
        sb.AppendLine("    {");

        // Build path
        AppendPathExpression(sb, parts, pathParams);

        // Empty path → root
        sb.AppendLine("        if (__path.Length == 0) __path = \"/\";");

        // Build query string
        if (queryProps.Count > 0)
        {
            sb.AppendLine("        global::System.Text.StringBuilder? __qs = null;");
            AppendQueryString(sb, queryProps);

            sb.Append("        return new ").Append(RouteUrlFullName).Append("(__path, __qs?.ToString(), typeof(")
                .Append(c.FullyQualifiedName).AppendLine("));");
        }
        else
        {
            sb.Append("        return new ").Append(RouteUrlFullName).Append("(__path, null, typeof(")
                .Append(c.FullyQualifiedName).AppendLine("));");
        }

        sb.AppendLine("    }");
    }

    private static void AppendFactoryParameters(
        StringBuilder sb, List<ResolvedPathParam> orderedPath, List<RoutePropInfo> queryProps)
    {
        var first = true;
        foreach (var rp in orderedPath)
        {
            if (!first)
            {
                sb.Append(", ");
            }

            first = false;
            var paramType = PathParamTypeFqn(rp.Prop, rp.Part.Optional);
            sb.Append(paramType).Append(' ').Append(CSharpNames.Escape(rp.Prop.Name));
            if (rp.Part.Optional)
            {
                sb.Append(" = null");
            }
        }

        foreach (var qp in queryProps)
        {
            if (!first)
            {
                sb.Append(", ");
            }

            first = false;
            var paramType = qp.IsNullable ? qp.TypeFqn : qp.TypeFqn + "?";
            sb.Append(paramType).Append(' ').Append(CSharpNames.Escape(qp.Name)).Append(" = null");
        }
    }

    private static void AppendPathExpression(StringBuilder sb, List<ITemplatePart> parts, List<ResolvedPathParam> pathParams)
    {
        sb.Append("        var __path = \"\"");
        var pendingLiteral = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part is LiteralPart lp)
            {
                pendingLiteral.Append('/').Append(lp.Value);
            }
            else if (part is ParamPart pp)
            {
                var rp = pathParams.First(x => x.Part == pp);
                if (pp.Optional)
                {
                    if (pendingLiteral.Length > 0)
                    {
                        sb.Append(" + \"").Append(EscapeForCSharpStringLiteral(pendingLiteral.ToString())).Append('"');
                        pendingLiteral.Clear();
                    }

                    var ident = CSharpNames.Escape(rp.Prop.Name);
                    sb.Append(" + (").Append(ident).Append(" is null ? \"\" : \"/\" + ").Append(FormatExpr(ident))
                        .Append(')');
                }
                else
                {
                    pendingLiteral.Append('/');
                    if (pendingLiteral.Length > 0)
                    {
                        sb.Append(" + \"").Append(EscapeForCSharpStringLiteral(pendingLiteral.ToString())).Append('"');
                        pendingLiteral.Clear();
                    }

                    var ident = CSharpNames.Escape(rp.Prop.Name);
                    sb.Append(" + ").Append(FormatExpr(ident));
                }
            }
        }

        if (pendingLiteral.Length > 0)
        {
            sb.Append(" + \"").Append(EscapeForCSharpStringLiteral(pendingLiteral.ToString())).Append('"');
        }

        sb.AppendLine(";");
    }

    private static void AppendQueryString(StringBuilder sb, List<RoutePropInfo> queryProps)
    {
        foreach (var qp in queryProps)
        {
            var ident = CSharpNames.Escape(qp.Name);
            var qpName = qp.QueryParamName ?? QueryKeys.Camel(qp.Name);
            // URL-encode the query KEY at generation time (the value is encoded at runtime via
            // EncodeExpr). The key is a compile-time constant, so baking the encoded form costs
            // nothing and keeps an explicit [QueryParam("a b")] / a name with '&'/'=' from
            // emitting a malformed query string. Property-name-derived keys are valid
            // identifiers, so this is a no-op for them.
            if (qp.IsList)
            {
                AppendQueryList(sb, ident, Uri.EscapeDataString(qpName + "[]"));
                continue;
            }

            var encodedKey = Uri.EscapeDataString(qpName);

            // Every query argument is nullable in the signature, whatever its property is, and null means
            // "not given": the key is left out, so the page shows what it shows without it — its
            // initializer. A value that IS given is written as it is, `Page: 1` and `Page: 0` included:
            // nothing here knows the initializer, and a link says what its caller said.
            sb.Append("        if (").Append(ident).AppendLine(" is not null)");
            sb.AppendLine("        {");
            AppendPair(sb, "            ", encodedKey, EncodeExpr(ident));
            sb.AppendLine("        }");
        }
    }

    // A list is its key repeated with empty brackets, one pair per element, as Laravel's route() and Rails'
    // to_query write it: `Drivers%5B%5D=ada&Drivers%5B%5D=theo`. An element that writes as nothing is left
    // out, so a null or empty list writes no key, as an ungiven argument does.
    private static void AppendQueryList(StringBuilder sb, string ident, string encodedKey)
    {
        // The locals take the bare name: `__element_@event` is no identifier.
        var local = ident.TrimStart('@');
        sb.Append("        if (").Append(ident).AppendLine(" is not null)");
        sb.AppendLine("        {");
        sb.Append("            foreach (var __element_").Append(local).Append(" in ").Append(ident).AppendLine(")");
        sb.AppendLine("            {");
        sb.Append("                var __text_").Append(local).Append(" = ").Append(EncodeExpr("__element_" + local))
            .AppendLine(";");
        sb.Append("                if (__text_").Append(local).AppendLine(".Length == 0)");
        sb.AppendLine("                {");
        sb.AppendLine("                    continue;");
        sb.AppendLine("                }");
        sb.AppendLine();
        AppendPair(sb, "                ", encodedKey, "__text_" + local);
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    private static void AppendPair(StringBuilder sb, string indent, string encodedKey, string value)
    {
        sb.Append(indent).AppendLine("__qs ??= new global::System.Text.StringBuilder();");
        sb.Append(indent).AppendLine("__qs.Append(__qs.Length == 0 ? '?' : '&');");
        sb.Append(indent).Append("__qs.Append(\"").Append(EscapeForCSharpStringLiteral(encodedKey)).AppendLine("=\");");
        sb.Append(indent).Append("__qs.Append(").Append(value).AppendLine(");");
    }

    private static string FormatExpr(string ident)
        => FormatterFullName + ".Format(" + ident + ")";

    private static string EncodeExpr(string ident)
        => FormatterFullName + ".Format(" + ident + ")";

    // The property's own type — a typed id, an enum, a number — so the helper takes exactly what the page holds.
    private static string PathParamTypeFqn(RoutePropInfo prop, bool optional)
    {
        if (!optional)
        {
            return prop.TypeFqn;
        }

        return prop.IsNullable ? prop.TypeFqn : prop.TypeFqn + "?";
    }
}
