using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Splits body lines into sections (driven by the TOC order) and removes headings / footnotes from section text.</summary>
public static class BodyParser
{
    public static void Fill(List<PdfLine> body, List<TocItem> toc, ConversionOptions o, List<string> warn)
    {
        var secIdx = toc.Select((t, i) => (t, i)).Where(x => x.t.Kind == TocKind.Section).Select(x => x.i).ToList();
        var starts = new List<(int Line, int Sec, int Used, string Token)>();
        int cursor = 0;

        for (int i = 0; i < body.Count && cursor < secIdx.Count; i++)
        {
            if (!SectionToken.TryParse(body[i], out var tok, out var used, out var num)) continue;
            int found = -1;
            for (int j = cursor; j < Math.Min(cursor + 4, secIdx.Count); j++)
                if (toc[secIdx[j]].Number == num) { found = j; break; }
            if (found < 0) continue;
            if (found > cursor) warn.Add($"Sections not found in body: {string.Join(", ", secIdx.Skip(cursor).Take(found - cursor).Select(x => toc[x].Number))}");
            starts.Add((i, found, used, tok));
            cursor = found + 1;
        }
        if (cursor < secIdx.Count) warn.Add($"Body parsing stopped; first missing section is {toc[secIdx[cursor]].Number}.");

        for (int s = 0; s < starts.Count; s++)
        {
            var st = starts[s];
            var item = toc[secIdx[st.Sec]];
            var node = item.Node!;
            node.DisplayNumber = st.Token;

            int end = s + 1 < starts.Count ? starts[s + 1].Line : body.Count;
            var seg = new List<BodyLine>();
            if (body[st.Line].Words.Count > st.Used) seg.Add(new BodyLine { Line = body[st.Line], Skip = st.Used });
            for (int k = st.Line + 1; k < end; k++) seg.Add(new BodyLine { Line = body[k] });

            ExtractFootnotes(seg, node);

            if (s + 1 < starts.Count)
            {
                var pending = new List<TocItem>();
                for (int k = secIdx[st.Sec] + 1; k <= secIdx[starts[s + 1].Sec]; k++) pending.Add(toc[k]);
                TrimTail(seg, pending, o, warn, toc[secIdx[starts[s + 1].Sec]].Number);
            }
            node.Lines.AddRange(seg);
        }
    }

    private static void ExtractFootnotes(List<BodyLine> seg, SectionNode node)
    {
        int idx = seg.FindIndex(b => Regex.IsMatch(b.Text, @"^NOTE\s*[—–:-]"));
        if (idx < 0) return;
        int page = seg[idx].Line.Page;
        var foot = new List<BodyLine>();
        for (int i = idx; i < seg.Count && seg[i].Line.Page == page; i++) foot.Add(seg[i]);
        seg.RemoveRange(idx, foot.Count);

        string? cur = null;
        foreach (var f in foot)
        {
            var html = f.Html;
            if (f == foot[0]) { html = f.Line.HtmlFrom(1).Trim(); if (html.Length == 0) continue; }
            if (Regex.IsMatch(Regex.Replace(html, "<[^>]+>", ""), @"^[*†‡§]+\s*"))
            { if (cur != null) node.Footnotes.Add(cur); cur = html; }
            else cur = cur == null ? html : Normalizer.JoinHtml(new[] { cur, html });
        }
        if (cur != null) node.Footnotes.Add(cur);
    }

    /// <summary>Walk backwards over the segment tail and drop the lines that are really the next item's headings.</summary>
    private static void TrimTail(List<BodyLine> seg, List<TocItem> pending, ConversionOptions o, List<string> warn, string nextNumber)
    {
        var pend = pending.Select(p => (p.Kind, Key: Normalizer.Key(p.Text))).ToList();
        int total = pend.Count, j = seg.Count - 1, cut = seg.Count;
        string acc = "";
        while (j >= 0 && pend.Count > 0)
        {
            var cand = Normalizer.Key(seg[j].Text) + acc;
            var last = pend[^1].Key;
            if (cand == last) { pend.RemoveAt(pend.Count - 1); acc = ""; cut = j; j--; }
            else if (cand.Length < last.Length && last.EndsWith(cand)) { acc = cand; cut = j; j--; }
            else break;
        }
        if (pend.Count > 0) warn.Add($"Could not locate {pend.Count} heading line(s) before section {nextNumber}; check the end of the preceding section.");

        if (o.StripOrphanHeadings && pend.Count == 0 && total > 1)
        {
            for (int n = 0; n < 2 && j >= 0; n++)
            {
                var t = seg[j].Text.Trim();
                bool orphan = t.Length > 0 && t.Length < 75 && char.IsUpper(t[0]) && !Regex.IsMatch(t, @"[.;:,—)]$") && !Regex.IsMatch(t, @"^\(");
                if (!orphan) break;
                cut = j; j--;
            }
        }
        if (cut < seg.Count) seg.RemoveRange(cut, seg.Count - cut);
    }
}
