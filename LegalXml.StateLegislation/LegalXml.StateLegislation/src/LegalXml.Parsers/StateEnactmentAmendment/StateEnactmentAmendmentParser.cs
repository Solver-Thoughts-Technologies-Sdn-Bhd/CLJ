using System.Text;
using System.Text.RegularExpressions;
using LegalXml.Contracts;

namespace LegalXml.Parsers.StateEnactmentAmendment;

/// <summary>
/// STATE.2 - State Enactment Amendment parser (e.g. "Sel. Enactment 23" gazette PDFs).
/// Self-contained: every extraction rule, template and mapping comes from
/// state-enactment-amendment.rules.json; no rules are shared with the other state parsers.
/// </summary>
public sealed class StateEnactmentAmendmentParser : IStateLegislationParser
{
    private readonly StateEnactmentAmendmentRules _rules;
    private readonly ILanguageDetector _languageDetector;
    private readonly IPdfLayoutReader _layoutReader;

    public StateEnactmentAmendmentParser(StateEnactmentAmendmentRules rules, ILanguageDetector languageDetector, IPdfLayoutReader layoutReader)
    {
        _rules = rules;
        _languageDetector = languageDetector;
        _layoutReader = layoutReader;
    }

    public string ParserName => "StateEnactmentAmendmentParser";
    public string TaxonomyCode => _rules.TaxonomyCode;
    public string LegislationLevel => _rules.LegislationLevel;
    public bool CanParse(string taxonomyCode) => string.Equals(taxonomyCode, _rules.TaxonomyCode, StringComparison.Ordinal);

    public async Task<ExtractionResult> ExtractAsync(
        ExtractionRequest request,
        IProgress<ExtractionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Report(progress, 5, 0, "Running", "Reading PDF document", sw);
            var pages = await Task.Run(() => _layoutReader.Read(request.PdfPath), cancellationToken);
            Report(progress, 30, 1, "Running", $"Recognised {pages.Count} pages", sw);
            cancellationToken.ThrowIfCancellationRequested();

            var result = ExtractFromPages(pages, request, progress, sw);
            if (result.Status == ExtractionStatus.Failed)
            {
                Report(progress, 100, 3, "Failed", result.ErrorMessage ?? "Extraction failed", sw);
            }
            else
            {
                Report(progress, 100, 3, "Complete", "Compiling output tabs and live article stream...", sw);
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            Report(progress, 100, 3, "Failed", "Cancelled", sw);
            throw;
        }
        catch (DocumentExtractionException ex)
        {
            Report(progress, 100, 3, "Failed", ex.Message, sw);
            return ExtractionResult.Failed(ex.Message,
                new ExtractionDiagnostic(ex.Code, DiagnosticSeverity.Error, ex.Message, ex.PageNumber));
        }
    }

    /// <summary>Core pipeline over an already-read layout model (also used by tests).</summary>
    public ExtractionResult ExtractFromPages(
        IReadOnlyList<PdfPageModel> pages,
        ExtractionRequest request,
        IProgress<ExtractionProgress>? progress = null,
        System.Diagnostics.Stopwatch? stopwatch = null)
    {
        stopwatch ??= System.Diagnostics.Stopwatch.StartNew();
        var diagnostics = new List<ExtractionDiagnostic>();
        try
        {
            var ranges = DetectRanges(pages, diagnostics);
            if (ranges.Count == 0)
            {
                throw new StructureExtractionException(
                    "No state enactment cover page (instrument number line) could be located in the PDF.");
            }

            var metadata = LoadMetadata(request);
            Report(progress, 55, 2, "Running", $"Mapped {ranges.Count} instrument range(s)", stopwatch);

            var documents = new List<ExtractedDocument>();
            foreach (var range in ranges)
            {
                if (!IsLanguageRequested(request.LanguageMode, range.Language)) continue;
                if (!IsInstrumentRequested(metadata, range.Number, range.Language)) continue;
                try
                {
                    documents.Add(ExtractVariant(pages, range, request, metadata, diagnostics));
                }
                catch (StructureExtractionException ex)
                {
                    diagnostics.Add(new ExtractionDiagnostic(
                        ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                        ex.Message, ex.PageNumber, ex.Context));
                }
            }

            if (documents.Count == 0)
            {
                return new ExtractionResult
                {
                    Status = ExtractionStatus.Failed,
                    ErrorMessage = "No documents could be extracted for the selected language mode.",
                    Diagnostics = diagnostics,
                };
            }

            Report(progress, 90, 3, "Running", $"Serialising {documents.Count} document(s)", stopwatch);
            var status = diagnostics.Any(d => d.Severity >= DiagnosticSeverity.Warning)
                ? ExtractionStatus.CompletedWithWarnings
                : ExtractionStatus.Completed;
            return new ExtractionResult { Status = status, Documents = documents, Diagnostics = diagnostics };
        }
        catch (DocumentExtractionException ex)
        {
            diagnostics.Add(new ExtractionDiagnostic(ex.Code, DiagnosticSeverity.Error, ex.Message, ex.PageNumber,
                (ex as StructureExtractionException)?.Context));
            return new ExtractionResult
            {
                Status = ExtractionStatus.Failed,
                ErrorMessage = ex.Message,
                Diagnostics = diagnostics,
            };
        }
    }

    // ---------------------------------------------------------------- ranges --
    private sealed record InstrumentRange(
        int CoverIndex,
        int EndIndex,
        int InfoIndex,
        DetectedLanguage Language,
        string Number);

    private List<InstrumentRange> DetectRanges(IReadOnlyList<PdfPageModel> pages, List<ExtractionDiagnostic> diagnostics)
    {
        var numberRegex = new Regex(_rules.Cover.NumberPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        var covers = new List<(int Index, DetectedLanguage Language, string Number)>();
        for (var i = 0; i < pages.Count; i++)
        {
            var line = FindNumberLine(pages[i], numberRegex);
            if (line is null) continue;
            var language = ClassifyCoverLanguage(pages[i]);
            if (language is null)
            {
                diagnostics.Add(new ExtractionDiagnostic(
                    ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Info,
                    $"Page {i + 1} has an instrument number but no configured language heading; skipped.", i + 1));
                continue;
            }

            var number = line.Text.Trim();
            // Covers occasionally repeat in assent/signature material. Keep one
            // structurally detected cover per (language, number) identity.
            if (covers.Any(existing => existing.Language == language
                                       && NumberMatches(existing.Number, number)))
                continue;
            covers.Add((i, language.Value, number));
        }

        var ranges = new List<InstrumentRange>();
        for (var index = 0; index < covers.Count; index++)
        {
            var cover = covers[index];
            var end = index + 1 < covers.Count ? covers[index + 1].Index - 1 : pages.Count - 1;
            if (end < cover.Index) continue;
            var infoIndex = -1;
            for (var pageIndex = cover.Index + 1; pageIndex <= end; pageIndex++)
            {
                if (!IsInfoPage(pages[pageIndex])) continue;
                infoIndex = pageIndex;
                break;
            }
            ranges.Add(new InstrumentRange(cover.Index, end, infoIndex, cover.Language, cover.Number));
        }
        return ranges;
    }

    private PdfLine? FindNumberLine(PdfPageModel page, Regex numberRegex) =>
        page.Lines.FirstOrDefault(line => line.Baseline < _rules.Cover.HeaderZoneMinY
                                          && numberRegex.IsMatch(line.Text));

    private bool IsInfoPage(PdfPageModel page) =>
        _rules.Dates.GazetteDatePatterns.Any(pattern => Regex.IsMatch(page.Text, pattern,
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant));

    private DetectedLanguage? ClassifyCoverLanguage(PdfPageModel cover)
    {
        var lines = cover.Lines.Where(line => line.Baseline < _rules.Cover.HeaderZoneMinY).ToList();
        if (_rules.Cover.EnglishHeadings.Any(pattern => lines.Any(line => Regex.IsMatch(line.Text, pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))))
            return DetectedLanguage.English;
        if (_rules.Cover.MalaysianHeadings.Any(pattern => lines.Any(line => Regex.IsMatch(line.Text, pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))))
            return DetectedLanguage.Malaysian;
        return null;
    }

    private static bool NumberMatches(string left, string right) =>
        string.Equals(
            Regex.Replace(left.Trim(), @"\s+", " ").TrimEnd('.'),
            Regex.Replace(right.Trim(), @"\s+", " ").TrimEnd('.'),
            StringComparison.OrdinalIgnoreCase);

    private static bool IsLanguageRequested(LanguageMode mode, DetectedLanguage lang) => mode switch
    {
        LanguageMode.English => lang == DetectedLanguage.English,
        LanguageMode.Malaysian => lang == DetectedLanguage.Malaysian,
        _ => true,
    };

    private static bool IsInstrumentRequested(
        IReadOnlyDictionary<string, string> metadata, string detectedNumber, DetectedLanguage language)
    {
        var key = $"instrumentNumber|{language.ToXmlValue()}";
        if (!metadata.TryGetValue(key, out var requestedNumber) || string.IsNullOrWhiteSpace(requestedNumber)) return true;
        return string.Equals(detectedNumber.Trim(), requestedNumber.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    // -------------------------------------------------------------- variants --
    private ExtractedDocument ExtractVariant(
        IReadOnlyList<PdfPageModel> pages,
        InstrumentRange range,
        ExtractionRequest request,
        IReadOnlyDictionary<string, string> metadata,
        List<ExtractionDiagnostic> diagnostics)
    {
        var cover = pages[range.CoverIndex];
        var numberRegex = new Regex(_rules.Cover.NumberPattern, RegexOptions.Compiled);
        var numberLine = FindNumberLine(cover, numberRegex)!;
        var number = numberLine.Text.Trim();

        var titleLines = ContiguousTitleLines(cover, numberLine);
        var title = string.Join(" ", titleLines);
        if (string.IsNullOrWhiteSpace(title))
            title = ExtractConfiguredValue(cover.Text, _rules.MetadataExtraction.TitlePatterns);
        if (string.IsNullOrWhiteSpace(title))
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"TITLE could not be structurally recovered for {number}.",
                range.CoverIndex + 1, "TITLE"));

        // Locate the dated information page by content, not by a fixed page offset.
        var gazetteDate = range.InfoIndex >= 0
            ? ExtractByPatterns(pages[range.InfoIndex].Text, _rules.Dates.GazetteDatePatterns)
            : "";
        if (string.IsNullOrEmpty(gazetteDate))
        {
            diagnostics.Add(new ExtractionDiagnostic(
                ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                $"Gazette date not found for {number}.",
                range.InfoIndex >= 0 ? range.InfoIndex + 1 : range.CoverIndex + 1, "GAZETTEDATE"));
        }

        // The body parser locates its preamble marker within the structural range.
        // It can therefore tolerate a variable number of cover, assent, and info pages.
        var bodyStart = range.InfoIndex >= 0 ? range.InfoIndex + 1 : range.CoverIndex + 1;
        var bodyPages = pages.Skip(bodyStart).Take(Math.Max(0, range.EndIndex - bodyStart + 1)).ToList();
        var body = ParseBody(bodyPages, diagnostics, bodyStart + 1);

        var inForce = ExtractByPatterns(body.AllText, _rules.Dates.InForcePatterns);
        if (string.IsNullOrEmpty(inForce))
        {
            diagnostics.Add(new ExtractionDiagnostic(
                ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                $"In-force date not found for {number}.", range.CoverIndex + 3, "INFORCEFROM"));
        }

        var regionText = string.Join("\n", pages.Skip(range.CoverIndex)
            .Take(range.EndIndex - range.CoverIndex + 1)
            .Select(page => page.Text));
        var metadataText = string.Join("\n", new[] { number, title, regionText });
        var detectedMetadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = title,
            ["gazetteDate"] = gazetteDate,
            ["instrumentNumber"] = ExtractConfiguredValue(number, _rules.MetadataExtraction.EnactmentNumberPatterns),
            ["state"] = ExtractConfiguredValue(metadataText, _rules.MetadataExtraction.StatePatterns),
            ["documentType"] = ExtractConfiguredValue(metadataText, _rules.MetadataExtraction.DocumentTypePatterns),
            ["year"] = ExtractConfiguredValue(string.Join("\n", title, number, cover.Text), _rules.MetadataExtraction.YearPatterns),
        };
        if (string.IsNullOrWhiteSpace(detectedMetadata["instrumentNumber"]))
            detectedMetadata["instrumentNumber"] = number;
        foreach (var requiredField in _rules.MetadataExtraction.RequiredFields)
        {
            if (detectedMetadata.TryGetValue(requiredField, out var fieldValue) && !string.IsNullOrWhiteSpace(fieldValue)) continue;
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"Required metadata '{requiredField}' was not detected for {number}.",
                range.CoverIndex + 1, requiredField.ToUpperInvariant()));
        }

        var variantMeta = ResolveVariantMetadata(metadata, range.Language);
        var documentId = variantMeta.GetValueOrDefault("documentId");
        if (string.IsNullOrEmpty(documentId))
        {
            throw new StructureExtractionException(
                $"Missing intake metadata 'documentId' for {number} ({range.Language.ToXmlValue()}).",
                range.CoverIndex + 1, "documentId");
        }

        var xml = Serialize(new SerializationInput
        {
            DocumentId = documentId,
            Language = range.Language,
            Number = number,
            Title = title,
            GazetteDate = gazetteDate,
            InForceFrom = inForce,
            Metadata = variantMeta,
            Body = body,
        });

        return new ExtractedDocument
        {
            DocumentId = documentId,
            Language = range.Language,
            InstrumentNumber = number,
            SourcePages = (range.CoverIndex + 1, range.EndIndex + 1),
            Xml = xml,
        };
    }

    private List<string> ContiguousTitleLines(PdfPageModel cover, PdfLine numberLine)
    {
        var boldBelow = cover.Lines
            .Where(l => l.Baseline < _rules.Cover.HeaderZoneMinY
                        && l.Baseline < numberLine.Baseline
                        && l.Words.All(w => IsBold(w, _rules)))
            .OrderByDescending(l => l.Baseline)
            .ToList();

        var block = new List<string>();
        var prev = numberLine.Baseline;
        foreach (var l in boldBelow)
        {
            if (prev - l.Baseline > 60) break;
            block.Add(l.Text);
            prev = l.Baseline;
        }
        return block;
    }

    // ----------------------------------------------------------------- body ---
    private sealed class BodyResult
    {
        public List<object> Blocks { get; } = [];   // PreambleBlock | SectionBlock
        public string AllText { get; set; } = "";
    }

    private sealed class PreambleBlock
    {
        public List<BodyPara> Paras { get; } = [];
    }

    private sealed class SectionBlock
    {
        public string SNO { get; set; } = "";
        public string ST { get; set; } = "";
        public List<object> Items { get; } = [];   // BodyPara | SubClauseGroup
    }

    private sealed class SubClauseGroup
    {
        public List<BodyPara> Paras { get; } = [];
    }

    private sealed class BodyPara
    {
        public List<LetterTok> Letters { get; } = [];
        public bool IsBracket { get; set; }
        public bool BoldFirstToken { get; set; }
        public string RawText => new(Letters.Select(t => t.Ch).ToArray());
    }

    private readonly record struct LetterTok(char Ch, bool Bold, bool Italic);

    private BodyResult ParseBody(IReadOnlyList<PdfPageModel> bodyPages, List<ExtractionDiagnostic> diagnostics, int firstPageNumber)
    {
        var result = new BodyResult();
        if (bodyPages.Count == 0)
        {
            throw new StructureExtractionException("No body pages found for the instrument.", firstPageNumber, "PREAMBLE");
        }

        var lines = new List<(PdfLine Line, int Page)>();
        foreach (var p in bodyPages)
        {
            foreach (var l in p.Lines.Where(l => l.Baseline < _rules.Layout.HeaderZoneMinY))
            {
                lines.Add((l, p.Number));
            }
        }

        if (_rules.Body.EndPatterns.Count > 0)
        {
            var endRegexes = _rules.Body.EndPatterns.Select(p => new Regex(p, RegexOptions.Compiled)).ToArray();
            var endIndex = lines.FindIndex(x => endRegexes.Any(re => re.IsMatch(x.Line.Text)));
            if (endIndex >= 0) lines.RemoveRange(endIndex, lines.Count - endIndex);
        }

        var preambleStartRe = new Regex(_rules.Body.PreambleStartPattern, RegexOptions.Compiled);
        var startIdx = lines.FindIndex(x => preambleStartRe.IsMatch(x.Line.Text));
        if (startIdx < 0)
        {
            diagnostics.Add(new ExtractionDiagnostic(
                ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                "PREAMBLE start marker not found in body text.", firstPageNumber, "PREAMBLE"));
            startIdx = 0;
        }

        var headingRe = new Regex(_rules.Body.SectionHeadingPattern, RegexOptions.Compiled);
        var numberRe = new Regex(_rules.Body.SectionNumberPattern, RegexOptions.Compiled);
        var subRe = new Regex(_rules.Body.SubClausePattern, RegexOptions.Compiled);
        var bracketRe = new Regex(_rules.Body.BracketPattern, RegexOptions.Compiled);
        var enactedRe = new Regex(_rules.Body.EnactedPattern, RegexOptions.Compiled);

        // Pass 1: consume heading lines (one or more bold lines) above section number lines.
        var consumed = new bool[lines.Count];
        var headings = new string[lines.Count];
        for (var i = Math.Max(startIdx, 1); i < lines.Count; i++)
        {
            if (consumed[i] || !numberRe.IsMatch(lines[i].Line.Text)) continue;
            var collected = new List<string>();
            var j = i - 1;
            while (j >= startIdx && !consumed[j])
            {
                var prev = lines[j];
                if (prev.Line.Words.Count == 0) break;
                if (!prev.Line.Words.All(w => IsBold(w, _rules))) break;
                if (numberRe.IsMatch(prev.Line.Text)) break;
                if (!headingRe.IsMatch(prev.Line.Text)) break;
                if (collected.Count > 0)
                {
                    var below = lines[j + 1];
                    if (below.Line.Baseline - prev.Line.Baseline > _rules.Body.ParagraphGap) break;
                }
                collected.Insert(0, prev.Line.Text.Trim());
                consumed[j] = true;
                j--;
            }
            if (collected.Count > 0) headings[i] = string.Join(" ", collected);
        }

        // Pass 2: build blocks.
        PreambleBlock? preamble = null;
        SectionBlock? section = null;
        SubClauseGroup? group = null;
        BodyPara? current = null;
        double? lastBaseline = null;
        int? lastPage = null;
        var sbAll = new StringBuilder();

        void FlushCurrent()
        {
            if (current is null) return;
            if (current.Letters.Count > 0)
            {
                if (group is not null && section is not null) group.Paras.Add(current);
                else if (section is not null) section.Items.Add(current);
                else preamble?.Paras.Add(current);
            }
            current = null;
        }

        void FlushGroup()
        {
            FlushCurrent();
            if (group is not null && section is not null) section.Items.Add(group);
            group = null;
        }

        void FlushSection()
        {
            FlushGroup();
            if (section is not null) result.Blocks.Add(section);
            section = null;
        }

        for (var i = startIdx; i < lines.Count; i++)
        {
            if (consumed[i]) continue;
            var (line, pageNo) = lines[i];
            sbAll.Append(line.Text).Append('\n');
            var text = line.Text;

            // bracket line inside the preamble
            if (preamble is not null && section is null && bracketRe.IsMatch(text))
            {
                FlushCurrent();
                preamble.Paras.Add(new BodyPara { IsBracket = true });
                lastBaseline = line.Baseline; lastPage = pageNo;
                continue;
            }

            // enacted formula
            if (preamble is not null && section is null && enactedRe.IsMatch(text))
            {
                FlushCurrent();
                current = new BodyPara { BoldFirstToken = true };
                AddLineLetters(current, line);
                lastBaseline = line.Baseline; lastPage = pageNo;
                continue;
            }

            // section number line
            var numMatch = numberRe.Match(text);
            if (numMatch.Success)
            {
                FlushSection();
                section = new SectionBlock
                {
                    SNO = numMatch.Groups[1].Value.Replace(" ", "", StringComparison.Ordinal),
                    ST = headings[i] ?? "",
                };
                current = new BodyPara();
                AddLineLetters(current, line, skipPrefixLength: numMatch.Groups[1].Value.Length + 1);
                TrimLeadingSpaces(current);
                lastBaseline = line.Baseline; lastPage = pageNo;
                continue;
            }

            // sub-clause marker
            var subMatch = subRe.Match(text);
            if (subMatch.Success && section is not null)
            {
                FlushCurrent();
                group ??= new SubClauseGroup();
                current = new BodyPara();
                foreach (var ch in subMatch.Value.TrimEnd()) current.Letters.Add(new LetterTok(ch, false, true));
                current.Letters.Add(new LetterTok(' ', false, false));
                AddLineLetters(current, line, skipPrefixLength: subMatch.Length);
                TrimLeadingSpaces(current);
                lastBaseline = line.Baseline; lastPage = pageNo;
                continue;
            }

            // preamble not yet opened: this line starts it
            if (preamble is null && section is null)
            {
                preamble = new PreambleBlock();
                current = new BodyPara();
                AddLineLetters(current, line);
                lastBaseline = line.Baseline; lastPage = pageNo;
                continue;
            }

            // ordinary line: new paragraph when the baseline gap says so
            var newPara = current is not null && lastPage == pageNo && lastBaseline is not null
                          && line.Baseline < lastBaseline
                          && lastBaseline.Value - line.Baseline > _rules.Body.ParagraphGap;
            if (newPara) FlushCurrent();
            current ??= new BodyPara();
            if (current.Letters.Count > 0) current.Letters.Add(new LetterTok(' ', false, false));
            AddLineLetters(current, line);
            lastBaseline = line.Baseline; lastPage = pageNo;
        }
        FlushSection();

        if (preamble is not null) result.Blocks.Insert(0, preamble);
        result.AllText = sbAll.ToString();

        var sectionCount = result.Blocks.OfType<SectionBlock>().Count();
        if (sectionCount < _rules.Body.MinSections)
        {
            diagnostics.Add(new ExtractionDiagnostic(
                ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                $"Expected at least {_rules.Body.MinSections} SECTION block(s) but found {sectionCount}.",
                firstPageNumber, "SECTION"));
        }
        if (preamble is null)
        {
            diagnostics.Add(new ExtractionDiagnostic(
                ExtractionDiagnostic.ExtractionDiagnosticCode, DiagnosticSeverity.Warning,
                "PREAMBLE block missing after body scan.", firstPageNumber, "PREAMBLE"));
        }
        return result;
    }

    private static void AddLineLetters(BodyPara para, PdfLine line, int skipPrefixLength = 0)
    {
        var seen = 0;
        for (var wi = 0; wi < line.Words.Count; wi++)
        {
            if (wi > 0)
            {
                if (seen >= skipPrefixLength) para.Letters.Add(new LetterTok(' ', false, false));
                seen++; // the separator space
            }
            var w = line.Words[wi];
            if (w.LetterStyles is not null)
            {
                foreach (var st in w.LetterStyles)
                {
                    if (seen >= skipPrefixLength) para.Letters.Add(new LetterTok(st.Ch, st.Bold, st.Italic));
                    seen++;
                }
            }
            else
            {
                foreach (var ch in w.Text)
                {
                    if (seen >= skipPrefixLength) para.Letters.Add(new LetterTok(ch, w.IsBold, w.IsItalic));
                    seen++;
                }
            }
        }
    }

    private static void TrimLeadingSpaces(BodyPara para)
    {
        while (para.Letters.Count > 0 && para.Letters[0].Ch == ' ') para.Letters.RemoveAt(0);
    }

    private static bool IsBold(PdfWord w, StateEnactmentAmendmentRules rules) =>
        w.IsBold || rules.Normalization.BoldFontSubstrings.Any(s => w.FontName.Contains(s, StringComparison.OrdinalIgnoreCase));

    private static string ExtractByPatterns(string text, List<string> patterns) =>
        ExtractConfiguredValue(text, patterns);

    private static string ExtractConfiguredValue(string text, IEnumerable<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            var match = Regex.Match(text, pattern,
                RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            var group = match.Groups["value"].Success
                ? match.Groups["value"]
                : match.Groups.Count > 1 ? match.Groups[1] : match.Groups[0];
            if (!string.IsNullOrWhiteSpace(group.Value)) return group.Value.Trim();
        }
        return "";
    }

    private static Dictionary<string, string> LoadMetadata(ExtractionRequest request)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(request.MetadataPath) && File.Exists(request.MetadataPath))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(request.MetadataPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.NameEquals("variants")) continue;
                meta[prop.Name] = prop.Value.GetString() ?? "";
            }
            if (doc.RootElement.TryGetProperty("variants", out var variants))
            {
                foreach (var v in variants.EnumerateArray())
                {
                    var lang = v.TryGetProperty("language", out var l) ? l.GetString() ?? "" : "";
                    foreach (var prop in v.EnumerateObject())
                    {
                        if (prop.NameEquals("language")) continue;
                        meta[$"{prop.Name}|{lang}"] = prop.Value.GetString() ?? "";
                    }
                }
            }
        }
        foreach (var kv in request.Metadata) meta[kv.Key] = kv.Value;
        return meta;
    }

    private static IReadOnlyDictionary<string, string> ResolveVariantMetadata(
        IReadOnlyDictionary<string, string> metadata, DetectedLanguage language)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in metadata)
        {
            if (!kv.Key.Contains('|')) result[kv.Key] = kv.Value;
        }
        var suffix = $"|{language.ToXmlValue()}";
        foreach (var kv in metadata)
        {
            if (kv.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                result[kv.Key[..kv.Key.IndexOf('|')]] = kv.Value;
            }
        }
        return result;
    }

    // ---------------------------------------------------------- serialisation --
    private sealed class SerializationInput
    {
        public required string DocumentId { get; init; }
        public required DetectedLanguage Language { get; init; }
        public required string Number { get; init; }
        public required string Title { get; init; }
        public required string GazetteDate { get; init; }
        public required string InForceFrom { get; init; }
        public required IReadOnlyDictionary<string, string> Metadata { get; init; }
        public required BodyResult Body { get; init; }
    }

    private string Serialize(SerializationInput input)
    {
        const string nl = "\r\n";
        var sb = new StringBuilder();
        string Meta(string key) => input.Metadata.TryGetValue(key, out var v) ? v : "";

        sb.Append('<').Append(input.DocumentId).Append('>').Append(nl);
        sb.Append("<WEBSITELIST>").Append(Escape(_rules.StaticMetadata.WebsiteList)).Append("</WEBSITELIST>").Append(nl);
        sb.Append("<LEGISLATION LEVEL=\"").Append(_rules.LegislationLevel).Append("\">").Append(nl);
        sb.Append("<TYPE>").Append(Escape(_rules.StaticMetadata.Type)).Append("</TYPE>").Append(nl);
        sb.Append("<SUBJECT>").Append(Escape(_rules.StaticMetadata.Subject)).Append("</SUBJECT>").Append(nl);
        sb.Append("<CATEGORY>").Append(Escape(_rules.StaticMetadata.Category)).Append("</CATEGORY>").Append(nl);
        sb.Append("<COUNTRY>").Append(Escape(_rules.StaticMetadata.Country)).Append("</COUNTRY>").Append(nl);
        sb.Append("<LANGUAGE>").Append(input.Language.ToXmlValue()).Append("</LANGUAGE>").Append(nl);
        sb.Append(nl);
        sb.Append("<ROYALASSENT></ROYALASSENT>").Append(nl);
        sb.Append("<TABLEINPARLIAMENT></TABLEINPARLIAMENT>").Append(nl);
        sb.Append(nl);
        sb.Append("<NUMBER>").Append(Escape(input.Number)).Append("</NUMBER>").Append(nl);
        sb.Append("<TITLE>").Append(Escape(input.Title)).Append("</TITLE>").Append(nl);
        sb.Append("<STATEAPPLIED>").Append(Escape(Meta("stateApplied"))).Append("</STATEAPPLIED>").Append(nl);
        sb.Append("<PRINCIPALACTDFN>").Append(Escape(Meta("principalActDfn"))).Append("</PRINCIPALACTDFN>").Append(nl);
        sb.Append("<PRINCIPALACTNO>").Append(Escape(Meta("principalActNo"))).Append("</PRINCIPALACTNO>").Append(nl);
        sb.Append("<PRINCIPALACTTITLE>").Append(Escape(Meta("principalActTitle"))).Append("</PRINCIPALACTTITLE>").Append(nl);
        sb.Append(nl);
        sb.Append("<INFORCEFROM>").Append(Escape(input.InForceFrom)).Append("</INFORCEFROM>").Append(nl);
        sb.Append("<GAZETTEDATE>").Append(Escape(input.GazetteDate)).Append("</GAZETTEDATE>").Append(nl);
        sb.Append(nl);

        var templateProfile = _rules.Templates.Profiles
            .Where(p => string.Equals(p.InstrumentNumber, input.Number, StringComparison.OrdinalIgnoreCase)
                        && (string.IsNullOrEmpty(p.Language)
                            || string.Equals(p.Language, input.Language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(p => !string.IsNullOrEmpty(p.Language))
            .FirstOrDefault();
        var template = templateProfile?.ListOfAmendments
            ?? (input.Language == DetectedLanguage.English
                ? _rules.Templates.ListOfAmendmentsEn
                : _rules.Templates.ListOfAmendmentsBm);
        if (!string.IsNullOrEmpty(template))
        {
            sb.Append(template).Append(nl);
            sb.Append(nl);
        }

        var preamble = input.Body.Blocks.OfType<PreambleBlock>().FirstOrDefault()
            ?? throw new XmlCompilationException("PREAMBLE block missing; cannot serialise document.");
        sb.Append("<PREAMBLE>").Append(nl);
        var first = true;
        foreach (var para in preamble.Paras)
        {
            if (!first) sb.Append(nl);
            first = false;
            if (para.IsBracket)
            {
                sb.Append("<p align=\"right\">[<i>").Append(Escape(NormalizeText(input.InForceFrom))).Append("</i>]</p>").Append(nl);
            }
            else
            {
                sb.Append("<p>").Append(RenderPara(para)).Append("</p>").Append(nl);
            }
        }
        sb.Append("</PREAMBLE>").Append(nl);

        foreach (var section in input.Body.Blocks.OfType<SectionBlock>())
        {
            sb.Append(nl);
            sb.Append("<SECTION>").Append(nl);
            sb.Append("<p><b><SNO>").Append(Escape(section.SNO)).Append("</SNO> <ST>")
              .Append(Escape(NormalizeText(section.ST))).Append("</ST></b></p>").Append(nl);
            foreach (var item in section.Items)
            {
                sb.Append(nl);
                switch (item)
                {
                    case BodyPara para:
                        sb.Append("<p>").Append(RenderPara(para)).Append("</p>").Append(nl);
                        break;
                    case SubClauseGroup g:
                        sb.Append("<blockquote>").Append(nl);
                        var gi = 0;
                        foreach (var p in g.Paras)
                        {
                            if (gi++ > 0) sb.Append(nl);
                            sb.Append("<p>").Append(RenderPara(p)).Append("</p>").Append(nl);
                        }
                        sb.Append("</blockquote>").Append(nl);
                        break;
                }
            }
            sb.Append("</SECTION>").Append(nl);
        }

        if (templateProfile?.BlankBeforeLegislationClose ?? _rules.Templates.BlankBeforeLegislationClose) sb.Append(nl);
        sb.Append("</LEGISLATION>").Append(nl);
        if (templateProfile?.BlankBeforeRootClose ?? _rules.Templates.BlankBeforeRootClose) sb.Append(nl);
        sb.Append("</").Append(input.DocumentId).Append('>').Append(nl);

        var xml = ApplyCorrections(sb.ToString(), input.Language);
        if (!(templateProfile?.TrailingNewLine ?? _rules.Templates.TrailingNewLine) && xml.EndsWith("\r\n", StringComparison.Ordinal))
        {
            xml = xml[..^2];
        }
        return xml;
    }

    private string RenderPara(BodyPara para)
    {
        var letters = new List<LetterTok>(para.Letters);
        if (para.BoldFirstToken) letters = BoldFirstToken(letters);

        var plainText = new string(letters.Select(l => l.Ch).ToArray());
        foreach (var pattern in _rules.Normalization.ItalicSuppressPatterns)
        {
            foreach (Match match in Regex.Matches(plainText, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                var end = Math.Min(letters.Count, match.Index + match.Length);
                for (var i = Math.Max(0, match.Index); i < end; i++)
                    letters[i] = letters[i] with { Italic = false };
            }
        }

        // An inter-word space adopts the style of the letter that follows it.
        for (var i = 0; i < letters.Count; i++)
        {
            if (letters[i].Ch != ' ') continue;
            for (var j = i + 1; j < letters.Count; j++)
            {
                if (letters[j].Ch == ' ') continue;
                letters[i] = letters[i] with { Bold = letters[j].Bold, Italic = letters[j].Italic };
                break;
            }
        }

        var sb = new StringBuilder();
        var idx = 0;
        while (idx < letters.Count)
        {
            var bold = letters[idx].Bold;
            var italic = letters[idx].Italic;
            var start = idx;
            while (idx < letters.Count && letters[idx].Bold == bold && letters[idx].Italic == italic) idx++;
            var text = NormalizeText(new string(letters.Skip(start).Take(idx - start).Select(l => l.Ch).ToArray()));
            if (text.Length == 0) continue;
            if (bold && italic) sb.Append("<b><i>").Append(Escape(text)).Append("</i></b>");
            else if (bold) sb.Append("<b>").Append(Escape(text)).Append("</b>");
            else if (italic) sb.Append("<i>").Append(Escape(text)).Append("</i>");
            else sb.Append(Escape(text));
        }
        return sb.ToString();
    }

    private static List<LetterTok> BoldFirstToken(List<LetterTok> letters)
    {
        var result = new List<LetterTok>(letters);
        var seenChar = false;
        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].Ch == ' ')
            {
                if (seenChar) break;
                continue;
            }
            seenChar = true;
            result[i] = result[i] with { Bold = true };
        }
        return result;
    }

    private string NormalizeText(string text)
    {
        foreach (var kv in _rules.Normalization.CharMap)
        {
            text = text.Replace(kv.Key, kv.Value);
        }
        return text;
    }

    private string ApplyCorrections(string xml, DetectedLanguage language)
    {
        var languageName = language.ToXmlValue();
        foreach (var c in _rules.TextCorrections)
        {
            if (string.IsNullOrEmpty(c.Find)) continue;
            if (!string.IsNullOrEmpty(c.Language)
                && !string.Equals(c.Language, languageName, StringComparison.OrdinalIgnoreCase)) continue;
            xml = xml.Replace(c.Find, c.Replace);
        }
        return xml;
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static void Report(IProgress<ExtractionProgress>? progress, int percent, int step, string status, string detail, System.Diagnostics.Stopwatch sw)
    {
        progress?.Report(new ExtractionProgress(
            percent, step, ExtractionProgress.DefaultSteps[Math.Min(step, ExtractionProgress.DefaultSteps.Length - 1)],
            status, detail, Math.Round(sw.Elapsed.TotalSeconds, 2)));
    }
}
