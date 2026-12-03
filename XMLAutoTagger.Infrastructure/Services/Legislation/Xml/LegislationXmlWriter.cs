using System.Text;
using System.Xml;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Xml;

public static class LegislationXmlWriter
{
    public static XDocument Build(LegislationMetadata meta, FrontMatter fm, XElement amendments, List<XElement> preamble,
                                  List<StructNode> divisions, List<ScheduleBlock> schedules, Dictionary<int, List<NoteEntry>> scheduleNotes)
    {
        var leg = new XElement("LEGISLATION", new XAttribute("LEVEL", meta.Level),
            new XElement("WEBSITELIST", meta.WebsiteList),
            new XElement("COUNTRY", meta.Country),
            new XElement("TABLEINPARLIAMENT"),
            new XElement("LANGUAGE", meta.Language),
            new XElement("SUBJECT", fm.Subject ?? meta.Subject),
            new XElement("NUMBER", fm.Number),
            new XElement("TITLE", fm.Title),
            new XElement("ROYALASSENT"),
            new XElement("GAZETTEDATE", fm.GazetteDate),
            new XElement("INFORCEFROM", Inline.Nodes(fm.InForceFromHtml)),
            amendments,
            new XElement("PREAMBLE", preamble));

        foreach (var d in divisions) leg.Add(Struct(d));
        foreach (var s in schedules) leg.Add(Schedule(s, scheduleNotes.TryGetValue(s.Ordinal, out var n) ? n : new()));

        return new XDocument(new XElement(meta.DocumentId, leg));
    }

    private static XElement Struct(StructNode n)
    {
        var (tag, titleTag) = n.Kind switch
        {
            StructKind.Division => ("PART", "PARTTITLE"),
            StructKind.Part => ("SUBPART", "SUBPARTTITLE"),
            StructKind.Chapter => ("SUBSUBPART", "SUBSUBPARTTITLE"),
            _ => ("SUBSUBSUBPART", "SUBSUBSUBPARTTITLE")
        };
        var el = new XElement(tag);
        if (!string.IsNullOrEmpty(n.Title))
        {
            XNode title = new XElement(titleTag, Normalizer.Dash(n.Title));
            if (n.Kind == StructKind.Chapter) title = new XElement("i", title);
            el.Add(new XElement("p", new XAttribute("align", "center"), title));
        }
        foreach (var c in n.Children)
            el.Add(c is StructNode sn ? Struct(sn) : Section((SectionNode)c));
        return el;
    }

    private static XElement Section(SectionNode s)
    {
        var el = new XElement("SECTION",
            new XElement("p", new XElement("b", new XElement("SNO", s.DisplayNumber), new XElement("ST", Inline.Nodes(s.TitleHtml)))));
        el.Add(s.Body);
        if (s.Footnotes.Count > 0)
        {
            var small = new XElement("small", new XElement("p", new XElement("i", "NOTE&mdash;")));
            foreach (var f in s.Footnotes) small.Add(new XElement("p", Inline.Nodes(f)));
            el.Add(small);
        }
        if (s.Notes.Count > 0) el.Add(NotesBlock(s.Notes));
        return el;
    }

    private static IEnumerable<XElement> NotesBlock(List<NoteEntry> entries)
    {
        yield return new XElement("hr");
        yield return new XElement("p", new XAttribute("align", "center"), new XElement("i", "NOTES"));
        var t = new XElement("table", new XAttribute("align", "center"), new XAttribute("width", "672"),
            new XAttribute("cellpadding", "0"), new XAttribute("cellspacing", "0"), new XAttribute("style", "page-break-before: auto"),
            new XElement("col", new XAttribute("width", "192")), new XElement("col", new XAttribute("width", "480")));

        XElement Tr(XElement left, XElement right) => new("tr", new XAttribute("valign", "top"),
            new XElement("td", new XAttribute("width", "192"), new XAttribute("style", "border: none; padding: 0in"), left),
            new XElement("td", new XAttribute("width", "480"), new XAttribute("style", "border: none; padding: 0in"), right));
        XElement Empty() => new("p", new XElement("br"));

        t.Add(Tr(new XElement("p", new XAttribute("align", "center"), new XElement("u", "Provisions of the", new XElement("br"), " National Land Code")),
                 new XElement("p", new XAttribute("align", "center"), new XAttribute("style", "margin-left: 0.5in"), new XElement("u", "Modification"))));

        foreach (var e in entries)
        {
            bool first = true;
            foreach (var r in e.Rows)
            {
                var left = first ? new XElement("p", new XAttribute("align", "center"), Normalizer.Dash(e.Ref)) : Empty();
                first = false;
                XElement right;
                if (r.Kind == NoteRowKind.Citation)
                {
                    var i = new XElement("i");
                    for (int k = 0; k < r.Html.Count; k++)
                    {
                        i.Add(new XText((k == 0 ? "" : " ") + Normalizer.Dash(r.Html[k])));
                        if (k < r.Html.Count - 1) i.Add(new XElement("br"));
                    }
                    right = new XElement("p", new XAttribute("align", "right"), new XAttribute("style", "margin-left: 0.5in"), new XText("&mdash;"), i);
                }
                else right = new XElement("p", new XAttribute("style", $"margin-left: {r.Indent.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}in"), Inline.Nodes(r.Html[0]));
                t.Add(Tr(left, right));
            }
        }
        yield return t;
    }

    private static XElement Schedule(ScheduleBlock s, List<NoteEntry> notes)
    {
        var el = new XElement("SCHEDULE",
            new XElement("p", new XAttribute("align", "center"), new XElement("SCHEDULENO", Normalizer.Dash(s.No))));
        if (s.Repealed)
        {
            el.Add(new XElement("p", new XAttribute("align", "center"), new XElement("i", s.RepealedText ?? "(Repealed)")));
            return el;
        }
        if (s.Reference != null) el.Add(new XElement("p", new XAttribute("align", "center"), new XElement("SECTIONREFERENCE", s.Reference)));
        if (s.Title != null) el.Add(new XElement("p", new XAttribute("align", "center"), new XElement("SCHEDULETITLE", s.Title)));
        el.Add(s.Body);
        if (notes.Count > 0) el.Add(NotesBlock(notes));
        el.Add(s.FormLinks);
        return el;
    }

    // ------------------------------------------------------------ serialisation
    /// <summary>Indents element-only content but never touches mixed content (so inline text keeps its exact spacing).</summary>
    public static string Serialize(XDocument doc)
    {
        var sb = new StringBuilder("<?xml version='1.0' encoding='UTF-8'?>\r\n");
        Write(doc.Root!, 0, sb);
        sb.Append("\r\n");
        return sb.ToString();
    }

    private static void Write(XElement e, int level, StringBuilder sb)
    {
        var pad = new string(' ', level * 2);
        bool mixed = e.Nodes().Any(n => n is XText t && !string.IsNullOrWhiteSpace(t.Value));
        bool inlineOnly = e.Name.LocalName is "p" or "i" or "b" or "u" or "a" or "td" && !e.Elements().Any(c => c.Name.LocalName is "p" or "table" or "blockquote");
        if (mixed || inlineOnly || !e.HasElements)
        {
            sb.Append(pad).Append(e.ToString(SaveOptions.DisableFormatting));
            return;
        }
        sb.Append(pad).Append('<').Append(e.Name.LocalName);
        foreach (var a in e.Attributes()) sb.Append(' ').Append(a.Name.LocalName).Append("=\"").Append(System.Security.SecurityElement.Escape(a.Value)).Append('"');
        sb.Append(">\r\n");
        foreach (var c in e.Elements()) { Write(c, level + 1, sb); sb.Append("\r\n"); }
        sb.Append(pad).Append("</").Append(e.Name.LocalName).Append('>');
    }
}
