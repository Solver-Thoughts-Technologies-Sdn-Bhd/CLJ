using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using static XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services.PdfLineReader;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Shared engine for gazette-printed subsidiary legislation "P.U. (A) 268." / "P.U. (B) 123." (Malay version
    /// followed by the English version of every instrument in the PDF). <see cref="PuaParser"/> and <see cref="PubParser"/>
    /// are the two concrete parsers: each lives in its own file and states its own kind letter, XML level, root prefix and
    /// type codes - override anything that differs for that kind.
    /// Only the version in the selected language is converted.
    /// </summary>
    public abstract class GazetteInstrumentParserBase : IDocumentParser
    {
        // ---- Fixed values / conventions taken from the sample MY_FS_PUA_2025_268.xml ----
        private const string WebsiteList = "CLJLAW,CLJPRIME";
        private const string Category = "CLJCOM";
        private const string Country = "MALAYSIA";

        // The sample 268 has no commencement clause and INFORCEFROM = gazette date + 1 day.
        private const int DefaultInForceOffsetDays = 1;

        // TYPE codes. Only ORDER = ORD is confirmed by the PU(A) sample - add the others in the concrete parser.
        private static readonly Dictionary<string, string> DefaultTypeCodes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ORDER"] = "ORD",
            ["PERINTAH"] = "ORD"
        };

        private static readonly string[] MsMonthNames =
            { "Januari", "Februari", "Mac", "April", "Mei", "Jun", "Julai", "Ogos", "September", "Oktober", "November", "Disember" };

        // ---- Patterns ----
        // kind-specific (built in the constructor from the kind letter A / B)
        private readonly Regex _heading;
        private readonly Regex _otherKindHeading;
        private readonly Regex _rangeHeading;
        private readonly Regex _coverNoise;

        private static readonly Regex GazetteLine = new(@"(?<d>\d{1,2})\s*hb\s+(?<m>[A-Za-z]+)\s+(?<y>\d{4})", RegexOptions.IgnoreCase);
        private static readonly Regex PageNumber = new(@"^\d{3,5}$");
        private static readonly Regex ActHeading = new(@"^[A-Z][A-Z'&,\-]*(?:\s+[A-Z][A-Z'&,\-]*)+(?:\s+\d{4}(?:-\d{4})?)?$");
        private static readonly Regex PreambleMarker = new(@"^(?<en>(?:In\s+exercise\s+of\s+the\s+powers|Pursuant\s+to\s+))|^(?<ms>(?:Pada\s+menjalankan\s+kuasa|Menurut\s+))", RegexOptions.IgnoreCase);
        private static readonly Regex MadeLine = new(@"^(Made|Dibuat|Diperbuat|Dated|Bertarikh)\s+(?:(?:pada|on|the|this)\s+)*\d{1,2}(?:hb|st|nd|rd|th)?\s+[A-Za-z]+\s+\d{4}\.?$", RegexOptions.IgnoreCase);
        private static readonly Regex ScheduleHeading = new(@"^((FIRST |SECOND |THIRD )?SCHEDULE|JADUAL( PERTAMA| KEDUA| KETIGA)?|(?:APPENDIX|LAMPIRAN)(?:\s+[A-Z0-9]+)?)$", RegexOptions.IgnoreCase);
        private static readonly Regex TocStart = new(@"^(SUSUNAN\s+(?:ATURAN|PERATURAN|KAEDAH)|ARRANGEMENT\s+OF\s+(?:ORDERS|RULES|REGULATIONS))\b", RegexOptions.IgnoreCase);
        private static readonly Regex OrderHeading = new(@"^(?:Aturan|Order)\s+\d+[A-Z]?\b", RegexOptions.IgnoreCase);
        private static readonly Regex SectionStart = new(@"^(?<no>\d+)(?<sfx>[A-Z]?)\s?\.\s+(?<rest>\S.*)$");
        private static readonly Regex SectionNumberOnly = new(@"^(?<no>\d+)(?<sfx>[A-Z]?)\s?\.$");
        private static readonly Regex WrappedRuleCitation = new(@"^(?:k|r)\.\s*\d+[A-Z]?\)", RegexOptions.IgnoreCase);
        private static readonly Regex ItemMarker = new(@"^\((?<m>[a-z]{1,4})\)\s+(?<rest>.*)$", RegexOptions.Singleline);
        private static readonly Regex OwnBlock = new(@"^(where|iaitu|[A-Z]\s*[–—-]\s*[A-Z]\s*=\s*[A-Z])$", RegexOptions.IgnoreCase);
        private static readonly Regex VariableDef = new(@"^[A-Z]\s+(?:is|ialah)\s");
        private static readonly Regex DefinitionPara = new(@"^(?<term>[""\u201C][^""\u201D]+[""\u201D])\s+(?<rest>(?:ertinya|bermaksud|termasuk|mempunyai\s+erti|means|includes|has\s+the\s+(?:same\s+)?meaning)\b.*)$", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex Citation = new(@"(?:may\s+be\s+cited\s+as\s+the|boleh\s*lah\s+dinamakan)\s+(?<t>.+?)\.?$", RegexOptions.Singleline | RegexOptions.IgnoreCase);

        private enum Stage { Outside, Title, Body, Schedule, Signature }

        private sealed class ScheduleInfo
        {
            public string Heading = "";
            public int FirstPage;
            public int LastPage;
        }

        private sealed class Section
        {
            public string No = "";
            public string Title = "";
            public List<string> Paragraphs = new();
        }

        private sealed class InstrumentVersion
        {
            public string Number = "";
            public DocLanguage Language = DocLanguage.English;
            public List<string> TitleLines = new();
            public List<string> Preamble = new();
            public List<Section> Sections = new();
            public List<ScheduleInfo> Schedules = new();
            public List<PdfLineStructure> Block = new();
            public int LastSectionNo;
            public bool ExpectNumber;
            public bool InToc;
            public string PendingOrderPrefix = "";
            public List<string> Warnings = new();
        }

        private readonly PrincipalActRegistry _registry;

        /// <summary>"A" or "B".</summary>
        protected string KindLetter { get; }

        protected GazetteInstrumentParserBase(PrincipalActRegistry registry, string kindLetter)
        {
            _registry = registry;
            KindLetter = kindLetter;

            string k = Regex.Escape(kindLetter);
            string other = Regex.Escape(kindLetter == "A" ? "B" : "A");

            //_heading = new Regex(@"^P\.U\.\s*\(" + k + @"\)\s*(?<n>\d+)\.$", RegexOptions.IgnoreCase);
            _heading = new Regex(@"^(?:\d{3,5}\s+)?P\s*\.\s*U\s*\.\s*\(" + k + @"\)\s*(?<n>\d{1,4})\.?(?:\s+\d{3,5})?$", RegexOptions.IgnoreCase);
            _otherKindHeading = new Regex(@"^(?:\d{3,5}\s+)?P\.U\.\s*\(" + other + @"\)\s*\d+\.?(?:\s+\d{3,5})?$", RegexOptions.IgnoreCase);
            _rangeHeading = new Regex(@"^P\.U\.\s*\(" + k + @"\)\s*\d+\s*-\s*\d+\.$", RegexOptions.IgnoreCase);
            _coverNoise = new Regex(
                @"^(M\s?A\s?L\s?A\s?Y\s?S\s?I\s?A|Warta Kerajaan|(?:[A-Z] ){5,}[A-Z]|DITERBITKAN DENGAN KUASA|(?:HIS MAJESTY.S )?GOVERNMENT GAZETTE|PUBLISHED BY AUTHORITY|PERUNDANGAN \(" + k + @"\)|Jil\. \d+|No\. \d+|\d{1,2}hb .+ TAMBAHAN No\. \d+)$",
                RegexOptions.IgnoreCase);
        }

        // ---- what differs between PU(A) and PU(B): the concrete parsers override these ----
        public abstract DocumentKind Kind { get; }

        /// <summary>LEVEL attribute of &lt;LEGISLATION&gt;, e.g. FEDERALPUA.</summary>
        protected abstract string Level { get; }

        protected abstract string RootPrefixEnglish { get; }
        protected abstract string RootPrefixMalay { get; }

        protected virtual IReadOnlyDictionary<string, string> TypeCodes => DefaultTypeCodes;

        public bool IsImplemented => true;

        private string Label => $"PU({KindLetter})";

        // =====================================================================
        // Validation rules (run before anything is converted)
        // =====================================================================
        public virtual ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            string other = KindLetter == "A" ? "B" : "A";

            // 1. the file must be of this kind
            bool hasHeading = lines.Any(l => _heading.IsMatch(l.Text));
            bool hasOtherKind = lines.Any(l => _otherKindHeading.IsMatch(l.Text));

            if (!hasHeading)
            {
                result.Errors.Add(hasOtherKind
                    ? $"This file contains \"P.U. ({other}) nnn.\" headings, not \"P.U. ({KindLetter}) nnn.\". Choose the type PU({other}) instead of {Label}."
                    : $"No \"P.U. ({KindLetter}) nnn.\" heading was found - this does not look like a {Label} gazette.");
                return result;
            }

            if (hasOtherKind)
                result.Warnings.Add($"The file also contains P.U. ({other}) headings; only {Label} instruments are converted.");

            // 2. the version in the selected language must exist
            bool hasEnglish = lines.Any(l => PreambleMarker.Match(l.Text) is { Success: true } m && m.Groups["en"].Success);
            bool hasMalay = lines.Any(l => PreambleMarker.Match(l.Text) is { Success: true } m && m.Groups["ms"].Success);

            if (language == DocLanguage.English && !hasEnglish)
                result.Errors.Add(hasMalay
                    ? "English was selected but only the Malay version (\"Pada menjalankan kuasa...\") was found. Select Malay."
                    : "No preamble (\"In exercise of the powers...\") was found - the English version could not be located.");
            else if (language == DocLanguage.Malay && !hasMalay)
                result.Errors.Add(hasEnglish
                    ? "Malay was selected but only the English version (\"In exercise of the powers...\") was found. Select English."
                    : "No preamble (\"Pada menjalankan kuasa...\") was found - the Malay version could not be located.");

            // 3. the cover must carry the gazette date
            if (FindGazetteDate(lines) == null)
                result.Warnings.Add("The gazette date (\"25hb Ogos 2025 TAMBAHAN No. 30\") was not found on the cover - GAZETTEDATE and INFORCEFROM will be empty.");

            // 4. at least one instrument title block (all-capital act heading)
            if (!lines.Any(l => ActHeading.IsMatch(l.Text)))
                result.Warnings.Add("No all-capital act heading (e.g. \"SOLID WASTE AND PUBLIC CLEANSING MANAGEMENT ACT 2007\") was found.");

            return result;
        }

        // =====================================================================
        // Entry point
        // =====================================================================
        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            DateTime? gazette = FindGazetteDate(lines);

            var versions = new List<InstrumentVersion>();
            InstrumentVersion? cur = null;
            var stage = Stage.Outside;
            string? lastNumber = null;

            foreach (var line in lines)
            {
                string text = line.Text;

                // ---- P.U. (A) 268. = item heading (first BM page) or running header (later pages) ----
                var hm = _heading.Match(text);
                if (hm.Success) { lastNumber = hm.Groups["n"].Value; continue; }
                if (_rangeHeading.IsMatch(text)) continue;

                // ---- noise: page numbers, inline running headers, and the gazette cover ----
                if (PageNumber.IsMatch(text) || _coverNoise.IsMatch(text)) continue;
                text = StripInlineRunningHeader(text);
                if (text.Length == 0) continue;
                line.Text = text;

                switch (stage)
                {
                    // Waiting for the title block of the next order: an upper-case act heading
                    case Stage.Outside:
                    case Stage.Signature:
                        if (ActHeading.IsMatch(text) && (stage == Stage.Signature || lastNumber != null))
                        {
                            cur = new InstrumentVersion { Number = lastNumber ?? "" };
                            cur.TitleLines.Add(text);
                            versions.Add(cur);
                            stage = Stage.Title;
                        }
                        break;

                    // Act heading + order title, until "In exercise of the powers..." / "Pada menjalankan kuasa..."
                    case Stage.Title:
                    {
                        var pm = PreambleMarker.Match(text);
                        if (pm.Success)
                        {
                            cur!.Language = pm.Groups["ms"].Success ? DocLanguage.Malay : DocLanguage.English;
                            cur.InToc = false;
                            stage = Stage.Body;
                            AddLine(cur, line);
                        }
                        else if (TocStart.IsMatch(text))
                        {
                            cur!.InToc = true;
                        }
                        else if (!cur!.InToc)
                        {
                            cur!.TitleLines.Add(text);
                        }
                        break;
                    }

                    case Stage.Body:
                        if (MadeLine.IsMatch(text))
                        {
                            FlushBlock(cur!);
                            stage = Stage.Signature;
                        }
                        else if (ScheduleHeading.IsMatch(text))
                        {
                            FlushBlock(cur!);
                            cur!.Schedules.Add(new ScheduleInfo { Heading = text, FirstPage = line.PageNumber, LastPage = line.PageNumber });
                            stage = Stage.Schedule;
                        }
                        else if (KindLetter == "B" && cur!.Language == DocLanguage.Malay && cur.Sections.Count == 0
                                 && ActHeading.IsMatch(text))
                        {
                            // Older bilingual PU(B) notices place the English Act heading immediately after the Malay preamble
                            FlushBlock(cur);
                            cur = new InstrumentVersion { Number = lastNumber ?? "" };
                            cur.TitleLines.Add(text);
                            versions.Add(cur);
                            stage = Stage.Title;
                        }
                        else HandleBodyLine(cur!, line);
                        break;

                    // The Schedule table is not converted - only its pages are recorded
                    case Stage.Schedule:
                        if (MadeLine.IsMatch(text)) stage = Stage.Signature;
                        else if (ScheduleHeading.IsMatch(text))
                            cur!.Schedules.Add(new ScheduleInfo { Heading = text, FirstPage = line.PageNumber, LastPage = line.PageNumber });
                        else cur!.Schedules[^1].LastPage = line.PageNumber;
                        break;
                }
            }

            if (cur != null) FlushBlock(cur);

            if (gazette == null)
                result.Notes.Add("The Gazette date (\"25hb Ogos 2025 TAMBAHAN ...\") was not found on the cover.");

            foreach (var v in versions)
            {
                if (v.Language != language)
                {
                    result.Notes.Add($"Skipped the {v.Language} version of P.U. ({KindLetter}) {v.Number} (the selected language is {language}).");
                    continue;
                }

                var document = BuildDocument(v, gazette);

                // last check: never hand out XML that is not well-formed
                try
                {
                    XDocument.Parse(document.Xml);
                }
                catch (System.Xml.XmlException ex)
                {
                    result.ValidationErrors.Add($"The XML generated for {document.Number} is not well-formed ({ex.Message}).");
                    continue;
                }

                result.Documents.Add(document);
            }
        }

        // =====================================================================
        // Body processing
        // =====================================================================
        private void HandleBodyLine(InstrumentVersion v, PdfLineStructure line)
        {
            string text = Regex.Replace(line.Text, @"\bAtuRAn\b", "Aturan", RegexOptions.IgnoreCase);
            line.Text = text;

            // Order / Aturan headings (e.g. "Aturan 1A", "Order 2") reset rule numbering to 1
            if (OrderHeading.IsMatch(text))
            {
                FlushBlock(v);
                v.LastSectionNo = 0;
                v.PendingOrderPrefix = text.Trim();
                return;
            }

            // "2. The Minister ..." = start of a section; the lines before it are its heading
            var sm = SectionStart.Match(text);
            if (!sm.Success) sm = SectionNumberOnly.Match(text);
            if (sm.Success && !WrappedRuleCitation.IsMatch(sm.Groups["rest"].Value.Trim())
                && int.TryParse(sm.Groups["no"].Value, out int no)
                && (no == v.LastSectionNo + 1 || (sm.Groups["sfx"].Value.Length > 0 && no == v.LastSectionNo)))
            {
                string heading = PopHeading(v.Block);
                if (!string.IsNullOrEmpty(v.PendingOrderPrefix))
                {
                    heading = string.IsNullOrEmpty(heading) ? v.PendingOrderPrefix : $"{v.PendingOrderPrefix} — {heading}";
                    v.PendingOrderPrefix = "";
                }
                FlushBlock(v);

                v.LastSectionNo = no;
                var section = new Section { No = sm.Groups["no"].Value + sm.Groups["sfx"].Value + ".", Title = heading };
                if (heading.Length == 0) v.Warnings.Add($"No heading found for section {section.No}");
                v.Sections.Add(section);

                string rest = sm.Groups["rest"].Value.Trim();
                if (rest.Length > 0)
                {
                    line.Text = rest;
                    line.IsSectionStart = true;
                    v.Block.Add(line);
                }
                return;
            }

            AddLine(v, line);
        }

        private void AddLine(InstrumentVersion v, PdfLineStructure line)
        {
            string t = line.Text;

            // "where", "iaitu" and the formula "A – B = C" are paragraphs of their own
            if (OwnBlock.IsMatch(t))
            {
                FlushBlock(v);
                v.Block.Add(line);
                FlushBlock(v);
                return;
            }

            // "A is the amount ...", "B ialah ..." each define one variable
            if (VariableDef.IsMatch(t) && v.Block.Count > 0) FlushBlock(v);

            if (v.Block.Count > 0 && StartsNewBlock(v.Block[^1], line)) FlushBlock(v);
            v.Block.Add(line);
        }

        private static string PopHeading(List<PdfLineStructure> block)
        {
            var heading = new List<string>();

            while (block.Count > 0 && heading.Count < 3)
            {
                string t = block[^1].Text;
                string trimmed = t.TrimEnd();
                bool terminal = trimmed.Length == 0 || ".;:,—–-?!".IndexOf(trimmed[^1]) >= 0;
                if (terminal || ListMarker.IsMatch(t) || t.StartsWith("[")) break;

                heading.Insert(0, t);
                block.RemoveAt(block.Count - 1);
            }

            return string.Join(" ", heading);
        }

        private void FlushBlock(InstrumentVersion v)
        {
            if (v.Block.Count == 0) return;

            string text = MergeLines(v.Block);
            v.Block.Clear();

            if (v.Sections.Count == 0) v.Preamble.Add(text);
            else v.Sections[^1].Paragraphs.Add(text);
        }

        // =====================================================================
        // Gazette date (cover: "25hb Ogos 2025 TAMBAHAN No. 30")
        // =====================================================================
        protected static DateTime? FindGazetteDate(List<PdfLineStructure> lines)
        {
            foreach (var line in lines)
            {
                var m = GazetteLine.Match(line.Text);
                if (!m.Success) continue;

                int month = Array.FindIndex(MsMonthNames, n => n.Equals(m.Groups["m"].Value, StringComparison.OrdinalIgnoreCase)) + 1;
                if (month == 0) continue;

                int day = int.Parse(m.Groups["d"].Value);
                int year = int.Parse(m.Groups["y"].Value);
                if (day >= 1 && day <= DateTime.DaysInMonth(year, month))
                    return new DateTime(year, month, day);
            }

            return null;
        }

        private static string FormatDate(DateTime d, DocLanguage language) =>
            language == DocLanguage.Malay
                ? $"{d.Day} {MsMonthNames[d.Month - 1]} {d.Year}"
                : d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

        // =====================================================================
        // InstrumentVersion -> document
        // =====================================================================
        private TaggedDocument BuildDocument(InstrumentVersion v, DateTime? gazette)
        {
            bool ms = v.Language == DocLanguage.Malay;
            string preambleText = string.Join(" ", v.Preamble);

            // ---- TITLE: the citation clause is the cleanest source ("... may be cited as the <TITLE>.") ----
            string title = "";
            foreach (var para in v.Sections.SelectMany(s => s.Paragraphs))
            {
                var cm = Citation.Match(para);
                if (cm.Success) { title = Normalize(cm.Groups["t"].Value).ToUpperInvariant(); break; }
            }
            if (title.Length == 0)
            {
                // fallback: instrument title lines (prefer lines after Act lines or matching instrument keywords)
                var instLines = v.TitleLines.SkipWhile(l => IsUpperLine(l) || Regex.IsMatch(l, @"^(?:Act|Akta|Ordinan|Ordinance)\s+", RegexOptions.IgnoreCase)).ToList();
                if (instLines.Count == 0) instLines = v.TitleLines.SkipWhile(IsUpperLine).ToList();
                title = Normalize(string.Join(" ", instLines)).ToUpperInvariant();
                v.Warnings.Add("Title was taken from the title block because no citation clause was found - check it for split words.");
            }

            // ---- principal act(s) ----
            var actTitleLines = v.TitleLines.TakeWhile(l =>
                IsUpperLine(l) && !Regex.IsMatch(l, @"\b(KAEDAH-KAEDAH|RULES|PERATURAN-PERATURAN|REGULATIONS|PERINTAH|ORDER)\b", RegexOptions.IgnoreCase)
                || Regex.IsMatch(l, @"^(?:Act|Akta|Ordinan|Ordinance)\s+", RegexOptions.IgnoreCase)).ToList();
            if (actTitleLines.Count == 0) actTitleLines = v.TitleLines.TakeWhile(IsUpperLine).ToList();
            string actTitle = Normalize(string.Join("; ", actTitleLines)).ToUpperInvariant();

            var actMatches = Regex.Matches(preambleText, @"\[(?:Act|Akta)\s+(?<n>\d+)\]", RegexOptions.IgnoreCase)
                .Select(m => (ms ? "AKTA " : "ACT ") + m.Groups["n"].Value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            string actNo = actMatches.Count > 0 ? string.Join("; ", actMatches) : "";
            if (actNo.Length == 0) v.Warnings.Add("Principal act number ([Act 672]) not found in the preamble.");
            if (actTitle.Length == 0) v.Warnings.Add("Principal act title not found in the title block.");

            // ---- SUBJECT comes from the registry (it is not in the PDF) ----
            string subject = "";
            foreach (var candidateAct in actTitleLines)
            {
                var info = _registry.Find(Normalize(candidateAct));
                if (info != null && info.Subject.Length > 0) { subject = info.Subject; break; }
            }
            if (subject.Length == 0 && actTitle.Length > 0) v.Warnings.Add($"No SUBJECT for '{actTitle}' - add it to Data/principal-acts.json (field \"subject\").");

            // ---- TYPE ----
            string type = "";
            foreach (var key in TypeCodes.Keys)
            {
                if (Regex.IsMatch(title, $@"\b{Regex.Escape(key)}\b", RegexOptions.IgnoreCase)) { type = TypeCodes[key]; break; }
            }
            if (type.Length == 0) v.Warnings.Add($"TYPE code not configured for this kind of instrument (add it to TypeCodes in the {Label} parser).");

            // ---- dates ----
            string gazetteText = gazette.HasValue ? FormatDate(gazette.Value, v.Language) : "";
            string inForce = FindInForce(v);
            if (inForce.Length == 0 && gazette.HasValue)
            {
                inForce = FormatDate(gazette.Value.AddDays(DefaultInForceOffsetDays), v.Language);
                v.Warnings.Add($"No commencement date in the text: INFORCEFROM was set to the gazette date + {DefaultInForceOffsetDays} day (rule taken from the sample).");
            }
            else if (inForce.Length == 0) v.Warnings.Add("INFORCEFROM could not be determined.");

            // ---- number / root ----
            string year = gazette.HasValue ? gazette.Value.Year.ToString() : "";
            string number = v.Number.Length > 0 ? $"PU({KindLetter}) {v.Number}/{year}" : "";
            if (v.Number.Length == 0) v.Warnings.Add($"P.U. ({KindLetter}) number not found.");
            string root = $"{(ms ? RootPrefixMalay : RootPrefixEnglish)}_{year}_{v.Number.PadLeft(3, '0')}";

            if (v.Sections.Count == 0) v.Warnings.Add("No sections were detected.");

            for (int i = 0; i < v.Schedules.Count; i++)
            {
                var s = v.Schedules[i];
                v.Warnings.Add($"{s.Heading} is on page {s.FirstPage}{(s.LastPage != s.FirstPage ? "-" + s.LastPage : "")} of the PDF - save those pages as legislation/{ScheduleFile(root, i, v.Schedules.Count)}.");
            }

            var doc = new TaggedDocument
            {
                Number = number,
                Title = title,
                FileName = root + ".xml",
                Xml = WriteXml(v, root, ms ? "MALAY" : "ENGLISH", type, subject, number, title, actNo, actTitle, inForce, gazetteText)
            };
            doc.Warnings.AddRange(v.Warnings);
            return doc;
        }

        private static bool IsUpperLine(string s) =>
            s.Any(char.IsLetter) && s == s.ToUpperInvariant() && !s.Contains('[');

        private static string ScheduleFile(string root, int index, int count) =>
            count == 1 ? $"{root}_SCHEDULE.pdf" : $"{root}_SCHEDULE{index + 1}.pdf";

        private static string FindInForce(InstrumentVersion v)
        {
            var rx = new Regex(
                @"(?:come[s]?\s+into\s+(?:operation|force)|(?:have|take[s]?)\s+effect)\s+(?:on|from)\s+(?<v>.+?)\s*\.?$"
                + @"|(?:mula\s+berkuat\s+kuasa|berkuat\s+kuasa)\s+(?:pada|mulai)\s+(?<v>.+?)\s*\.?$",
                RegexOptions.IgnoreCase);

            foreach (var para in v.Sections.SelectMany(s => s.Paragraphs))
            {
                var m = rx.Match(para);
                if (!m.Success) continue;

                string date = FindDate(m.Groups["v"].Value);
                if (date.Length > 0) return date;
            }

            return string.Empty;
        }

        // =====================================================================
        // XML (laid out like the sample: Serna-style indentation, <X/> for empty tags)
        // =====================================================================
        private string WriteXml(InstrumentVersion v, string root, string language, string type, string subject,
            string number, string title, string actNo, string actTitle, string inForce, string gazette)
        {
            var sb = new StringBuilder();
            void Line(int indent, string s) => sb.Append(' ', indent * 2).Append(s).Append('\n');
            void Elem(int indent, string name, string value) =>
                Line(indent, string.IsNullOrEmpty(value) ? $"<{name}/>" : $"<{name}>{Escape(value)}</{name}>");

            sb.Append("<?xml version='1.0' encoding='UTF-8'?>\n");
            sb.Append("<!-- This document was created with CLJ Auto XML Tag Engine. --><").Append(root).Append(">\n");
            Line(1, $"<LEGISLATION LEVEL=\"{Level}\">");
            Elem(2, "WEBSITELIST", WebsiteList);
            Elem(2, "TYPE", type);
            Elem(2, "SUBJECT", subject);
            Elem(2, "CATEGORY", Category);
            Elem(2, "COUNTRY", Country);
            Elem(2, "LANGUAGE", language);
            Elem(2, "ROYALASSENT", "");
            Elem(2, "TABLEINPARLIAMENT", "");
            Elem(2, "NUMBER", number);
            Elem(2, "TITLE", title);
            Elem(2, "PRINCIPALACTNO", actNo);
            Elem(2, "PRINCIPALACTTITLE", actTitle);
            Elem(2, "INFORCEFROM", inForce);
            Elem(2, "GAZETTEDATE", gazette);

            // ---- PREAMBLE ("In exercise..." -> "IN exercise...") ----
            Line(2, "<PREAMBLE>");
            if (v.Preamble.Count == 0) Line(3, "<p/>");
            for (int i = 0; i < v.Preamble.Count; i++)
            {
                string text = i == 0
                    ? Regex.Replace(v.Preamble[i], @"^\w+", m => m.Value.ToUpperInvariant())
                    : v.Preamble[i];
                Line(3, $"<p>{Inline(text)}</p>");
            }
            Line(2, "</PREAMBLE>");

            // ---- SECTIONS ----
            foreach (var s in v.Sections)
            {
                Line(2, "<SECTION>");
                Line(3, "<p>");
                Line(4, "<b>");
                Line(5, $"<SNO>{Escape(s.No)}</SNO>");
                Line(5, $"<ST>{Inline(s.Title)}</ST>");
                Line(4, "</b>");
                Line(3, "</p>");

                int i = 0;
                while (i < s.Paragraphs.Count)
                {
                    if (ItemMarker.IsMatch(s.Paragraphs[i]))
                    {
                        // consecutive (a), (b), (c) ... items go into one <blockquote> (same convention as the enactments)
                        Line(3, "<blockquote>");
                        while (i < s.Paragraphs.Count && ItemMarker.IsMatch(s.Paragraphs[i]))
                        {
                            var m = ItemMarker.Match(s.Paragraphs[i]);
                            Line(4, $"<p><i>({m.Groups["m"].Value})</i> {Inline(m.Groups["rest"].Value)}</p>");
                            i++;
                        }
                        Line(3, "</blockquote>");
                    }
                    else
                    {
                        var dm = DefinitionPara.Match(s.Paragraphs[i]);
                        if (dm.Success)
                        {
                            Line(3, "<DEFINITION>");
                            Line(4, $"<p><TERM>{Inline(dm.Groups["term"].Value)}</TERM> {Inline(dm.Groups["rest"].Value)}</p>");
                            Line(3, "</DEFINITION>");
                        }
                        else
                        {
                            Line(3, $"<p>{Paragraph(s.Paragraphs[i])}</p>");
                        }
                        i++;
                    }
                }

                Line(2, "</SECTION>");
            }

            // ---- SCHEDULE: not converted, linked to a separate PDF ----
            for (int i = 0; i < v.Schedules.Count; i++)
            {
                Line(2, "<SCHEDULE>");
                Line(3, "<p align=\"center\">");
                Line(4, $"<SCHEDULENO>{Escape(v.Schedules[i].Heading)}</SCHEDULENO>");
                Line(3, "</p>");
                Line(3, "<p align=\"center\">");
                Line(4, "<i>");
                Line(5, $"<a href=\"legislation/{ScheduleFile(root, i, v.Schedules.Count)}\">Click here to view full Schedule</a>");
                Line(4, "</i>");
                Line(3, "</p>");
                Line(2, "</SCHEDULE>");
            }

            Line(1, "</LEGISLATION>");
            sb.Append("</").Append(root).Append('>');
            return sb.ToString();
        }

        private string StripInlineRunningHeader(string text)
        {
            string cleaned = Regex.Replace(text, $@"(?:^\d{{3,5}}\s+P\s*\.\s*U\s*\.\s*\({Regex.Escape(KindLetter)}\)\s*\d+\.?|P\s*\.\s*U\s*\.\s*\({Regex.Escape(KindLetter)}\)\s*\d+\.?\s+\d{{3,5}}|\b\d{{3,5}}\s+P\s*\.\s*U\s*\.\s*\({Regex.Escape(KindLetter)}\)\s*\d+\.?$|\bP\s*\.\s*U\s*\.\s*\({Regex.Escape(KindLetter)}\)\s*\d+\.?\s+\d{{3,5}}$)", "", RegexOptions.IgnoreCase).Trim();
            return cleaned;
        }

        /// <summary>The citation clause gets its title in bold: "This order may be cited as the &lt;b&gt;Title&lt;/b&gt;."</summary>
        private static string Paragraph(string text)
        {
            var m = Regex.Match(text,
                @"^(?<pre>.*?(?:may\s+be\s+cited\s+as\s+the|boleh\s*lah\s+dinamakan)\s+)(?<t>.+?)(?<post>\.)$",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            if (m.Success)
                return Inline(m.Groups["pre"].Value) + "<b>" + Inline(m.Groups["t"].Value) + "</b>" + m.Groups["post"].Value;

            return Inline(text);
        }

        /// <summary>Straight quotes, "-" dashes, and [<i>Act 672</i>] / [<i>P.U. (A) 302/2011</i>] references in italics.</summary>
        private static string Inline(string raw)
        {
            string text = raw
                .Replace('“', '"').Replace('”', '"')
                .Replace('‘', '\'').Replace('’', '\'')
                .Replace('—', '-');

            text = Escape(text);

            return Regex.Replace(text,
                @"\[((?:Enactment|Act|Enakmen|Akta)\s+(?:No\.\s*)?[^\]]*?\d[^\]]*?|P\.U\.\s*\([AB]\)[^\]]*?)\]",
                "[<i>$1</i>]");
        }

        private static string Escape(string s) =>
            s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
