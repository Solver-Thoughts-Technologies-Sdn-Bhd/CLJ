using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EjtAdmin.Application.Features.EjtIssues;

namespace EjtAdmin.Infrastructure.Extraction;

public static class EjtPdfParser
{
    private static readonly Regex Noise = new(@"^\d{1,3}$|^\d{1,3}\s+Current Law Journal$|^Current Law Journal\s+\d{1,3}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AbstractStart = new(@"^Abstract\b", RegexOptions.Compiled);
    private static readonly Regex SubjectLabel = new(@"^[A-Z][A-Z &,'\-]{2,}:\s", RegexOptions.Compiled);
    private static readonly Regex DateLine = new(@"^\d{1,2}\s+[A-Z]+\s+\d{4}$", RegexOptions.Compiled);
    private static readonly Regex JudgmentTitle = new(@"^(GROUNDS OF )?JUDGMENT$", RegexOptions.Compiled);
    private static readonly Regex CourtLine = new(@"\b(COURT|MAHKAMAH)\b", RegexOptions.Compiled);
    private static readonly Regex ParaMarker = new(@"^(\[\d+\]\s|\(\d+\)(\([a-z]\))?|\([ivx]+\)\s|\([a-z]\)\s)", RegexOptions.Compiled);
    private static readonly Regex MarkerNoSpace = new(@"^(\(\d+\)(?:\([a-z]\))?)(?=[^\s(])", RegexOptions.Compiled);
    private static readonly Regex FileCitation = new(@"(\d{4})[^A-Za-z0-9]*CLJ[^A-Za-z0-9]*JT[^A-Za-z0-9]*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ExtractionResult Parse(IReadOnlyList<PdfLine> raw, string fileName, string fallbackCitation)
    {
        var res = new ExtractionResult();
        var d = res.Data;
        var lines = raw.Where(l => !Noise.IsMatch(l.Text.Trim())).ToList();

        var fm = FileCitation.Match(fileName);
        d.Citation = fm.Success ? $"[{fm.Groups[1].Value}] CLJ JT ({fm.Groups[2].Value})" : fallbackCitation;
        if (!fm.Success) res.Warnings.Add("Citation could not be read from the file name; the issue name was used instead.");
        d.CaseStatus = "Active";

        var subjStart = lines.FindIndex(l => AbstractStart.IsMatch(l.Text) || SubjectLabel.IsMatch(l.Text));
        var judgmentIdx = lines.FindIndex(l => JudgmentTitle.IsMatch(l.Text.Trim()));
        var metaEnd = subjStart >= 0 ? subjStart : (judgmentIdx >= 0 ? judgmentIdx : lines.Count);
        var meta = lines.Take(metaEnd).ToList();

        var courtI = meta.FindIndex(l => l.Text == l.Text.ToUpperInvariant() && CourtLine.IsMatch(l.Text));
        var caseI = meta.FindIndex(l => l.Text.StartsWith('['));
        if (courtI < 0) res.Warnings.Add("Court not found.");
        else
        {
            d.Title = Join(meta.Take(courtI));
            d.Court = meta[courtI].Text.Trim();
        }
        if (courtI >= 0 && caseI > courtI)
            d.Judges = string.Join("\n", meta.Skip(courtI + 1).Take(caseI - courtI - 1).Select(l => l.Text.Trim()));
        if (string.IsNullOrWhiteSpace(d.Title)) res.Warnings.Add("Title not found.");
        if (string.IsNullOrWhiteSpace(d.Judges)) res.Warnings.Add("Judge(s) not found.");

        var afterCase = caseI;
        if (caseI >= 0)
        {
            var caseLines = new List<PdfLine>();
            for (afterCase = caseI; afterCase < meta.Count; afterCase++)
            {
                caseLines.Add(meta[afterCase]);
                if (meta[afterCase].Text.TrimEnd().EndsWith(']')) break;
            }
            d.CaseNumber = Join(caseLines);
        }
        else res.Warnings.Add("Case number not found.");

        d.JudgmentDate = meta.Skip(Math.Max(afterCase + 1, 0)).Select(l => l.Text.Trim()).FirstOrDefault(t => DateLine.IsMatch(t)) ?? "";
        if (d.JudgmentDate == "") res.Warnings.Add("Date not found.");

        var headStart = metaEnd;
        if (subjStart >= 0)
        {
            var j = subjStart + 1;
            while (j < lines.Count && lines[j].ItalicRatio >= 0.9 && !JudgmentTitle.IsMatch(lines[j].Text.Trim())) j++;
            headStart = j;

            var paras = new List<List<PdfLine>> { new() };
            for (var k = subjStart; k < j; k++)
            {
                if (k > subjStart && SubjectLabel.IsMatch(lines[k].Text)) paras.Add(new());
                paras[^1].Add(lines[k]);
            }
            var sb = new StringBuilder();
            foreach (var p in paras)
            {
                var text = Join(p);
                var lm = SubjectLabel.Match(text);
                if (lm.Success)
                {
                    var label = text[..(lm.Length - 1)].Trim();
                    res.SubjectSections.Add(label.TrimEnd(':'));
                    sb.Append("<p><strong>").Append(Enc(label)).Append("</strong> ").Append(Enc(text[lm.Length..])).Append("</p>\n");
                }
                else
                {
                    if (AbstractStart.IsMatch(text)) res.SubjectSections.Add("Abstract");
                    sb.Append("<p>").Append(Enc(text)).Append("</p>\n");
                }
            }
            d.Subject = sb.ToString().TrimEnd();
        }
        else res.Warnings.Add("Abstract / subject sections not found.");

        if (judgmentIdx < 0)
        {
            res.Warnings.Add("The JUDGMENT title was not found, so Headnotes and Judgment could not be separated.");
            d.Headnotes = Render(lines.Skip(headStart).ToList(), headnotes: true);
        }
        else
        {
            d.Headnotes = Render(lines.Skip(headStart).Take(Math.Max(judgmentIdx - headStart, 0)).ToList(), headnotes: true);
            d.JudgmentHtml = Render(lines.Skip(judgmentIdx + 1).ToList(), headnotes: false);
        }
        if (string.IsNullOrWhiteSpace(d.JudgmentHtml)) res.Warnings.Add("Judgment text is empty.");
        return res;
    }

    private static string Render(IReadOnlyList<PdfLine> ls, bool headnotes)
    {
        if (ls.Count == 0) return "";
        var right = ls.GroupBy(l => l.Page).ToDictionary(g => g.Key, g => g.Max(l => l.X1));
        var left = ls.GroupBy(l => l.Page).ToDictionary(g => g.Key, g => g.Min(l => l.X0));
        var html = new StringBuilder();
        var cur = new List<PdfLine>();
        var listMode = false;
        PdfLine? prev = null;

        void Flush()
        {
            if (cur.Count == 0) return;
            var text = MarkerNoSpace.Replace(Join(cur), "$1 ");
            html.Append("<p>").Append(Enc(text)).Append("</p>\n");
            cur.Clear();
        }

        foreach (var l in ls)
        {
            if (l.BoldRatio >= 0.9)
            {
                Flush();
                var tag = headnotes ? "h5" : "h4";
                html.Append('<').Append(tag).Append('>').Append(Enc(Join(new[] { l }))).Append("</").Append(tag).Append(">\n");
                if (headnotes && Regex.IsMatch(l.Text.Trim(), @"referred to:?$", RegexOptions.IgnoreCase)) listMode = true;
                prev = null;
                continue;
            }

            bool startNew;
            if (cur.Count == 0) startNew = true;
            else if (listMode) startNew = l.X0 <= left[l.Page] + 4;
            else startNew = ParaMarker.IsMatch(l.Text) || (prev is not null && prev.X1 < right[prev.Page] - 12);

            if (startNew) Flush();
            cur.Add(l);
            prev = l;
        }
        Flush();
        return html.ToString().TrimEnd();
    }

    private static string Join(IEnumerable<PdfLine> ls)
    {
        var sb = new StringBuilder();
        foreach (var l in ls)
        {
            var t = l.Text.Trim();
            if (sb.Length > 0 && sb[^1] == '\u00AD') { sb[^1] = '-'; sb.Append(t); }
            else { if (sb.Length > 0) sb.Append(' '); sb.Append(t); }
        }
        return sb.ToString().Replace('\u00AD', '-').Trim();
    }

    private static string Enc(string s) => WebUtility.HtmlEncode(s);
}
