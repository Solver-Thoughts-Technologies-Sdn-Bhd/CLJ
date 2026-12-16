using System.Text;
using System.Text.RegularExpressions;
using static XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services.PdfLineReader;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Converts Selangor-style state enactment gazettes (Malay + English versions of one or more
    /// enactments in one PDF) into the MY_BE_SOB_{year}_{number} XML model.
    /// Only the ENGLISH version of each enactment is converted.
    /// </summary>
    internal sealed class EnactmentParser
    {
        // ---- Fixed values / conventions taken from the sample MY_BE_SOB_2025_A88.xml ----
        private const string WebsiteList = "CLJLAW,CLJPRIME";
        private const string Category = "CLJCOM";
        private const string Country = "MALAYSIA";
        private const string LanguageEnglish = "ENGLISH";
        private const string LanguageMalay = "MALAY";           // assumption - check against a Malay sample XML
        private const string RootPrefixEnglish = "MY_BE_SOB";
        private const string RootPrefixMalay = "MY_BM_SOB";     // assumption (BE = English, BM = Bahasa Malaysia)
        private const string LevelAmending = "STATEAMENDING";
        private const string LevelOther = "STATEENACTMENT";

        // The sample leaves ROYALASSENT empty even though the PDF cover shows the date.
        // Set to true to fill it from "Date of Royal Assent".
        private const bool PopulateRoyalAssent = false;

        private const string NL = "\r\n";

        // STATEAPPLIED codes for Malaysian states.
        private static readonly Dictionary<string, string> StateCodes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Perak"] = "A",
            ["Selangor"] = "B",
            ["Pahang"] = "C",
            ["Kelantan"] = "D",
            ["Johor"] = "J",
            ["Kedah"] = "K",
            ["Melaka"] = "M",
            ["Malacca"] = "M",
            ["Negeri Sembilan"] = "N",
            ["Pulau Pinang"] = "P",
            ["Penang"] = "P",
            ["Sarawak"] = "Q",
            ["Perlis"] = "R",
            ["Sabah"] = "S",
            ["Terengganu"] = "T"
        };

        // ---- Patterns ----
        private static readonly Regex EnKey = new(@"^Enactment\s+(?<no>A?\d{1,3})$", RegexOptions.IgnoreCase);
        private static readonly Regex MsKey = new(@"^Enakmen\s+(?<no>A?\d{1,3})$", RegexOptions.IgnoreCase);
        private static readonly Regex PageHeader = new(@"^\d+\s+(?:Bill\s+Enactment|Undang-Undang\s+Negeri\s+[A-Za-z]+\s+Enakmen)\s+A?\d{1,3}$", RegexOptions.IgnoreCase);
        private static readonly Regex LawsNoise = new(@"^(LAWS OF THE STATE\b.*|OF [A-Z]+(?: [A-Z]+)*|UNDANG-UNDANG(?: NEGERI [A-Z]+)?|NEGERI [A-Z]+)$");
        private static readonly Regex PrinterCode = new(@"^[A-Z]{3}\d{2}/\d{4}\s+\d{2}-\d{2}-\d{4}$");
        private static readonly Regex CopyrightEnd = new(@"Appointed Printer to the Government of Malaysia|Pencetak kepada Kerajaan Malaysia", RegexOptions.IgnoreCase);
        private static readonly Regex PreambleStart = new(@"^(An\s+(Enactment|Act)|Suatu\s+Enakmen)\b");
        private static readonly Regex AssentStart = new(@"^(I\s+Assent|Beta\s+Perkenankan)\b", RegexOptions.IgnoreCase);
        private static readonly Regex DateLine = new(@"^\d{1,2}\s+[A-Za-z]+\s+\d{4}$");
        private static readonly Regex PassedThis = new(@"^(Passed this on|Diluluskan pada)\b", RegexOptions.IgnoreCase);
        private static readonly Regex ScheduleHeading = new(@"^((FIRST |SECOND |THIRD )?SCHEDULE|JADUAL( PERTAMA| KEDUA| KETIGA)?)$");
        private static readonly Regex Placeholder = new(@"^\[\s*\]$");
        // PDFs sometimes extract the section number as "1 ." (space before the dot), so the space is optional
        private static readonly Regex SectionStart = new(@"^(?<no>\d+)(?<sfx>[A-Z]?)\s?\.\s+(?<rest>\S.*)$");
        private static readonly Regex SectionNumberOnly = new(@"^(?<no>\d+)(?<sfx>[A-Z]?)\s?\.$");
        private static readonly Regex ItemMarker = new(@"^\((?<m>[a-z]{1,4})\)\s+(?<rest>.*)$", RegexOptions.Singleline);

        private enum Stage { Cover, Content, Schedule, Done }

        private sealed class Draft
        {
            public string Key = "";            // EN:A88 / MS:A88
            public string NumberText = "";     // Enactment A88
            public string Title = "";          // CIVIL LIST (AMENDMENT) ENACTMENT 2025
            public DocLanguage Language;
            public bool Ignored;               // the version that was NOT requested
            public Stage Stage = Stage.Cover;
            public bool ExpectTitle;
            public string TitleAcc = "";
            public bool InAssent;
            public int AssentLines;
            public int LastSectionNo;
            public StringBuilder Cover = new();
            public List<PdfLineStructure> Block = new();
            public List<string> Preamble = new();
            public List<EnactmentSection> Sections = new();
            public List<string> Warnings = new();
        }

        private sealed class EnactmentSection
        {
            public string No = "";
            public string Title = "";
            public List<string> Paragraphs = new();
        }

        private sealed class EnactmentModel
        {
            public string RootName = "";
            public string LanguageValue = "";
            public string Level = "";
            public string Number = "";
            public string Title = "";
            public string RoyalAssent = "";
            public string GazetteDate = "";
            public string StateCode = "";
            public string PrincipalActDfn = "";
            public string PrincipalActNo = "";
            public string PrincipalActTitle = "";
            public string InForceFrom = "";
            public List<string> Preamble = new();
            public List<EnactmentSection> Sections = new();
        }

        private readonly PrincipalActRegistry _registry;

        public EnactmentParser(PrincipalActRegistry registry)
        {
            _registry = registry;
        }

        public static bool IsKeyLine(string text) => EnKey.IsMatch(text) || MsKey.IsMatch(text);

        // =====================================================================
        // Entry point
        // =====================================================================
        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            var drafts = new Dictionary<string, Draft>();
            var order = new List<Draft>();
            var preambleCover = new StringBuilder();
            Draft? current = null;

            foreach (var line in lines.Where(l => !l.InMargin))
            {
                string text = line.Text;

                // ---- A new enactment header: "Enactment A88" (English) / "Enakmen A88" (Malay) ----
                var en = EnKey.Match(text);
                if (en.Success)
                {
                    string key = "EN:" + en.Groups["no"].Value.ToUpperInvariant();
                    if (!drafts.TryGetValue(key, out var enDraft))
                    {
                        enDraft = new Draft { Key = key, NumberText = Normalize(text), Language = DocLanguage.English, Ignored = language != DocLanguage.English };
                        if (preambleCover.Length > 0) enDraft.Cover.Append(preambleCover);
                        drafts[key] = enDraft;
                        order.Add(enDraft);
                    }
                    enDraft.ExpectTitle = true;
                    enDraft.TitleAcc = "";
                    current = enDraft;
                    continue;
                }

                var ms = MsKey.Match(text);
                if (ms.Success)
                {
                    string key = "MS:" + ms.Groups["no"].Value.ToUpperInvariant();
                    if (!drafts.TryGetValue(key, out var msDraft))
                    {
                        msDraft = new Draft { Key = key, NumberText = Normalize(text), Language = DocLanguage.Malay, Ignored = language != DocLanguage.Malay };
                        if (preambleCover.Length > 0) msDraft.Cover.Append(preambleCover);
                        drafts[key] = msDraft;
                        order.Add(msDraft);
                    }
                    current = msDraft;
                    continue;
                }

                if (current == null)
                {
                    preambleCover.Append(' ').Append(text);
                    continue;
                }
                if (current.Ignored)
                {
                    // Keep cover metadata (gazette date, state name) from Malay cover pages for the English draft
                    if (Regex.IsMatch(text, @"\b(hb|NEGERI|DARUL|Warta|GAZETTE)\b", RegexOptions.IgnoreCase))
                        preambleCover.Append(' ').Append(text);
                    continue;
                }

                // ---- Noise that never belongs to the content ----
                if (PageHeader.IsMatch(text) || LawsNoise.IsMatch(text) || PrinterCode.IsMatch(text)) continue;

                ProcessLine(current, line);
            }

            foreach (var draft in order)
            {
                FlushBlock(draft);

                if (draft.Ignored)
                {
                    result.Notes.Add($"Skipped the {draft.Language} version of enactment {draft.Key.Substring(3)} (the selected language is {language}).");
                    continue;
                }

                if (preambleCover.Length > 0)
                    draft.Cover.Append(' ').Append(preambleCover);

                var model = BuildModel(draft);
                var doc = new TaggedDocument
                {
                    Number = model.Number,
                    Title = model.Title,
                    FileName = model.RootName + ".xml",
                    Xml = WriteXml(model)
                };
                doc.Warnings.AddRange(draft.Warnings);
                result.Documents.Add(doc);
            }
        }

        // =====================================================================
        // Line processing (state machine)
        // =====================================================================
        private void ProcessLine(Draft d, PdfLineStructure line)
        {
            string text = line.Text;

            // Title line(s) right after the "Enactment A88" header. The header is repeated on the
            // Royal-assent page, so the title is consumed again but only stored once.
            if (d.ExpectTitle)
            {
                if (text == text.ToUpperInvariant() && text.Any(char.IsLetter))
                {
                    d.TitleAcc = (d.TitleAcc + " " + text).Trim();
                    if (Regex.IsMatch(d.TitleAcc, @"\d{4}$"))
                    {
                        if (d.Title.Length == 0) d.Title = d.TitleAcc;
                        d.ExpectTitle = false;
                        d.TitleAcc = "";
                    }
                    return;
                }

                d.ExpectTitle = false;
                d.TitleAcc = "";
            }

            // Running header such as "Civil List (Amendment) 3", or a page number on its own line
            if (Regex.IsMatch(text, @"^\d{1,3}$") || IsRunningHeader(d, text)) return;

            switch (d.Stage)
            {
                case Stage.Cover:
                    if (CopyrightEnd.IsMatch(text)) { d.Stage = Stage.Content; return; }
                    if (PreambleStart.IsMatch(text)) { d.Stage = Stage.Content; HandleContent(d, line); return; }
                    d.Cover.AppendLine(text);
                    return;

                case Stage.Content:
                    HandleContent(d, line);
                    return;

                case Stage.Schedule:
                    if (PassedThis.IsMatch(text)) d.Stage = Stage.Done;
                    return;

                default:
                    return;
            }
        }

        private void HandleContent(Draft d, PdfLineStructure line)
        {
            string text = line.Text;

            // "I Assent, (State Seal) NAME, Sultan of ..., 16 December 2025" - not part of the text
            if (d.InAssent)
            {
                d.AssentLines++;
                if (DateLine.IsMatch(text)) { d.InAssent = false; return; }
                if (d.AssentLines <= 6) return;
                d.InAssent = false; // safety: no date found, resume normal processing
            }
            if (AssentStart.IsMatch(text)) { d.InAssent = true; d.AssentLines = 0; return; }

            // "Passed this on 24 November 2025 ... Clerk of the Legislative Assembly" - end of the text
            if (PassedThis.IsMatch(text))
            {
                FlushBlock(d);
                d.Stage = Stage.Done;
                return;
            }

            // Schedule tables are not mapped (no sample available)
            if (ScheduleHeading.IsMatch(text))
            {
                FlushBlock(d);
                d.Stage = Stage.Schedule;
                d.Warnings.Add("The Schedule (table) was not converted - add the tagging rules for schedules if it is needed.");
                return;
            }

            // "[ ]" = date placeholder under the long title; gets its own paragraph
            if (Placeholder.IsMatch(text))
            {
                FlushBlock(d);
                d.Preamble.Add("[ ]");
                return;
            }

            // "2. The Civil List ..." = start of a section; the lines before it are its heading
            var sm = SectionStart.Match(text);
            if (!sm.Success) sm = SectionNumberOnly.Match(text);   // "1." alone, text on the next line
            if (sm.Success && IsNextSection(d, sm))
            {
                StartSection(d, line, sm);
                return;
            }

            AddLine(d, line);
        }

        private static bool IsNextSection(Draft d, Match sm)
        {
            if (!int.TryParse(sm.Groups["no"].Value, out int no)) return false;
            bool suffixed = sm.Groups["sfx"].Value.Length > 0;
            return no == d.LastSectionNo + 1 || (suffixed && no == d.LastSectionNo);
        }

        private void StartSection(Draft d, PdfLineStructure line, Match sm)
        {
            string heading = PopHeading(d.Block);
            FlushBlock(d);

            d.LastSectionNo = int.Parse(sm.Groups["no"].Value);

            var section = new EnactmentSection
            {
                No = sm.Groups["no"].Value + sm.Groups["sfx"].Value + ".",
                Title = heading
            };
            if (heading.Length == 0) d.Warnings.Add($"No heading found for section {section.No}");
            d.Sections.Add(section);

            // the rest of this line is the first piece of the section text
            string rest = sm.Groups["rest"].Value.Trim();
            if (rest.Length > 0)
            {
                line.Text = rest;
                line.IsSectionStart = true;
                d.Block.Add(line);
            }
        }

        /// <summary>
        /// The heading is the trailing run of lines (max 3) that do not end with punctuation.
        /// They are removed from the block and returned as one string.
        /// </summary>
        private static string PopHeading(List<PdfLineStructure> block)
        {
            var heading = new List<string>();

            while (block.Count > 0 && heading.Count < 3)
            {
                string t = block[^1].Text;
                if (EndsTerminal(t) || ListMarker.IsMatch(t) || t.StartsWith("[")) break;

                heading.Insert(0, t);
                block.RemoveAt(block.Count - 1);
            }

            return string.Join(" ", heading);
        }

        private static bool EndsTerminal(string text)
        {
            string t = text.TrimEnd();
            return t.Length == 0 || ".;:,—–-?!".IndexOf(t[^1]) >= 0;
        }

        private static bool IsRunningHeader(Draft d, string text)
        {
            if (d.Title.Length == 0) return false;

            // "CIVIL LIST (AMENDMENT) ENACTMENT 2025" -> "CIVIL LIST (AMENDMENT)"
            // "ENAKMEN PERUNTUKAN DIRAJA (PINDAAN) 2025" -> "PERUNTUKAN DIRAJA (PINDAAN)"
            string shortTitle = Regex.Replace(d.Title, @"\s+ENACTMENT\s+\d{4}$", "", RegexOptions.IgnoreCase);
            shortTitle = Regex.Replace(shortTitle, @"^ENAKMEN\s+", "", RegexOptions.IgnoreCase);
            shortTitle = Regex.Replace(shortTitle, @"\s+\d{4}$", "");

            // exact: "<short title> <page number>"
            if (text.StartsWith(shortTitle, StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(text.Substring(shortTitle.Length), @"^\s*\d{0,3}$"))
                return true;

            // fuzzy: small-caps fonts extract badly ("Peruntuka DiRaja (Pindaan)" for "PERUNTUKAN DIRAJA (PINDAAN)")
            string a = LettersOnly(Regex.Replace(text, @"\s*\d{1,3}$", ""));
            string b = LettersOnly(shortTitle);
            return a.Length >= 6 && Levenshtein(a, b) <= Math.Max(2, b.Length / 8);
        }

        private static string LettersOnly(string s) =>
            new string(s.Where(char.IsLetter).ToArray()).ToLowerInvariant();

        private static int Levenshtein(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                (prev, cur) = (cur, prev);
            }

            return prev[b.Length];
        }

        private void AddLine(Draft d, PdfLineStructure line)
        {
            if (d.Block.Count > 0 && StartsNewBlock(d.Block[^1], line)) FlushBlock(d);
            d.Block.Add(line);
        }

        private void FlushBlock(Draft d)
        {
            if (d.Block.Count == 0) return;

            string text = MergeLines(d.Block);
            d.Block.Clear();

            if (d.Sections.Count == 0) d.Preamble.Add(text);
            else d.Sections[^1].Paragraphs.Add(text);
        }

        // =====================================================================
        // Draft -> model
        // =====================================================================
        private EnactmentModel BuildModel(Draft d)
        {
            var m = new EnactmentModel
            {
                Number = d.NumberText,
                Title = d.Title,
                Preamble = d.Preamble,
                Sections = d.Sections
            };

            string cover = d.Cover.ToString();
            // English labels first, then the Malay ones
            m.RoyalAssent = FirstNonEmpty(ExtractDateAfter(cover, "Date of Royal Assent"), ExtractDateAfter(cover, "Tarikh Perkenan Diraja"));
            m.GazetteDate = FirstNonEmpty(ExtractDateAfter(cover, "Date of publication in the"), ExtractDateAfter(cover, "Tarikh penyiaran dalam Warta"));
            if (string.IsNullOrEmpty(m.GazetteDate))
            {
                var hb = Regex.Match(cover, @"(?<d>\d{1,2})\s*hb\s+(?<m>[A-Za-z]+)\s+(?<y>\d{4})", RegexOptions.IgnoreCase);
                if (hb.Success)
                {
                    string mon = hb.Groups["m"].Value.ToLowerInvariant() switch
                    {
                        "januari" => "January",
                        "februari" => "February",
                        "mac" => "March",
                        "april" => "April",
                        "mei" => "May",
                        "jun" => "June",
                        "julai" => "July",
                        "ogos" => "August",
                        "september" => "September",
                        "oktober" => "October",
                        "november" => "November",
                        "disember" => "December",
                        _ => hb.Groups["m"].Value
                    };
                    m.GazetteDate = $"{hb.Groups["d"].Value} {mon} {hb.Groups["y"].Value}";
                }
            }
            m.LanguageValue = d.Language == DocLanguage.Malay ? LanguageMalay : LanguageEnglish;

            string preambleText = string.Join(" ", d.Preamble);

            // LEVEL
            bool amending = Regex.IsMatch(preambleText, @"^(An\s+Enactment\s+to\s+amend|Suatu\s+Enakmen\s+untuk\s+meminda)", RegexOptions.IgnoreCase)
                            || d.Title.Contains("(AMENDMENT)", StringComparison.OrdinalIgnoreCase)
                            || d.Title.Contains("(PINDAAN)", StringComparison.OrdinalIgnoreCase);
            m.Level = amending ? LevelAmending : LevelOther;

            // STATEAPPLIED / state prefix from preamble, title, or cover
            string detectedStateCode = "";
            var stateMatch = Regex.Match(preambleText, @"(?:Legislature of the State of|Badan\s+Perundangan\s+Negeri)\s+(?<s>[A-Z][a-z]+(?: [A-Z][a-z]+)*)");
            if (stateMatch.Success && StateCodes.TryGetValue(stateMatch.Groups["s"].Value, out var matchedCode))
            {
                detectedStateCode = matchedCode;
            }
            else
            {
                string searchSpace = $"{preambleText}\n{d.Title}\n{d.Cover}";
                foreach (var kv in StateCodes.OrderByDescending(k => k.Key.Length))
                {
                    if (Regex.IsMatch(searchSpace, $@"\b{Regex.Escape(kv.Key)}\b", RegexOptions.IgnoreCase))
                    {
                        detectedStateCode = kv.Value;
                        break;
                    }
                }
                if (string.IsNullOrEmpty(detectedStateCode) && amending)
                    d.Warnings.Add("State name not found in preamble/title/cover, STATEAPPLIED left empty.");
            }
            m.StateCode = amending ? detectedStateCode : "";

            string numberOnly = d.Key.Substring(3);                       // A88 or 21
            var gazetteYearMatch = Regex.Match(m.GazetteDate, @"\b(\d{4})\b");
            var titleYearMatch = Regex.Match(d.Title, @"(\d{4})\s*\)?\s*$");
            string year = gazetteYearMatch.Success
                ? gazetteYearMatch.Groups[1].Value
                : (titleYearMatch.Success ? titleYearMatch.Groups[1].Value : "");
            string statePrefix = string.IsNullOrEmpty(detectedStateCode) ? "B" : detectedStateCode;
            string langChar = d.Language == DocLanguage.Malay ? "M" : "E";
            string docSeries = amending ? "SOB" : "SOA";
            string formattedNumber = (!amending && int.TryParse(numberOnly, out int numericNo))
                ? numericNo.ToString("D3")
                : numberOnly;
            m.RootName = $"MY_{statePrefix}{langChar}_{docSeries}_{year}_{formattedNumber}";

            // INFORCEFROM from "... comes into operation on 1 January 2026."
            m.InForceFrom = FindInForce(d);
            if (m.InForceFrom.Length == 0) d.Warnings.Add("Commencement date (INFORCEFROM) not found.");
            if (m.GazetteDate.Length == 0) d.Warnings.Add("Date of publication in the Gazette not found.");

            // Principal act (only for amending enactments)
            if (amending)
            {
                var actMatch = Regex.Match(preambleText, @"(?:to\s+amend\s+the|untuk\s+meminda)\s+(?<t>.+?)\.(?:\s|$)", RegexOptions.IgnoreCase);
                if (actMatch.Success)
                {
                    string actTitle = Normalize(actMatch.Groups["t"].Value);
                    var info = _registry.Find(actTitle);
                    if (info != null)
                    {
                        bool ms = d.Language == DocLanguage.Malay;
                        m.PrincipalActDfn = ms ? info.DfnMs : info.Dfn;
                        m.PrincipalActNo = ms ? info.NoMs : info.No;
                        m.PrincipalActTitle = ms ? info.RevisedTitleMs : info.RevisedTitle;

                        if (m.PrincipalActDfn.Length == 0 || m.PrincipalActTitle.Length == 0)
                            d.Warnings.Add($"Principal act '{actTitle}' has no {d.Language} DFN/number/revised title in Data/principal-acts.json - fill dfnMs, noMs and revisedTitleMs.");
                    }
                    else
                    {
                        m.PrincipalActTitle = actTitle.ToUpperInvariant();
                        var refMatch = d.Sections.SelectMany(s => s.Paragraphs)
                            .Select(p => Regex.Match(p, @"\[(?<r>(?:Enactment|Act|Enakmen|Akta)\s+No\.[^\]]+)\]", RegexOptions.IgnoreCase))
                            .FirstOrDefault(x => x.Success);
                        if (refMatch != null) m.PrincipalActNo = Normalize(refMatch.Groups["r"].Value).ToUpperInvariant();

                        d.Warnings.Add($"Principal act '{actTitle}' is not in Data/principal-acts.json - PRINCIPALACTDFN left empty and the title is not the revised title.");
                    }
                }
                else d.Warnings.Add("Principal act title not found in the preamble.");
            }

            if (d.Sections.Count == 0) d.Warnings.Add("No sections were detected.");

            return m;
        }

        private static string FindInForce(Draft d)
        {
            var rx = new Regex(
                @"(?:come[s]?\s+into\s+(?:operation|force)|(?:have|take[s]?)\s+effect)\s+(?:on|from)\s+(?<v>.+?)\s*\.?$"
                + @"|(?:mula\s+berkuat\s+kuasa|berkuat\s+kuasa)\s+(?:pada|mulai)\s+(?<v>.+?)\s*\.?$",
                RegexOptions.IgnoreCase);

            foreach (var para in d.Sections.SelectMany(s => s.Paragraphs))
            {
                var match = rx.Match(para);
                if (!match.Success) continue;

                string value = match.Groups["v"].Value;
                string date = FindDate(value);
                return date.Length > 0 ? date : Normalize(Regex.Replace(value, @"^the\s+", "", RegexOptions.IgnoreCase));
            }

            return string.Empty;
        }

        // =====================================================================
        // Model -> XML (formatted exactly like the sample file: CRLF, blank lines, no indentation)
        // =====================================================================
        private static string WriteXml(EnactmentModel m)
        {
            var sb = new StringBuilder();

            sb.Append('<').Append(m.RootName).Append('>').Append(NL);
            sb.Append("<WEBSITELIST>").Append(WebsiteList).Append("</WEBSITELIST>").Append(NL);
            sb.Append("<LEGISLATION LEVEL=\"").Append(m.Level).Append("\">").Append(NL);
            Tag(sb, "TYPE", "");
            Tag(sb, "SUBJECT", "");
            Tag(sb, "CATEGORY", Category);
            Tag(sb, "COUNTRY", Country);
            Tag(sb, "LANGUAGE", m.LanguageValue);
            sb.Append(NL);
            Tag(sb, "ROYALASSENT", PopulateRoyalAssent ? m.RoyalAssent : "");
            Tag(sb, "TABLEINPARLIAMENT", "");
            sb.Append(NL);
            Tag(sb, "NUMBER", m.Number);
            Tag(sb, "TITLE", m.Title);
            Tag(sb, "STATEAPPLIED", m.StateCode);
            Tag(sb, "PRINCIPALACTDFN", m.PrincipalActDfn);
            Tag(sb, "PRINCIPALACTNO", m.PrincipalActNo);
            Tag(sb, "PRINCIPALACTTITLE", m.PrincipalActTitle);
            sb.Append(NL);
            Tag(sb, "INFORCEFROM", m.InForceFrom);
            Tag(sb, "GAZETTEDATE", m.GazetteDate);
            sb.Append(NL);

            // ---- PREAMBLE ----
            sb.Append("<PREAMBLE>").Append(NL);
            sb.Append(string.Join(NL + NL, m.Preamble.Select(p => PreambleParagraph(p, m.InForceFrom)))).Append(NL);
            sb.Append("</PREAMBLE>").Append(NL).Append(NL);

            // ---- SECTIONS ----
            foreach (var s in m.Sections)
            {
                var units = new List<string>
                {
                    $"<p><b><SNO>{Escape(s.No)}</SNO> <ST>{Inline(s.Title)}</ST></b></p>"
                };

                int i = 0;
                while (i < s.Paragraphs.Count)
                {
                    if (ItemMarker.IsMatch(s.Paragraphs[i]))
                    {
                        // consecutive (a), (b), (c) ... items go into one <blockquote>
                        var items = new List<string>();
                        while (i < s.Paragraphs.Count && ItemMarker.IsMatch(s.Paragraphs[i]))
                        {
                            items.Add(ItemParagraph(s.Paragraphs[i]));
                            i++;
                        }
                        units.Add("<blockquote>" + NL + string.Join(NL + NL, items) + NL + "</blockquote>");
                    }
                    else
                    {
                        units.Add($"<p>{Inline(s.Paragraphs[i])}</p>");
                        i++;
                    }
                }

                sb.Append("<SECTION>").Append(NL);
                sb.Append(string.Join(NL + NL, units)).Append(NL);
                sb.Append("</SECTION>").Append(NL).Append(NL);
            }

            sb.Append("</LEGISLATION>").Append(NL);
            sb.Append("</").Append(m.RootName).Append('>');

            return sb.ToString();
        }

        private static void Tag(StringBuilder sb, string name, string value)
        {
            sb.Append('<').Append(name).Append('>').Append(Escape(value)).Append("</").Append(name).Append('>').Append(NL);
        }

        private static string PreambleParagraph(string text, string inForce)
        {
            // "[ ]" -> right-aligned commencement date
            if (Placeholder.IsMatch(text))
                return $"<p align=\"right\">[<i>{Escape(inForce)}</i>]</p>";

            // "ENACTED by the Legislature ..." -> first capitalised word in bold
            var m = Regex.Match(text, @"^(?<w>[A-Z]{4,})(?<rest>\s.*)$", RegexOptions.Singleline);
            if (m.Success)
                return $"<p><b>{m.Groups["w"].Value}</b>{Inline(m.Groups["rest"].Value)}</p>";

            return $"<p>{Inline(text)}</p>";
        }

        private static string ItemParagraph(string text)
        {
            var m = ItemMarker.Match(text);
            return $"<p><i>({m.Groups["m"].Value})</i> {Inline(m.Groups["rest"].Value)}</p>";
        }

        /// <summary>Plain-text clean up + inline markup: straight quotes, "-" dashes, [<i>Enactment No. 15 of 1959</i>].</summary>
        private static string Inline(string raw)
        {
            string text = raw
                .Replace('“', '"').Replace('”', '"')
                .Replace('‘', '\'').Replace('’', '\'')
                .Replace('—', '-').Replace('–', '-');

            text = Escape(text);

            return Regex.Replace(text, @"\[((?:Enactment|Act|Enakmen|Akta)\s+(?:No\.\s*)?[^\]]*?\d[^\]]*?)\]", "[<i>$1</i>]");
        }

        private static string FirstNonEmpty(string a, string b) => a.Length > 0 ? a : b;

        private static string Escape(string s) =>
            Regex.Replace(s, @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "")
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
    }
}
