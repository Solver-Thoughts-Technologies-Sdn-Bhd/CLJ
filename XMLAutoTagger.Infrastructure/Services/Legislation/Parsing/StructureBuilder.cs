using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Builds Division > Part > Chapter > Heading > Section tree, reproducing the reference XML's "untitled wrapper" quirks.</summary>
public static class StructureBuilder
{
    public static (List<StructNode> Roots, List<SectionNode> Sections) Build(List<TocItem> toc)
    {
        var roots = new List<StructNode>();
        var sections = new List<SectionNode>();
        StructNode? div = null, part = null, chap = null, head = null;

        foreach (var it in toc)
        {
            switch (it.Kind)
            {
                case TocKind.Division:
                    div = New(StructKind.Division, FormatPartTitle(it.Text)); roots.Add(div); part = chap = head = null; break;
                case TocKind.Part:
                    if (div == null) { div = New(StructKind.Division, null); roots.Add(div); }
                    part = New(StructKind.Part, FormatPartTitle(it.Text)); div.Children.Add(part); chap = head = null; break;
                case TocKind.Chapter:
                    if (part == null) break;
                    chap = New(StructKind.Chapter, it.Text); part.Children.Add(chap); head = null; break;
                case TocKind.Heading:
                    if (part == null) break;
                    if (chap == null) { chap = New(StructKind.Chapter, null); part.Children.Add(chap); }
                    // sections that precede the first heading get an untitled heading wrapper
                    if (!chap.Children.OfType<StructNode>().Any() && chap.Children.OfType<SectionNode>().Any())
                    {
                        var u = New(StructKind.Heading, null);
                        u.Children.AddRange(chap.Children); chap.Children.Clear(); chap.Children.Add(u);
                    }
                    head = New(StructKind.Heading, it.Text.ToUpperInvariant()); chap.Children.Add(head); break;
                case TocKind.Section:
                    var title = Regex.Replace(it.Html, @"^\(Deleted\)$", "[Deleted]");
                    var s = new SectionNode
                    {
                        Number = it.Number, DisplayNumber = it.Number + ".", TitleHtml = title,
                        Title = Regex.Replace(it.Text, @"^\(Deleted\)$", "[Deleted]")
                    };
                    it.Node = s; sections.Add(s);
                    var host = head ?? chap ?? part ?? div;
                    if (host == null) { div = New(StructKind.Division, null); roots.Add(div); host = div; }
                    host.Children.Add(s); break;
            }
        }
        return (roots, sections);
    }

    private static StructNode New(StructKind k, string? title) => new() { Kind = k, Title = title };

    /// <summary>"Part Nine(A)—Powers" -> "PART NINE (A)—POWERS".</summary>
    private static string FormatPartTitle(string raw)
    {
        var up = raw.ToUpperInvariant();
        up = Regex.Replace(up, @"(?<=[A-Z])\(", " (");
        return Regex.Replace(up, @"\s*—\s*", "—");
    }
}
