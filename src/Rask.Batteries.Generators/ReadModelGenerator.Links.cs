using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A BelongsToMany on the read faces: `LampPost.Where(p => p.Spares.Any(l => l.Name == "red"))`, and from the other end
// `Lamp.Where(l => l.LampPosts.Any())`, named as the rows of an id are.
public sealed partial class ReadModelGenerator
{
    /// <summary>One list of references, its target's face found.</summary>
    /// <param name="Name">Its name: <c>Lamps</c>.</param>
    /// <param name="Target">The face of what it refers to.</param>
    private sealed record Link(string Name, ReadShape Target)
    {
        /// <summary>The collection of the rows that refer to one on the target's face; null for none.</summary>
        public string? Inverse { get; set; }
    }

    // The lists of each face, by its name: those whose target has a face too.
    private static Dictionary<string, List<Link>> LinksOf(List<ReadShape> shapes)
    {
        var faces = shapes.ToDictionary(static s => s.SourceTypeName, StringComparer.Ordinal);
        return shapes.ToDictionary(
            static s => s.FullyQualifiedName,
            s => s.Links.Where(l => faces.ContainsKey(l.TargetTypeName)).Select(l => new Link(l.Name, faces[l.TargetTypeName])).ToList(),
            StringComparer.Ordinal);
    }

    // Its claim to a collection on its target, as a navigation of the one row `Lamp` would make it.
    private static InverseNames.Proposal Claim(ReadShape source, Link link)
    {
        var plural = ModelRegistryGenerator.SetNameOf(source.SourceName);
        var one = FormListName.Singular(link.Name);
        return new InverseNames.Proposal(
            source, link.Name, link.Target,
            plural + Prefix(one, link.Target.SourceName),
            plural + InverseNames.OwnWords(one, link.Name, link.Target.SourceName));
    }

    private static void AppendLinks(StringBuilder s, List<Link> links)
    {
        foreach (var link in links)
        {
            s.Append("    /// <summary>The rows <c>").Append(link.Name).AppendLine("</c> refers to.</summary>");
            s.Append("    public global::System.Collections.Generic.IReadOnlyList<").Append(link.Target.FullyQualifiedName).Append("> ").Append(link.Name)
                .Append(" { get; init; } = new global::System.Collections.Generic.List<").Append(link.Target.FullyQualifiedName).AppendLine(">();");
            s.AppendLine();
        }
    }

    private static void AppendLinkMappings(StringBuilder s, List<Link> links)
    {
        if (links.Count == 0)
        {
            return;
        }

        s.AppendLine("            {");
        s.AppendLine("                Links =");
        s.AppendLine("                [");
        foreach (var link in links)
        {
            s.Append("                    new global::Rask.Data.ReadLinkMapping(").Append(CodeText.Literal(link.Name)).Append(", typeof(")
                .Append(link.Target.FullyQualifiedName).Append("), ").Append(link.Inverse is null ? "null" : CodeText.Literal(link.Inverse)).AppendLine("),");
        }

        s.AppendLine("                ],");
        s.AppendLine("            }");
    }
}
