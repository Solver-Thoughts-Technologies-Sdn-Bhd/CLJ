using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using static XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services.PdfLineReader;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// "Laws of Malaysia" reprint layout (cover with "PU(A) 1/2026" + "Arrangement of Sections") -> MY_FS_PUB legislation XML model.
    /// NOT ROUTED by the file-type selection at the moment (PU(A)/PU(B) now use Parsers/PuaParser.cs and PubParser.cs for the
    /// gazette layout). Kept so this layout can be attached to a PU(A)/PU(B) variant later.
    /// </summary>
    internal sealed class FederalLegislationParser
    {
        private const string WebsiteList = "LAW,PRIME";
        private const string Category = "COM";
        private const string Country = "MALAYSIA";
        private const string Language = "ENGLISH";

        private static readonly Regex NumberRegex =
            new(@"PU\((?<kind>A|B)\)\s*(?<serial>\d+)/(?<year>\d{4})", RegexOptions.Compiled);

        private enum ParseState { Cover, Toc, Preamble, Section }

        public TaggedDocument Parse(List<PdfLineStructure> lines)
        {
            var model = ParseLegislation(lines);

            string rootName = model.Serial.Length > 0
                ? $"MY_FS_PUB_{model.Year}_{model.Serial.PadLeft(3, '0')}"
                : "MY_FS_PUB";

            var doc = new TaggedDocument
            {
                Number = model.Number,
                Title = model.Title,
                FileName = rootName + ".xml",
                Xml = WriteXml(model, rootName)
            };

            if (model.Sections.Count == 0) doc.Warnings.Add("No sections were detected (is there an 'Arrangement of Sections' list?).");
            if (model.Number.Length == 0) doc.Warnings.Add("Gazette number (PU(A)/PU(B)) not found.");
            return doc;
        }

        private LegislationModel ParseLegislation(List<PdfLineStructure> lines)
        {
            var model = new LegislationModel();
            var cover = new StringBuilder();
            var toc = new List<TocEntry>();
            var block = new List<PdfLineStructure>();

            var state = ParseState.Cover;
            bool tocPreambleSeen = false;
            bool expectNumber = false;
            int nextSection = 0;
            SectionModel? current = null;

            void FlushBlock()
            {
                if (block.Count == 0) return;
                string text = MergeLines(block);
                block.Clear();

                if (state == ParseState.Preamble) model.Preamble.Add(text);
                else current?.Paragraphs.Add(text);
            }

            void AddLine(PdfLineStructure l)
            {
                if (block.Count > 0 && StartsNewBlock(block[^1], l)) FlushBlock();
                block.Add(l);
            }

            foreach (var line in lines.Where(l => !l.InMargin))
            {
                string text = line.Text;

                if (text.StartsWith("This PDF Printed on", StringComparison.OrdinalIgnoreCase)) continue;
                if (text.Equals("LAWS OF MALAYSIA", StringComparison.OrdinalIgnoreCase)) continue;
                if (state != ParseState.Cover && Regex.IsMatch(text, @"^PU\((A|B)\)\s*\d+/\d{4}$")) continue;

                switch (state)
                {
                    case ParseState.Cover:
                        if (text.Equals("Arrangement of Sections", StringComparison.OrdinalIgnoreCase))
                        {
                            state = ParseState.Toc;
                            break;
                        }
                        cover.AppendLine(text);
                        break;

                    case ParseState.Toc:
                    {
                        if (text.Equals("Preamble", StringComparison.OrdinalIgnoreCase))
                        {
                            if (tocPreambleSeen) state = ParseState.Preamble;
                            else tocPreambleSeen = true;
                            break;
                        }

                        var m = Regex.Match(text, @"^(\d+[A-Z]?)\s+(\S.*)$");
                        if (m.Success)
                            toc.Add(new TocEntry { No = m.Groups[1].Value, Title = m.Groups[2].Value.Trim() });
                        else if (toc.Count > 0)
                            toc[^1].Title += " " + text;
                        break;
                    }

                    default:
                        if (nextSection < toc.Count && Normalize(text).Equals(Normalize(toc[nextSection].Title), StringComparison.OrdinalIgnoreCase))
                        {
                            FlushBlock();
                            var entry = toc[nextSection++];
                            current = new SectionModel { No = entry.No, Title = entry.Title };
                            model.Sections.Add(current);
                            state = ParseState.Section;
                            expectNumber = true;
                            break;
                        }

                        if (expectNumber && current != null)
                        {
                            expectNumber = false;
                            var nm = Regex.Match(text, "^" + Regex.Escape(current.No) + @"(?:\s+(?<rest>.*))?$");
                            if (nm.Success)
                            {
                                string rest = nm.Groups["rest"].Value.Trim();
                                if (rest.Length == 0) break;
                                line.Text = rest;
                                line.IsSectionStart = true;
                                AddLine(line);
                                break;
                            }
                        }

                        AddLine(line);
                        break;
                }
            }

            FlushBlock();

            ParseCover(model, cover.ToString());
            ParsePreamble(model);
            ParseInForce(model);

            return model;
        }

        private void ParseCover(LegislationModel model, string cover)
        {
            var numMatch = NumberRegex.Match(cover);
            if (numMatch.Success)
            {
                model.Number = $"PU({numMatch.Groups["kind"].Value}) {numMatch.Groups["serial"].Value}/{numMatch.Groups["year"].Value}";
                model.Kind = numMatch.Groups["kind"].Value;
                model.Serial = numMatch.Groups["serial"].Value;
                model.Year = numMatch.Groups["year"].Value;
            }

            var titleMatch = Regex.Match(cover,
                @"PU\((?:A|B)\)\s*\d+/\d{4}\s*(?<t>.+?)\s*(?=Date of Royal Assent|Date of Publication|\z)",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (titleMatch.Success) model.Title = Normalize(titleMatch.Groups["t"].Value);

            var typeMatch = Regex.Match(model.Title,
                @"\b(ORDER|REGULATIONS|REGULATION|RULES|NOTIFICATION|DIRECTION|DECLARATION|PROCLAMATION|GUIDELINES)\b",
                RegexOptions.IgnoreCase | RegexOptions.RightToLeft);
            if (typeMatch.Success) model.Type = typeMatch.Value.ToUpperInvariant();

            var subj = Regex.Match(cover, @"^\s*(?:Subject|SUBJ):\s*(?<s>.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (subj.Success) model.Subject = subj.Groups["s"].Value.Trim();

            model.RoyalAssent = ExtractDateAfter(cover, "Date of Royal Assent");
            model.TableInParliament = ExtractDateAfter(cover, "Date of Tabling");
            model.GazetteDate = ExtractDateAfter(cover, "Date of Publication in the Gazette");
        }

        private void ParsePreamble(LegislationModel model)
        {
            string preamble = string.Join(" ", model.Preamble);

            var m = Regex.Match(preamble,
                @"(?<title>(?:[A-Z][\w'&-]*\s+)+Act\s+\d{4})\s*\[Act\s+(?<no>\d+)\]");
            if (m.Success)
            {
                model.PrincipalActTitle = Normalize(m.Groups["title"].Value);
                model.PrincipalActNo = "Act " + m.Groups["no"].Value;
            }
        }

        private void ParseInForce(LegislationModel model)
        {
            var rx = new Regex(
                @"(?:come[s]?\s+into\s+(?:operation|force)|(?:have|take[s]?)\s+effect)\s+(?:on|from)\s+(?:the\s+)?(?<v>.+?)\s*\.?$",
                RegexOptions.IgnoreCase);

            foreach (var para in model.Sections.SelectMany(s => s.Paragraphs))
            {
                var m = rx.Match(para);
                if (m.Success)
                {
                    model.InForceFrom = m.Groups["v"].Value.Trim();
                    return;
                }
            }
        }

        private string WriteXml(LegislationModel m, string rootName)
        {
            var settings = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = false, Encoding = Encoding.UTF8 };

            using var stringWriter = new Utf8StringWriter();
            using (var w = XmlWriter.Create(stringWriter, settings))
            {
                w.WriteStartDocument();
                w.WriteStartElement(rootName);
                w.WriteStartElement("LEGISLATION");
                w.WriteAttributeString("LEVEL", "FEDERALPUB");

                WriteElement(w, "WEBSITELIST", WebsiteList);
                WriteElement(w, "TYPE", m.Type);
                WriteElement(w, "SUBJECT", m.Subject);
                WriteElement(w, "CATEGORY", Category);
                WriteElement(w, "COUNTRY", Country);
                WriteElement(w, "LANGUAGE", Language);
                WriteElement(w, "ROYALASSENT", m.RoyalAssent);
                WriteElement(w, "TABLEINPARLIAMENT", m.TableInParliament);
                WriteElement(w, "NUMBER", m.Number);
                WriteElement(w, "TITLE", m.Title);
                WriteElement(w, "PRINCIPALACTNO", m.PrincipalActNo);
                WriteElement(w, "PRINCIPALACTTITLE", m.PrincipalActTitle);
                WriteElement(w, "INFORCEFROM", m.InForceFrom);
                WriteElement(w, "GAZETTEDATE", m.GazetteDate);

                w.WriteStartElement("PREAMBLE");
                if (m.Preamble.Count == 0) WriteElement(w, "p", string.Empty);
                foreach (var p in m.Preamble) WriteElement(w, "p", p);
                w.WriteEndElement();

                foreach (var s in m.Sections)
                {
                    w.WriteStartElement("SECTION");

                    w.WriteStartElement("p");
                    w.WriteStartElement("b");
                    WriteElement(w, "SNO", s.No);
                    WriteElement(w, "ST", s.Title);
                    w.WriteEndElement();
                    w.WriteEndElement();

                    if (s.Paragraphs.Count == 0) WriteElement(w, "p", string.Empty);
                    foreach (var p in s.Paragraphs) WriteElement(w, "p", p);

                    w.WriteEndElement();
                }

                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndDocument();
            }

            return stringWriter.ToString();
        }

        private static void WriteElement(XmlWriter w, string name, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                w.WriteStartElement(name);
                w.WriteEndElement();
            }
            else
            {
                w.WriteElementString(name, value);
            }
        }

        private sealed class Utf8StringWriter : StringWriter
        {
            public override Encoding Encoding => Encoding.UTF8;
        }

        // ---- Federal models ----
        private sealed class TocEntry
        {
            public string No { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
        }

        private sealed class SectionModel
        {
            public string No { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public List<string> Paragraphs { get; } = new();
        }

        private sealed class LegislationModel
        {
            public string Kind { get; set; } = string.Empty;
            public string Serial { get; set; } = string.Empty;
            public string Year { get; set; } = string.Empty;
            public string Type { get; set; } = string.Empty;
            public string Subject { get; set; } = string.Empty;
            public string RoyalAssent { get; set; } = string.Empty;
            public string TableInParliament { get; set; } = string.Empty;
            public string Number { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string PrincipalActNo { get; set; } = string.Empty;
            public string PrincipalActTitle { get; set; } = string.Empty;
            public string InForceFrom { get; set; } = string.Empty;
            public string GazetteDate { get; set; } = string.Empty;
            public List<string> Preamble { get; } = new();
            public List<SectionModel> Sections { get; } = new();
        }
    }
}
