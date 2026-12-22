using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using LegalXml.Contracts;

namespace LegalXml.Parsers.StateSubsidiary;

/// <summary>
/// STATE.4 subsidiary legislation parser. It is intentionally isolated from the
/// enactment and amendment parsers; page windows, patterns, typography rules,
/// schedule profiles and master-XML quirks are all read from its own JSON file.
/// </summary>
public sealed class StateSubsidiaryParser : IStateLegislationParser
{
    private const string NewLine = "\r\n";
    private readonly StateSubsidiaryRules _rules;
    private readonly ILanguageDetector _languageDetector;
    private readonly IPdfLayoutReader _layoutReader;
    private readonly ScheduleTableExtractor _scheduleTableExtractor;

    public StateSubsidiaryParser(
        StateSubsidiaryRules rules,
        ILanguageDetector languageDetector,
        IPdfLayoutReader layoutReader)
    {
        _rules = rules;
        _languageDetector = languageDetector;
        _layoutReader = layoutReader;
        _scheduleTableExtractor = new ScheduleTableExtractor(rules.ScheduleDetection);
    }

    public string ParserName => "StateSubsidiaryParser";
    public string TaxonomyCode => _rules.TaxonomyCode;
    public string LegislationLevel => _rules.LegislationLevel;
    public bool CanParse(string taxonomyCode) => string.Equals(taxonomyCode, TaxonomyCode, StringComparison.Ordinal);

    public async Task<ExtractionResult> ExtractAsync(
        ExtractionRequest request,
        IProgress<ExtractionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Report(progress, 5, 0, "Running", "Reading PDF document", timer);
            var pages = await Task.Run(() => _layoutReader.Read(request.PdfPath), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Report(progress, 30, 1, "Running", $"Recognised {pages.Count} pages", timer);
            var result = ExtractFromPages(pages, request, progress, timer);
            if (result.Status == ExtractionStatus.Failed)
                Report(progress, 100, 3, "Failed", result.ErrorMessage ?? "Extraction failed", timer);
            else
                Report(progress, 100, 3, "Complete", "Compiling output tabs and live article stream...", timer);
            return result;
        }
        catch (OperationCanceledException)
        {
            Report(progress, 100, 3, "Failed", "Cancelled", timer);
            throw;
        }
        catch (DocumentExtractionException ex)
        {
            Report(progress, 100, 3, "Failed", ex.Message, timer);
            return ExtractionResult.Failed(ex.Message,
                new ExtractionDiagnostic(ex.Code, DiagnosticSeverity.Error, ex.Message, ex.PageNumber));
        }
        catch (Exception ex)
        {
            Report(progress, 100, 3, "Failed", ex.Message, timer);
            return ExtractionResult.Failed(ex.Message,
                new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                    DiagnosticSeverity.Error, ex.Message));
        }
    }

    /// <summary>Core parser entry over an already-loaded page model, also used by golden tests.</summary>
    public ExtractionResult ExtractFromPages(
        IReadOnlyList<PdfPageModel> pages,
        ExtractionRequest request,
        IProgress<ExtractionProgress>? progress = null,
        System.Diagnostics.Stopwatch? timer = null)
    {
        timer ??= System.Diagnostics.Stopwatch.StartNew();
        var diagnostics = new List<ExtractionDiagnostic>();
        try
        {
            if (!CanParse(request.TaxonomyCode))
                return ExtractionResult.Failed(
                    $"Taxonomy '{request.TaxonomyCode}' is not handled by {ParserName}.",
                    new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                        DiagnosticSeverity.Error, "Parser taxonomy mismatch."));

            var metadata = LoadMetadata(request);
            var profiles = LoadProfiles(request);
            var candidates = DiscoverInstruments(pages, diagnostics);
            if (candidates.Count == 0)
                diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                    DiagnosticSeverity.Warning,
                    "No instrument cover matching the configured number, language, and document-type patterns was found.",
                    null, "cover"));
            var output = new List<ExtractedDocument>();

            foreach (var candidate in candidates)
            {
                var language = candidate.Language;
                if (!LanguageSelected(request.LanguageMode, language)) continue;

                var variant = profiles.FirstOrDefault(profile =>
                    NumberMatches(profile.InstrumentNumber, candidate.Number)
                    && ParseLanguage(profile.Language) == language)
                    ?? new SubsidiaryVariantRules
                    {
                        InstrumentNumber = candidate.Number,
                        Language = language.ToXmlValue(),
                    };
                variant.InstrumentNumber = candidate.Number;
                variant.Language = language.ToXmlValue();

                var variantMetadata = ResolveVariantMetadata(metadata, candidate.Number, language);
                if (!string.IsNullOrWhiteSpace(variant.DocumentId))
                    variantMetadata["documentId"] = variant.DocumentId;
                if (!string.IsNullOrWhiteSpace(variant.RootElement))
                    variantMetadata["rootElement"] = variant.RootElement;

                var regionPages = pages.Skip(candidate.CoverIndex)
                    .Take(candidate.EndIndex - candidate.CoverIndex + 1)
                    .ToList();
                if (!variantMetadata.TryGetValue("documentId", out var documentId)
                    || string.IsNullOrWhiteSpace(documentId))
                {
                    documentId = CreateFallbackDocumentId(candidate, language, regionPages);
                    variantMetadata["documentId"] = documentId;
                    diagnostics.Add(new ExtractionDiagnostic(
                        "METADATA_FALLBACK_APPLIED",
                        DiagnosticSeverity.Info,
                        $"No document ID was supplied for '{candidate.Number}'. A deterministic content-based ID was generated: {documentId}.",
                        pages[candidate.CoverIndex].Number,
                        "documentId"));
                }
                var sourceSample = GetLanguageSample(regionPages, language);
                var resolvedLanguage = _languageDetector.Resolve(request.LanguageMode,
                    string.IsNullOrWhiteSpace(sourceSample) ? pages[candidate.CoverIndex].Text : sourceSample);
                if (resolvedLanguage != language)
                {
                    diagnostics.Add(new ExtractionDiagnostic(
                        ExtractionDiagnostic.ExtractionDiagnosticCode,
                        DiagnosticSeverity.Info,
                        $"Language detector selected {resolvedLanguage.ToXmlValue()} for '{candidate.Number}'; {language.ToXmlValue()} document skipped.",
                        candidate.CoverIndex + 1,
                        "LANGUAGE"));
                    continue;
                }

                try
                {
                    output.Add(ExtractVariant(pages, candidate, variant, variantMetadata,
                        documentId, language, candidate.Number, diagnostics));
                }
                catch (StructureExtractionException ex)
                {
                    diagnostics.Add(new ExtractionDiagnostic(
                        ExtractionDiagnostic.ExtractionDiagnosticCode,
                        DiagnosticSeverity.Warning,
                        ex.Message,
                        ex.PageNumber,
                        ex.Context));
                }
            }

            if (output.Count == 0)
            {
                return new ExtractionResult
                {
                    Status = ExtractionStatus.Failed,
                    ErrorMessage = "No subsidiary-law documents could be extracted for the selected language and metadata.",
                    Diagnostics = diagnostics,
                };
            }

            Report(progress, 90, 3, "Running", $"Serialising {output.Count} document(s)", timer);
            return new ExtractionResult
            {
                Status = diagnostics.Any(d => d.Severity >= DiagnosticSeverity.Warning)
                    ? ExtractionStatus.CompletedWithWarnings
                    : ExtractionStatus.Completed,
                Documents = output,
                Diagnostics = diagnostics,
            };
        }
        catch (DocumentExtractionException ex)
        {
            diagnostics.Add(new ExtractionDiagnostic(ex.Code, DiagnosticSeverity.Error, ex.Message, ex.PageNumber));
            return new ExtractionResult { Status = ExtractionStatus.Failed, ErrorMessage = ex.Message, Diagnostics = diagnostics };
        }
    }

    private sealed record DiscoveredInstrument(
        int CoverIndex,
        int EndIndex,
        DetectedLanguage Language,
        string Number,
        string Title,
        string State,
        string DocumentType,
        string Year);

    private List<DiscoveredInstrument> DiscoverInstruments(
        IReadOnlyList<PdfPageModel> pages,
        List<ExtractionDiagnostic> diagnostics)
    {
        var numberRegex = new Regex(_rules.Cover.NumberPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        var found = new List<(int CoverIndex, DetectedLanguage Language, string Number, string Title, string Type, string Year)>();

        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            var page = pages[pageIndex];
            Match? numberMatch = null;
            PdfLine? numberLine = null;
            foreach (var line in page.Lines)
            {
                var match = numberRegex.Match(line.Text);
                if (!match.Success || !IsProminentInstrumentNumber(page, line, match)) continue;
                numberMatch = match;
                numberLine = line;
                break;
            }
            if (numberMatch is null || numberLine is null) continue;

            foreach (var language in new[] { DetectedLanguage.English, DetectedLanguage.Malaysian })
            {
                if (!HasTitleAnchor(page, language, numberLine)) continue;
                var title = ExtractTitle(page, language);
                if (string.IsNullOrWhiteSpace(title)) continue;

                var year = ExtractConfiguredValue(title, _rules.MetadataExtraction.YearPatterns);
                if (string.IsNullOrWhiteSpace(year))
                {
                    var printedYear = numberMatch.Groups["year"].Success ? numberMatch.Groups["year"].Value : "";
                    if (printedYear.Length > 0) year = printedYear;
                }
                var number = ComposeInstrumentNumber(numberMatch, year);
                if (string.IsNullOrWhiteSpace(number)) continue;

                var typeText = string.Join("\n", title, page.Text);
                var documentType = ExtractConfiguredValue(typeText, _rules.MetadataExtraction.DocumentTypePatterns);
                if (string.IsNullOrWhiteSpace(documentType))
                {
                    diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                        DiagnosticSeverity.Info,
                        $"Instrument number '{number}' was found on page {page.Number}, but no configured document-type marker was found.",
                        page.Number, "documentType"));
                    continue;
                }

                // The same title page is sometimes repeated at the start of the body.
                // Keep the first visual cover for each language/number identity.
                if (found.Any(item => item.Language == language && NumberMatches(item.Number, number)))
                    break;

                found.Add((pageIndex, language, number, title, documentType, year));
                break;
            }
        }

        var ordered = found.OrderBy(item => item.CoverIndex).ToList();
        var result = new List<DiscoveredInstrument>();
        for (var index = 0; index < ordered.Count; index++)
        {
            var item = ordered[index];
            var endIndex = index + 1 < ordered.Count ? ordered[index + 1].CoverIndex - 1 : pages.Count - 1;
            if (endIndex < item.CoverIndex) continue;

            var regionText = string.Join("\n", pages.Skip(item.CoverIndex)
                .Take(endIndex - item.CoverIndex + 1)
                .Select(page => page.Text));
            var state = ExtractConfiguredValue(regionText, _rules.MetadataExtraction.StatePatterns);
            var year = string.IsNullOrWhiteSpace(item.Year)
                ? ExtractConfiguredValue(item.Title, _rules.MetadataExtraction.YearPatterns)
                : item.Year;
            result.Add(new DiscoveredInstrument(item.CoverIndex, endIndex, item.Language,
                item.Number, item.Title, state, item.Type, year));
        }

        // Some gazettes print their state name once on the first cover only. When
        // all discovered covers are from the same publication and exactly one
        // state was found in any variant region, reuse that PDF-derived state for
        // the remaining covers. Do not guess when the file contains multiple states.
        var knownStates = result.Select(item => NormalizeStateName(item.State))
            .Where(state => !string.IsNullOrWhiteSpace(state))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (knownStates.Length == 1)
        {
            for (var index = 0; index < result.Count; index++)
                if (string.IsNullOrWhiteSpace(result[index].State))
                    result[index] = result[index] with { State = knownStates[0] };
        }
        return result;
    }

    private string CreateFallbackDocumentId(
        DiscoveredInstrument candidate,
        DetectedLanguage language,
        IReadOnlyList<PdfPageModel> sourcePages)
    {
        var metadataRules = _rules.MetadataExtraction;
        string Fallback(string key, string defaultValue) =>
            TryGetConfiguredValue(metadataRules.FallbackValues, key, out var configured)
            && !string.IsNullOrWhiteSpace(configured)
                ? configured
                : defaultValue;

        var stateName = NormalizeStateName(candidate.State);
        var stateCode = TryGetConfiguredValue(metadataRules.StateCodes, stateName, out var mappedState)
            ? mappedState
            : Fallback("stateCode", "UNK");
        var languageName = language.ToXmlValue();
        var languageCode = TryGetConfiguredValue(metadataRules.LanguageCodes, languageName, out var mappedLanguage)
            ? mappedLanguage
            : language == DetectedLanguage.Malaysian ? "BM" : "EN";
        var documentTypeCode = TryGetConfiguredValue(metadataRules.DocumentTypeIdCodes, candidate.DocumentType, out var mappedType)
            ? mappedType
            : Fallback("documentTypeCode", "SBL");
        var year = Regex.IsMatch(candidate.Year, @"^(?:18|19|20|21)\d{2}$", RegexOptions.CultureInvariant)
            ? candidate.Year
            : Fallback("year", "0000");

        var content = string.Join("\n\f\n", sourcePages.Select(page =>
            string.Join("\n", page.Lines.Select(line =>
                    Regex.Replace(line.Text.Normalize(NormalizationForm.FormC), @"\s+", " ").Trim())
                .Where(line => line.Length > 0))));
        var fingerprintSource = string.Join("\n", languageName, candidate.Number, candidate.Title, content);
        var fullHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(fingerprintSource)));
        var hashLength = Math.Clamp(metadataRules.FallbackIdHashLength, 8, fullHash.Length);
        var contentHash = fullHash[..hashLength];
        var countryCode = Fallback("countryCode", "MY");

        var id = metadataRules.FallbackIdFormat
            .Replace("{countryCode}", countryCode, StringComparison.OrdinalIgnoreCase)
            .Replace("{stateCode}", stateCode, StringComparison.OrdinalIgnoreCase)
            .Replace("{languageCode}", languageCode, StringComparison.OrdinalIgnoreCase)
            .Replace("{documentTypeCode}", documentTypeCode, StringComparison.OrdinalIgnoreCase)
            .Replace("{year}", year, StringComparison.OrdinalIgnoreCase)
            .Replace("{contentHash}", contentHash, StringComparison.OrdinalIgnoreCase);
        id = Regex.Replace(id, @"[^A-Za-z0-9_.-]", "_");
        return id.Length > 0 && (char.IsLetter(id[0]) || id[0] == '_') ? id : $"MY_{id}";
    }

    private static string NormalizeStateName(string value)
    {
        var normalized = Regex.Replace(value.Trim(), @"\s+", " ").TrimEnd('.', ',', ';', ':');
        return Regex.Replace(normalized, @"^(?:negeri|state of)\s+", "",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
    }

    private static bool TryGetConfiguredValue(
        IReadOnlyDictionary<string, string> values,
        string key,
        out string value)
    {
        if (values.TryGetValue(key, out value!)) return true;
        foreach (var pair in values)
        {
            if (!string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            value = pair.Value;
            return true;
        }
        value = "";
        return false;
    }

    private bool HasTitleAnchor(PdfPageModel page, DetectedLanguage language, PdfLine numberLine)
    {
        // A cover title is spatially associated with its instrument number. Requiring
        // a nearby configured title anchor prevents ordinary body references and
        // running headers from being treated as new instruments.
        var maximumGap = Math.Max(60d, _rules.Cover.TitleLineGap * 5d);
        foreach (var rule in _rules.Cover.TitleStartPatterns.Where(rule =>
                     string.Equals(rule.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var line in page.Lines)
            {
                if (rule.MinimumBaseline is double minimum && line.Baseline < minimum) continue;
                if (Math.Abs(numberLine.Baseline - line.Baseline) > maximumGap) continue;
                if (Regex.IsMatch(line.Text, rule.Pattern,
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    return true;
            }
        }
        return false;
    }

    private bool IsProminentInstrumentNumber(PdfPageModel page, PdfLine line, Match match)
    {
        // Some gazettes place the first instrument number in a running-head row
        // together with the printed folio (for example, "115 Kn. P.U. 9."). Such
        // a line is accepted only when a nearby configured title anchor confirms
        // that this is the instrument's opening page; ordinary running headers
        // are rejected by HasTitleAnchor.
        var leadingText = line.Text[..match.Index].Trim();
        var isHeaderLine = line.Baseline >= _rules.Cover.HeaderZoneMinY;
        var hasEditorialLabel = leadingText.Length == 0
            || Regex.IsMatch(leadingText, @"^(?:no\.?|number|bil\.?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var hasPrintedFolio = isHeaderLine
            && Regex.IsMatch(leadingText, @"^\d{1,4}$", RegexOptions.CultureInvariant);
        if ((!hasEditorialLabel && !hasPrintedFolio)
            || (!isHeaderLine && line.Baseline < page.Height * 0.40))
            return false;

        var boldWords = line.Words.Count(word =>
            word.IsBold || word.FontName.Contains("Bold", StringComparison.OrdinalIgnoreCase)
            || word.FontName.Contains("-SC", StringComparison.OrdinalIgnoreCase));
        return line.Words.Count > 0 && boldWords >= Math.Ceiling(line.Words.Count * 0.5);
    }

    private string ExtractTitle(PdfPageModel cover, DetectedLanguage language)
    {
        var ordered = cover.Lines
            .Where(line => line.Baseline < _rules.Cover.HeaderZoneMinY)
            .OrderByDescending(line => line.Baseline)
            .ToList();
        var anchor = -1;
        foreach (var rule in _rules.Cover.TitleStartPatterns.Where(rule =>
                     string.Equals(rule.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)))
        {
            anchor = ordered.FindIndex(line =>
                (rule.MinimumBaseline is null || line.Baseline >= rule.MinimumBaseline.Value)
                && Regex.IsMatch(line.Text, rule.Pattern,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
            if (anchor >= 0) break;
        }
        if (anchor < 0)
            return ApplyCharMap(ExtractConfiguredValue(cover.Text, _rules.MetadataExtraction.TitlePatterns))
                .ToUpperInvariant();

        var start = anchor;
        var end = anchor;
        while (start > 0 && start > anchor - Math.Max(1, _rules.Cover.TitleMaxLines))
        {
            var previous = ordered[start - 1];
            var current = ordered[start];
            if (previous.Baseline - current.Baseline > _rules.Cover.TitleLineGap
                || IsTitleExcluded(previous.Text)) break;
            start--;
        }
        while (end + 1 < ordered.Count && end < anchor + Math.Max(1, _rules.Cover.TitleMaxLines) - 1)
        {
            var current = ordered[end];
            var next = ordered[end + 1];
            if (current.Baseline - next.Baseline > _rules.Cover.TitleLineGap
                || IsTitleExcluded(next.Text)) break;
            end++;
        }

        var title = string.Join(" ", ordered.Skip(start).Take(end - start + 1)
            .Select(line => LineText(line).Trim()).Where(text => text.Length > 0));
        return ApplyCharMap(Regex.Replace(title, @"\s+", " ").Trim()).ToUpperInvariant();
    }

    private bool IsTitleExcluded(string text) => _rules.Cover.TitleExclusionPatterns.Any(pattern =>
        Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    private string ComposeInstrumentNumber(Match match, string year)
    {
        string Group(string name) => match.Groups[name].Success ? match.Groups[name].Value.Trim() : "";
        var prefix = Group("prefix");
        var issue = Group("issue");
        if (issue.Length == 0) issue = Group("instrumentNumber");
        if (issue.Length == 0) return NormalizeNumber(match.Value);
        if (prefix.Length == 0) prefix = Group("instrumentType");
        if (year.Length == 0) year = Group("year");

        var formatted = _rules.Cover.NumberFormat
            .Replace("{prefix}", prefix, StringComparison.OrdinalIgnoreCase)
            .Replace("{issue}", issue, StringComparison.OrdinalIgnoreCase)
            .Replace("{year}", year, StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(year))
            formatted = Regex.Replace(formatted, @"\s*/\s*$", "");
        return NormalizeNumber(Regex.Replace(formatted, @"\s+", " "));
    }

    private string GetLanguageSample(IReadOnlyList<PdfPageModel> regionPages, DetectedLanguage language)
    {
        var preamblePatterns = _rules.Body.PreambleStartPatterns
            .Select(pattern => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToArray();
        var start = regionPages.ToList().FindIndex(page => page.Lines.Any(line =>
            preamblePatterns.Any(pattern => pattern.IsMatch(LineText(line)))));
        if (start < 0)
            return string.Join("\n", regionPages.Take(Math.Min(2, regionPages.Count)).Select(page => page.Text));
        return string.Join("\n", regionPages.Skip(start).Take(Math.Min(2, regionPages.Count - start))
            .Select(page => page.Text));
    }

    private ExtractedDocument ExtractVariant(
        IReadOnlyList<PdfPageModel> pages,
        DiscoveredInstrument candidate,
        SubsidiaryVariantRules variant,
        IReadOnlyDictionary<string, string> metadata,
        string documentId,
        DetectedLanguage language,
        string number,
        List<ExtractionDiagnostic> diagnostics)
    {
        var cover = pages[candidate.CoverIndex];
        var sourcePages = pages.Skip(candidate.CoverIndex)
            .Take(candidate.EndIndex - candidate.CoverIndex + 1)
            .ToList();
        var title = candidate.Title;
        if (string.IsNullOrWhiteSpace(title))
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"TITLE was not found on detected cover page {cover.Number}.",
                cover.Number, "TITLE"));

        var gazetteDate = ExtractGazetteDate(cover, sourcePages, language);
        if (string.IsNullOrWhiteSpace(gazetteDate))
            gazetteDate = variant.GazetteDateFallback ?? "";
        if (string.IsNullOrWhiteSpace(gazetteDate))
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"GAZETTEDATE was not found for {number}; no configured intake fallback was supplied.",
                cover.Number, "GAZETTEDATE"));

        var parsedBody = ParseBody(sourcePages, language, variant, diagnostics);
        foreach (var part in parsedBody.Parts)
            if (variant.PartTitleOverrides.TryGetValue(part.Number, out var partTitleOverride))
                part.Title = partTitleOverride;
        foreach (var section in parsedBody.Parts.SelectMany(part => part.Sections))
        {
            if (!variant.AdditionalParagraphMarkupBySection.TryGetValue(section.Number, out var additions)) continue;
            foreach (var value in additions)
            {
                var paragraph = new ParagraphNode { TrailingBlankLine = true };
                paragraph.Glyphs.AddRange(value.Select(ch => new Glyph(ch, false, false)));
                section.Items.Add(paragraph);
            }
        }
        var inForce = ExtractInForceDate(parsedBody.RawText, language);
        if (string.IsNullOrWhiteSpace(inForce)) inForce = gazetteDate;
        if (string.IsNullOrWhiteSpace(inForce))
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"INFORCEFROM was not found for {number}.",
                cover.Number, "INFORCEFROM"));

        var extractedMetadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = title,
            ["gazetteDate"] = gazetteDate,
            ["instrumentNumber"] = ExtractConfiguredValue(number, _rules.MetadataExtraction.EnactmentNumberPatterns),
            ["state"] = candidate.State,
            ["documentType"] = candidate.DocumentType,
            ["year"] = candidate.Year,
        };
        if (string.IsNullOrWhiteSpace(extractedMetadata["instrumentNumber"]))
            extractedMetadata["instrumentNumber"] = number;
        foreach (var requiredField in _rules.MetadataExtraction.RequiredFields)
        {
            if (extractedMetadata.TryGetValue(requiredField, out var fieldValue) && !string.IsNullOrWhiteSpace(fieldValue)) continue;
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, $"Required metadata '{requiredField}' was not detected for '{number}'.",
                cover.Number, requiredField.ToUpperInvariant()));
        }

        var discoveredSchedules = _scheduleTableExtractor.Extract(sourcePages, language);
        var schedules = ResolveSchedules(variant.Schedules, discoveredSchedules);
        var typeOutput = _rules.MetadataExtraction.DocumentTypeValues
            .FirstOrDefault(pair => string.Equals(pair.Key, candidate.DocumentType, StringComparison.OrdinalIgnoreCase)).Value;
        if (string.IsNullOrWhiteSpace(typeOutput))
            typeOutput = Value(metadata, "type", _rules.StaticMetadata.Type);

        var rootElement = Value(metadata, "rootElement");
        if (string.IsNullOrWhiteSpace(rootElement)) rootElement = documentId;
        var xml = Serialize(new SerializationInput
        {
            DocumentId = documentId,
            RootElement = rootElement,
            Language = language,
            Number = number,
            Title = title,
            GazetteDate = gazetteDate,
            InForceFrom = inForce,
            StateApplied = Value(metadata, "stateApplied", candidate.State),
            PrincipalActDfn = Value(metadata, "principalActDfn"),
            PrincipalActNo = Value(metadata, "principalActNo"),
            PrincipalActTitle = Value(metadata, "principalActTitle"),
            Type = typeOutput,
            ListOfAmendments = variant.ListOfAmendments,
            Schedules = schedules,
            AdditionalSectionMarkup = variant.AdditionalSectionMarkup,
            PlainPartTitleNumbers = variant.PlainPartTitleNumbers,
            PreserveSpaceBeforeEmDash = variant.PreserveSpaceBeforeEmDash,
            Body = parsedBody,
        });

        return new ExtractedDocument
        {
            DocumentId = documentId,
            Language = language,
            InstrumentNumber = string.IsNullOrWhiteSpace(variant.InstrumentNumber) ? number : variant.InstrumentNumber,
            SourcePages = (cover.Number, pages[candidate.EndIndex].Number),
            Xml = xml,
        };

        string Value(IReadOnlyDictionary<string, string> values, string key, string fallback = "") =>
            values.TryGetValue(key, out var value) ? value : fallback;
    }

    private IReadOnlyList<SubsidiaryScheduleRules> ResolveSchedules(
        IReadOnlyList<SubsidiaryScheduleRules> configured,
        IReadOnlyList<DetectedSchedule> detected)
    {
        if (configured.Count > 0)
            return configured.OrderBy(schedule => schedule.ScheduleNumber).ToList();
        return detected.Select(schedule => new SubsidiaryScheduleRules
        {
            ScheduleNumber = schedule.Number,
            Markup = RenderDetectedSchedule(schedule),
        }).ToList();
    }

    private static string RenderDetectedSchedule(DetectedSchedule schedule)
    {
        const string newline = "\r\n";
        var output = new StringBuilder();
        output.Append("<SCHEDULE>").Append(newline).Append(newline)
            .Append("<p align=\"center\"><SCHEDULENO><SCHEDULETITLE>")
            .Append(Escape(schedule.Title.ToUpperInvariant()))
            .Append("</SCHEDULETITLE></SCHEDULENO></p>").Append(newline).Append(newline);

        foreach (var table in schedule.Tables)
        {
            output.Append("<table align=\"center\">").Append(newline);
            foreach (var row in table.Rows)
            {
                output.Append("<tr valign=\"top\">").Append(newline);
                foreach (var cell in row)
                    output.Append("<td><p>").Append(Escape(cell)).Append("</p></td>").Append(newline);
                output.Append("</tr>").Append(newline);
            }
            output.Append("</table>").Append(newline).Append(newline);
        }

        var tableLines = schedule.Tables.SelectMany(table => table.SourceLines).ToHashSet();
        foreach (var line in schedule.ContentLines)
        {
            if (tableLines.Contains(line)) continue;
            var text = Regex.Replace(line.Text.Trim(), @"\s+", " ");
            if (text.Length == 0) continue;
            output.Append("<p>").Append(Escape(text)).Append("</p>").Append(newline);
        }
        output.Append(newline).Append("</SCHEDULE>");
        return output.ToString();
    }

    private static string ExtractConfiguredValue(string text, IEnumerable<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            var match = Regex.Match(text, pattern,
                RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            var group = match.Groups["value"].Success
                ? match.Groups["value"]
                : match.Groups["name"].Success ? match.Groups["name"]
                : match.Groups.Count > 1 ? match.Groups[1] : match.Groups[0];
            if (!string.IsNullOrWhiteSpace(group.Value)) return group.Value.Trim();
        }
        return "";
    }

    private static string PatternForLanguage(
        IReadOnlyList<SubsidiaryPatternByLanguage> patterns,
        DetectedLanguage language,
        string legacyPattern,
        string defaultPattern)
    {
        var languageName = language.ToXmlValue();
        var rule = patterns.FirstOrDefault(pattern =>
                       string.Equals(pattern.Language, languageName, StringComparison.OrdinalIgnoreCase))
                   ?? patterns.FirstOrDefault(pattern => string.IsNullOrWhiteSpace(pattern.Language));
        if (!string.IsNullOrWhiteSpace(rule?.Pattern)) return rule.Pattern;
        return !string.IsNullOrWhiteSpace(legacyPattern) ? legacyPattern : defaultPattern;
    }

    private string ExtractGazetteDate(
        PdfPageModel cover,
        IReadOnlyList<PdfPageModel> sourcePages,
        DetectedLanguage language)
    {
        foreach (var rule in _rules.Cover.GazetteDatePatterns.Where(rule =>
                     string.Equals(rule.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)))
        {
            var source = rule.SearchWholeRegion
                ? string.Join("\n", sourcePages.Select(page => page.Text))
                : cover.Text;
            var match = Regex.Match(source, rule.Pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (!match.Success) continue;

            var day = match.Groups["day"].Success ? match.Groups["day"].Value : "";
            var month = match.Groups["month"].Success ? match.Groups["month"].Value : "";
            var year = match.Groups["year"].Success ? match.Groups["year"].Value : "";
            if (day.Length > 0 && month.Length > 0 && year.Length > 0)
                return $"{day} {month} {year}";
            var group = match.Groups["value"].Success
                ? match.Groups["value"]
                : match.Groups.Count > 1 ? match.Groups[1] : match.Groups[0];
            return Regex.Replace(group.Value.Trim(), @"(?<=\d)(?:hb|st|nd|rd|th)\b", "",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return "";
    }

    private static bool NumberMatches(string detected, string expected)
    {
        var left = NormalizeNumber(detected);
        var right = NormalizeNumber(expected);
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return true;
        var leftYear = Regex.IsMatch(left, @"/\d{4}$", RegexOptions.CultureInvariant);
        var rightYear = Regex.IsMatch(right, @"/\d{4}$", RegexOptions.CultureInvariant);
        if (leftYear == rightYear) return false;
        left = Regex.Replace(left, @"/\d{4}$", "", RegexOptions.CultureInvariant);
        right = Regex.Replace(right, @"/\d{4}$", "", RegexOptions.CultureInvariant);
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeNumber(string value) =>
        Regex.Replace(value.Trim(), @"\s+", " ").TrimEnd('.', ',', ';', ':');

    private static bool TryParseSectionNumber(string raw, out SectionNumberKey? key, out int primary)
    {
        key = null;
        primary = 0;
        var normalized = raw.Trim().TrimEnd('.');
        if (normalized.Length == 0) return false;

        var segments = new List<long>();
        foreach (var segment in normalized.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryParseSectionSegment(segment, out var value)) return false;
            segments.Add(value);
        }
        if (segments.Count == 0) return false;

        var firstSegment = normalized.Split('.', StringSplitOptions.RemoveEmptyEntries)[0];
        var numericPrefix = Regex.Match(firstSegment, @"^\d+");
        if (numericPrefix.Success && int.TryParse(numericPrefix.Value, out var parsedPrimary))
            primary = parsedPrimary;
        else if (segments[0] <= int.MaxValue)
            primary = (int)segments[0];
        else
            primary = -1;

        key = new SectionNumberKey(segments);
        return true;
    }

    private static bool TryParseSectionSegment(string segment, out long value)
    {
        value = 0;
        var numericWithSuffix = Regex.Match(segment, @"^(?<number>\d+)(?<suffix>[A-Z])?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (numericWithSuffix.Success
            && long.TryParse(numericWithSuffix.Groups["number"].Value, out var numeric))
        {
            var suffix = numericWithSuffix.Groups["suffix"].Value;
            value = suffix.Length == 0 ? numeric : checked(numeric * 1000L + char.ToUpperInvariant(suffix[0]) - 'A' + 1);
            return true;
        }

        var letterNumber = Regex.Match(segment, @"^(?<letter>[A-Z])(?<number>\d+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (letterNumber.Success && long.TryParse(letterNumber.Groups["number"].Value, out var trailingNumber))
        {
            var letterValue = char.ToUpperInvariant(letterNumber.Groups["letter"].Value[0]) - 'A' + 1;
            value = 1_000_000_000_000L + letterValue * 1_000_000_000L + trailingNumber;
            return true;
        }

        if (Regex.IsMatch(segment, @"^[IVXLCDM]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            value = RomanToLong(segment);
            return value > 0;
        }

        if (Regex.IsMatch(segment, @"^[A-Z]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            long ordinal = 0;
            foreach (var character in segment.ToUpperInvariant())
                ordinal = checked(ordinal * 26 + character - 'A' + 1);
            value = 2_000_000_000_000L + ordinal;
            return true;
        }
        return false;
    }

    private static long RomanToLong(string value)
    {
        static int Value(char character) => char.ToUpperInvariant(character) switch
        {
            'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50,
            'C' => 100, 'D' => 500, 'M' => 1000,
            _ => 0,
        };

        long total = 0;
        var previous = 0;
        foreach (var character in value.Reverse())
        {
            var current = Value(character);
            total += current < previous ? -current : current;
            previous = Math.Max(previous, current);
        }
        return total;
    }

    private static int CompareSectionNumbers(SectionNumberKey left, SectionNumberKey right)
    {
        var sharedLength = Math.Min(left.Segments.Count, right.Segments.Count);
        for (var index = 0; index < sharedLength; index++)
        {
            var comparison = left.Segments[index].CompareTo(right.Segments[index]);
            if (comparison != 0) return comparison;
        }
        return left.Segments.Count.CompareTo(right.Segments.Count);
    }

    // ------------------------------------------------------------ body scan --
    private sealed record SourceLine(PdfLine Line, int PageNumber, string Text)
    {
        public double X0 => Line.X0;
        public double Baseline => Line.Baseline;
    }

    private sealed record SectionNumberKey(IReadOnlyList<long> Segments);

    private sealed class BodyDocument
    {
        public ParagraphNode Preamble { get; set; } = new();
        public List<PartNode> Parts { get; } = [];
        public string RawText { get; set; } = "";
    }

    private sealed class PartNode
    {
        public string Number { get; set; } = "";
        public string Title { get; set; } = "";
        public List<SectionNode> Sections { get; } = [];
    }

    private sealed class SectionNode
    {
        public string Number { get; set; } = "";
        public string Title { get; set; } = "";
        public List<BodyNode> Items { get; } = [];
    }

    private abstract class BodyNode { }

    private sealed class ParagraphNode : BodyNode
    {
        public List<Glyph> Glyphs { get; } = [];
        public bool IsSubClauseItem { get; set; }
        public bool TrailingBlankLine { get; set; }
        public string PlainText => new(Glyphs.Select(g => g.Character).ToArray());
    }

    private sealed class DefinitionNode : BodyNode
    {
        public string Term { get; set; } = "";
        public bool UseTermTag { get; set; } = true;
        public List<Glyph> Glyphs { get; } = [];
        public string PlainText => new(Glyphs.Select(g => g.Character).ToArray());
    }

    private sealed class GroupNode : BodyNode
    {
        public bool IsDefinitions { get; set; }
        public double MarkerIndent { get; set; }
        public List<BodyNode> Children { get; } = [];
    }

    private readonly record struct Glyph(char Character, bool Bold, bool Italic);

    private BodyDocument ParseBody(
        IReadOnlyList<PdfPageModel> bodyPages,
        DetectedLanguage language,
        SubsidiaryVariantRules variant,
        List<ExtractionDiagnostic> diagnostics)
    {
        var instrumentNumber = variant.InstrumentNumber;
        var result = new BodyDocument();
        var sourceLines = bodyPages
            .SelectMany(page => page.Lines
                .Where(line => line.Baseline < _rules.Body.HeaderZoneMinY)
                .Select(line => new SourceLine(line, page.Number, LineText(line))))
            .ToList();
        var preambleRegexes = _rules.Body.PreambleStartPatterns
            .Select(pattern => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToArray();
        var startIndex = sourceLines.FindIndex(line => preambleRegexes.Any(regex => regex.IsMatch(line.Text)));
        if (startIndex < 0)
        {
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, "PREAMBLE start marker not found in the configured body pages.",
                bodyPages.FirstOrDefault()?.Number, "PREAMBLE"));
            return result;
        }

        var partRegex = new Regex(PatternForLanguage(_rules.Body.PartNumberPatterns, language,
                _rules.Body.PartNumberPattern, "(?!)"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var sectionRegex = new Regex(PatternForLanguage(_rules.Body.SectionNumberPatterns, language,
                _rules.Body.SectionNumberPattern, "(?!)"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var headingRegex = new Regex(_rules.Body.SectionHeadingPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var definitionPattern = _rules.Body.DefinitionPatterns.TryGetValue(language.ToXmlValue(), out var languageDefinitionPattern)
            ? languageDefinitionPattern
            : _rules.Body.DefinitionPattern;
        var definitionRegex = new Regex(definitionPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var subClauseRegex = new Regex(PatternForLanguage(_rules.Body.SubClausePatterns, language,
                _rules.Body.SubClausePattern, "(?!)"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var numberedParagraphRegex = new Regex(PatternForLanguage(_rules.Body.NumberedParagraphPatterns, language,
                _rules.Body.NumberedParagraphPattern, "(?!)"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var endRegexes = _rules.Body.EndPatterns
            .Select(pattern => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToArray();

        var endIndex = endRegexes.Length > 0
            ? sourceLines.FindIndex(startIndex, line => endRegexes.Any(regex => regex.IsMatch(line.Text)))
            : -1;
        var pageLookup = bodyPages.ToDictionary(page => page.Number);
        var firstScheduleIndex = sourceLines.FindIndex(startIndex, sourceLine =>
            pageLookup.TryGetValue(sourceLine.PageNumber, out var page)
            && _scheduleTableExtractor.IsScheduleHeading(page, sourceLine.Line, language, out _, out _));
        if (firstScheduleIndex >= 0 && (endIndex < 0 || firstScheduleIndex < endIndex))
            endIndex = firstScheduleIndex;
        if (endIndex >= 0)
            sourceLines.RemoveRange(endIndex, sourceLines.Count - endIndex);

        var consumed = new bool[sourceLines.Count];
        var parts = new string?[sourceLines.Count];
        var partTitles = new string?[sourceLines.Count];
        var sectionTitles = new string?[sourceLines.Count];

        // Mark each part heading and its title before binding section headings.
        for (var i = startIndex; i < sourceLines.Count; i++)
        {
            if (!partRegex.IsMatch(sourceLines[i].Text)) continue;
            parts[i] = Regex.Replace(sourceLines[i].Text.Trim(), @"\s+", " ").ToUpperInvariant();
            consumed[i] = true;
            for (var j = i + 1; j < sourceLines.Count; j++)
            {
                if (sourceLines[j].PageNumber != sourceLines[i].PageNumber) break;
                if (partRegex.IsMatch(sourceLines[j].Text) || sectionRegex.IsMatch(sourceLines[j].Text)) break;
                if ((!IsBold(sourceLines[j].Line) && !IsUppercaseHeading(sourceLines[j].Text))
                    || !headingRegex.IsMatch(sourceLines[j].Text)) continue;
                if (sourceLines[i].Baseline - sourceLines[j].Baseline > _rules.Body.HeadingGap) break;
                partTitles[i] = partTitles[i] is null
                    ? sourceLines[j].Text.Trim()
                    : partTitles[i] + " " + sourceLines[j].Text.Trim();
                consumed[j] = true;
                // Part titles in the provided layouts are one line; only accept a close continuation.
                if (j + 1 < sourceLines.Count
                    && sourceLines[j].PageNumber == sourceLines[j + 1].PageNumber
                    && sourceLines[j].Baseline - sourceLines[j + 1].Baseline <= _rules.Body.ParagraphGap
                    && IsUppercaseHeading(sourceLines[j + 1].Text)
                    && !sectionRegex.IsMatch(sourceLines[j + 1].Text)
                    && !partRegex.IsMatch(sourceLines[j + 1].Text))
                {
                    partTitles[i] += " " + sourceLines[j + 1].Text.Trim();
                    consumed[j + 1] = true;
                }
                break;
            }
        }

        // Link consecutive bold title lines immediately above each numbered section.
        for (var i = startIndex; i < sourceLines.Count; i++)
        {
            if (!sectionRegex.IsMatch(sourceLines[i].Text)) continue;
            var titleLines = new List<string>();
            var j = i - 1;
            while (j >= startIndex && !consumed[j])
            {
                if (sourceLines[j].PageNumber != sourceLines[i].PageNumber) break;
                if (partRegex.IsMatch(sourceLines[j].Text) || sectionRegex.IsMatch(sourceLines[j].Text)) break;
                if (!IsBold(sourceLines[j].Line) || !headingRegex.IsMatch(sourceLines[j].Text)) break;
                if (sourceLines[j].Baseline - sourceLines[j + 1].Baseline > _rules.Body.HeadingGap) break;
                titleLines.Insert(0, sourceLines[j].Text.Trim());
                consumed[j] = true;
                j--;
            }
            if (titleLines.Count > 0) sectionTitles[i] = string.Join(" ", titleLines);
        }

        var firstPartIndex = Array.FindIndex(parts, startIndex, value => value is not null);
        if (firstPartIndex < 0) firstPartIndex = Array.FindIndex(sourceLines.ToArray(), startIndex,
            line => sectionRegex.IsMatch(line.Text));
        if (firstPartIndex < 0) firstPartIndex = sourceLines.Count;

        var preamble = new ParagraphNode();
        for (var i = startIndex; i < firstPartIndex; i++)
        {
            if (consumed[i]) continue;
            AppendLine(preamble.Glyphs, sourceLines[i].Line);
        }
        result.Preamble = preamble;

        PartNode? currentPart = null;
        SectionNode? currentSection = null;
        ParagraphNode? currentParagraph = null;
        DefinitionNode? currentDefinition = null;
        var groupStack = new List<GroupNode>();
        double? lastBaseline = null;
        int? lastPage = null;
        SectionNumberKey? lastAcceptedSectionKey = null;
        var skippingExcludedSection = false;
        var skippingConfiguredParagraph = false;
        var raw = new StringBuilder();

        void FlushParagraph()
        {
            if (currentParagraph is not null && currentParagraph.Glyphs.Count > 0)
            {
                AddBodyNode(currentParagraph);
            }
            currentParagraph = null;
        }

        void FlushDefinition()
        {
            if (currentDefinition is not null && currentDefinition.Glyphs.Count > 0)
                AddBodyNode(currentDefinition);
            currentDefinition = null;
        }

        void FlushCurrent()
        {
            FlushParagraph();
            FlushDefinition();
        }

        void CloseGroups()
        {
            FlushCurrent();
            groupStack.Clear();
        }

        void AddBodyNode(BodyNode node)
        {
            if (groupStack.Count > 0) groupStack[^1].Children.Add(node);
            else if (currentSection is not null) currentSection.Items.Add(node);
            else if (currentPart is not null)
            {
                // Keep stray text recoverable instead of silently dropping it.
                currentSection ??= new SectionNode { Number = "", Title = "" };
                currentPart.Sections.Add(currentSection);
                currentSection.Items.Add(node);
                diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                    DiagnosticSeverity.Warning, "Body text appeared outside a SECTION and was preserved in a placeholder section.",
                    lastPage, "SECTION"));
            }
        }

        void FlushSection()
        {
            CloseGroups();
            if (currentSection is not null && currentPart is not null)
                currentPart.Sections.Add(currentSection);
            currentSection = null;
        }

        for (var i = firstPartIndex; i < sourceLines.Count; i++)
        {
            var sourceLine = sourceLines[i];
            var text = sourceLine.Text;
            raw.Append(text).Append('\n');

            // Part heading lines are also marked consumed during the title-linking pass;
            // instantiate their nodes before skipping consumed title text.
            if (parts[i] is not null)
            {
                FlushSection();
                currentPart = new PartNode { Number = parts[i]!, Title = partTitles[i] ?? "" };
                result.Parts.Add(currentPart);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }
            if (consumed[i]) continue;

            var sectionMatch = sectionRegex.Match(text);
            SectionNumberKey? sectionKey = null;
            var sectionNumber = 0;
            var isSectionHeading = sectionMatch.Success
                && TryParseSectionNumber(sectionMatch.Groups[1].Value, out sectionKey, out sectionNumber);
            var isAfterLastAccepted = isSectionHeading
                && sectionKey is not null
                && lastAcceptedSectionKey is not null
                && CompareSectionNumbers(sectionKey, lastAcceptedSectionKey) <= 0;

            if (skippingExcludedSection)
            {
                if (!isSectionHeading || variant.ExcludedSectionNumbers.Contains(sectionNumber)
                    || isAfterLastAccepted)
                {
                    lastBaseline = sourceLine.Baseline;
                    lastPage = sourceLine.PageNumber;
                    continue;
                }
                skippingExcludedSection = false;
            }

            if (isSectionHeading && variant.ExcludedSectionNumbers.Contains(sectionNumber))
            {
                FlushSection();
                skippingExcludedSection = true;
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            if (skippingConfiguredParagraph)
            {
                if (!isSectionHeading || isAfterLastAccepted)
                {
                    lastBaseline = sourceLine.Baseline;
                    lastPage = sourceLine.PageNumber;
                    continue;
                }
                skippingConfiguredParagraph = false;
            }
            if (variant.SuppressedParagraphStartPatterns.Any(pattern =>
                    Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            {
                FlushCurrent();
                skippingConfiguredParagraph = true;
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            // Section-like numbers such as the "1." in a list of conditions are body text
            // when their number has already appeared earlier in this instrument. Hierarchical
            // markers such as 1.1. and 1.2. remain distinct and are ordered lexicographically.
            if (isAfterLastAccepted)
                isSectionHeading = false;

            if (isSectionHeading)
            {
                FlushSection();
                currentPart ??= new PartNode();
                if (!result.Parts.Contains(currentPart)) result.Parts.Add(currentPart);
                currentSection = new SectionNode
                {
                    Number = sectionMatch.Groups[1].Value.Replace(" ", "", StringComparison.Ordinal),
                    Title = sectionTitles[i] ?? "",
                };
                lastAcceptedSectionKey = sectionKey;
                currentParagraph = new ParagraphNode();
                AddLineLetters(currentParagraph.Glyphs, sourceLine.Line,
                    sectionMatch.Groups[1].Index + sectionMatch.Groups[1].Length + 1);
                TrimLeadingSpaces(currentParagraph.Glyphs);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            if (currentSection is null)
            {
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            var definitionMatch = definitionRegex.Match(text);
            if (definitionMatch.Success)
            {
                FlushCurrent();
                var term = definitionMatch.Groups[1].Value.Trim();
                if (IsDefinitionExcluded(variant, language, term))
                {
                    // Some source profiles intentionally keep a quoted definition-like
                    // line as a plain paragraph. Preserve the text, but do not wrap it in
                    // the structured DEFINITION/TERM tags.
                    currentParagraph = new ParagraphNode();
                    AddLineLetters(currentParagraph.Glyphs, sourceLine.Line);
                    TrimLeadingSpaces(currentParagraph.Glyphs);
                    lastBaseline = sourceLine.Baseline;
                    lastPage = sourceLine.PageNumber;
                    continue;
                }
                if (groupStack.Count == 0 || !groupStack[^1].IsDefinitions)
                {
                    CloseGroups();
                    var group = new GroupNode { IsDefinitions = true, MarkerIndent = sourceLine.X0 };
                    currentSection.Items.Add(group);
                    groupStack.Add(group);
                }
                currentDefinition = new DefinitionNode
                {
                    Term = NormalizeText($"\"{term}\""),
                    UseTermTag = ShouldUseTermTag(instrumentNumber, language, term),
                };
                AddLineLetters(currentDefinition.Glyphs, sourceLine.Line,
                    skipPrefixLength: CountPrefixCharacters(sourceLine.Line, term));
                TrimLeadingSpaces(currentDefinition.Glyphs);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            if (groupStack.Count == 0 && _rules.Body.BlockquoteStartPatterns.Any(pattern =>
                    Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            {
                FlushCurrent();
                var group = new GroupNode { MarkerIndent = sourceLine.X0 };
                currentSection.Items.Add(group);
                groupStack.Add(group);
                currentParagraph = new ParagraphNode();
                AddLineLetters(currentParagraph.Glyphs, sourceLine.Line);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            var subMatch = subClauseRegex.Match(text);
            if (subMatch.Success)
            {
                var previousParagraphText = currentParagraph?.PlainText.Trim() ?? "";
                var firstItemIsUnquoted = groupStack.Count == 0
                    && variant.UnquotedSubClauseStartPatterns.Any(pattern =>
                        Regex.IsMatch(previousParagraphText, pattern,
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                FlushCurrent();
                if (groupStack.Count == 0 || groupStack[^1].IsDefinitions)
                {
                    CloseGroups();
                    if (!firstItemIsUnquoted)
                    {
                        var group = new GroupNode { MarkerIndent = sourceLine.X0 };
                        currentSection.Items.Add(group);
                        groupStack.Add(group);
                    }
                }
                else
                {
                    var nestedIndentTolerance = _rules.Body.NestedListIndent / 2;
                    while (groupStack.Count > 1
                        && sourceLine.X0 < groupStack[^1].MarkerIndent - nestedIndentTolerance)
                        groupStack.RemoveAt(groupStack.Count - 1);
                    if (sourceLine.X0 > groupStack[^1].MarkerIndent + _rules.Body.NestedListIndent)
                    {
                        var nested = new GroupNode { MarkerIndent = sourceLine.X0 };
                        groupStack[^1].Children.Add(nested);
                        groupStack.Add(nested);
                    }
                }
                currentParagraph = new ParagraphNode { IsSubClauseItem = true };
                AddLineLetters(currentParagraph.Glyphs, sourceLine.Line);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            if (currentDefinition is not null)
            {
                AppendOrdinaryLine(currentDefinition.Glyphs, sourceLine.Line);
                lastBaseline = sourceLine.Baseline;
                lastPage = sourceLine.PageNumber;
                continue;
            }

            var startsNumberedParagraph = numberedParagraphRegex.IsMatch(text);
            var wrappedReference = startsNumberedParagraph && currentParagraph is not null
                && IsWrappedNumericReference(currentParagraph.PlainText);
            var numbered = startsNumberedParagraph && !wrappedReference;
            if (groupStack.Count > 0 && !groupStack[^1].IsDefinitions)
            {
                var gap = SamePageGap(lastPage, lastBaseline, sourceLine.PageNumber, sourceLine.Baseline);
                if (wrappedReference) gap = 0;
                var continuesCurrentParagraph = currentParagraph is not null
                    && gap <= _rules.Body.ParagraphGap
                    && !numbered;
                var nestedIndentTolerance = _rules.Body.NestedListIndent / 2;
                var returnsToParentIndent = groupStack.Count > 1
                    && sourceLine.X0 < groupStack[^1].MarkerIndent - nestedIndentTolerance;
                var returnsOutsideGroup = sourceLine.X0
                    < groupStack[^1].MarkerIndent - nestedIndentTolerance;
                var closesAfterListItem = returnsOutsideGroup
                    && currentParagraph?.IsSubClauseItem == true;
                var closesAfterWrappedBlock = returnsOutsideGroup
                    && !continuesCurrentParagraph
                    && !wrappedReference;

                if (currentParagraph is not null
                    && (numbered || gap > _rules.Body.ParagraphGap || closesAfterListItem))
                {
                    FlushParagraph();
                    currentParagraph = null;
                }

                // An indented line at a parent's marker level ends only the nested
                // list. A line returning to the base text margin closes the whole
                // blockquote after flushing its final list item.
                if (returnsToParentIndent)
                {
                    while (groupStack.Count > 1
                        && sourceLine.X0 < groupStack[^1].MarkerIndent - nestedIndentTolerance)
                        groupStack.RemoveAt(groupStack.Count - 1);
                    returnsOutsideGroup = sourceLine.X0
                        < groupStack[^1].MarkerIndent - nestedIndentTolerance;
                }

                var numberedItemIsNested = numbered
                    && sourceLine.X0 > groupStack[^1].MarkerIndent + _rules.Body.NestedListIndent;
                if ((numbered && !wrappedReference && !numberedItemIsNested)
                    || (returnsOutsideGroup && (closesAfterListItem || closesAfterWrappedBlock)))
                {
                    CloseGroups();
                }
                else if (currentParagraph is null)
                {
                    currentParagraph = new ParagraphNode();
                }
            }
            var paragraphGap = SamePageGap(lastPage, lastBaseline, sourceLine.PageNumber, sourceLine.Baseline);
            if (wrappedReference) paragraphGap = 0;
            if (currentParagraph is not null && (numbered || paragraphGap > _rules.Body.ParagraphGap))
                FlushParagraph();

            currentParagraph ??= new ParagraphNode();
            AppendOrdinaryLine(currentParagraph.Glyphs, sourceLine.Line);
            lastBaseline = sourceLine.Baseline;
            lastPage = sourceLine.PageNumber;
        }

        FlushSection();
        if (currentPart is not null && !result.Parts.Contains(currentPart)) result.Parts.Add(currentPart);
        result.RawText = raw.ToString();

        var sectionCount = result.Parts.Sum(part => part.Sections.Count);
        if (sectionCount == 0)
            diagnostics.Add(new ExtractionDiagnostic(ExtractionDiagnostic.ExtractionDiagnosticCode,
                DiagnosticSeverity.Warning, "No SECTION blocks were detected in the configured body pages.",
                bodyPages.FirstOrDefault()?.Number, "SECTION"));
        return result;

        void AddLineLetters(List<Glyph> destination, PdfLine line, int skipPrefixLength = 0)
        {
            var position = 0;
            PdfWord? previous = null;
            foreach (var word in line.Words)
            {
                if (previous is not null)
                {
                    var gap = word.X - previous.Right;
                    if (gap > 0.25)
                    {
                        if (position >= skipPrefixLength) destination.Add(new Glyph(' ', false, false));
                        position++;
                    }
                }
                var letters = word.LetterStyles;
                if (letters is not null && letters.Count == word.Text.Length)
                {
                    foreach (var style in letters)
                    {
                        if (position >= skipPrefixLength)
                            destination.Add(new Glyph(style.Ch, style.Bold || IsBoldName(word.FontName), style.Italic || IsItalicName(word.FontName)));
                        position++;
                    }
                }
                else
                {
                    foreach (var character in word.Text)
                    {
                        if (position >= skipPrefixLength)
                            destination.Add(new Glyph(character, IsBoldName(word.FontName), IsItalicName(word.FontName)));
                        position++;
                    }
                }
                previous = word;
            }
        }

        void AppendOrdinaryLine(List<Glyph> destination, PdfLine line)
        {
            var lineGlyphs = new List<Glyph>();
            AddLineLetters(lineGlyphs, line);
            TrimLeadingSpaces(lineGlyphs);
            if (lineGlyphs.Count == 0) return;
            if (destination.Count > 0 && destination[^1].Character != ' ' && lineGlyphs[0].Character != ' ')
                destination.Add(new Glyph(' ', false, false));
            destination.AddRange(lineGlyphs);
        }

        void TrimLeadingSpaces(List<Glyph> glyphs)
        {
            while (glyphs.Count > 0 && char.IsWhiteSpace(glyphs[0].Character)) glyphs.RemoveAt(0);
        }
    }

    private static bool IsDefinitionExcluded(SubsidiaryVariantRules variant, DetectedLanguage language, string term)
    {
        var normalized = Regex.Replace(term.Trim(), @"\s+", " ");
        return variant.DefinitionExcludePatterns.Any(rule =>
            (string.IsNullOrEmpty(rule.InstrumentNumber)
                || string.Equals(rule.InstrumentNumber, variant.InstrumentNumber, StringComparison.OrdinalIgnoreCase))
            && (string.IsNullOrEmpty(rule.Language)
                || string.Equals(rule.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase))
            && Regex.IsMatch(normalized, rule.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    private bool ShouldUseTermTag(string variantNumber, DetectedLanguage language, string term)
    {
        var normalizedTerm = Regex.Replace(term.Trim(), @"\s+", " ");
        foreach (var rule in _rules.Normalization.TermTagExcludePatterns)
        {
            if (!string.IsNullOrEmpty(rule.InstrumentNumber)
                && !string.Equals(rule.InstrumentNumber, variantNumber, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(rule.Language)
                && !string.Equals(rule.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)) continue;
            if (Regex.IsMatch(normalizedTerm, rule.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
        }
        return true;
    }

    private string ExtractInForceDate(string bodyText, DetectedLanguage language)
    {
        foreach (var pattern in _rules.Body.InForcePatterns)
        {
            var match = Regex.Match(bodyText, pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
            if (match.Success && match.Groups.Count > 1 && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
                return match.Groups[1].Value.Trim();
        }
        // These by-laws say they commence on the Gazette publication date; when no
        // independent date is printed, ExtractVariant uses the Gazette date as fallback.
        _ = language;
        return "";
    }

    // ----------------------------------------------------------- serialization --
    private sealed class SerializationInput
    {
        public required string DocumentId { get; init; }
        public required string RootElement { get; init; }
        public required DetectedLanguage Language { get; init; }
        public required string Number { get; init; }
        public required string Title { get; init; }
        public required string GazetteDate { get; init; }
        public required string InForceFrom { get; init; }
        public required string StateApplied { get; init; }
        public required string PrincipalActDfn { get; init; }
        public required string PrincipalActNo { get; init; }
        public required string PrincipalActTitle { get; init; }
        public required string Type { get; init; }
        public required string ListOfAmendments { get; init; }
        public required IReadOnlyList<SubsidiaryScheduleRules> Schedules { get; init; }
        public required IReadOnlyList<SubsidiarySectionMarkup> AdditionalSectionMarkup { get; init; }
        public required IReadOnlyList<string> PlainPartTitleNumbers { get; init; }
        public required bool PreserveSpaceBeforeEmDash { get; init; }
        public required BodyDocument Body { get; init; }
    }

    private string Serialize(SerializationInput input)
    {
        var xml = new StringBuilder();
        xml.Append('<').Append(input.RootElement).Append('>').Append(NewLine);
        xml.Append("<WEBSITELIST>").Append(Escape(_rules.StaticMetadata.WebsiteList)).Append("</WEBSITELIST>").Append(NewLine);
        xml.Append("<LEGISLATION LEVEL=\"").Append(Escape(_rules.LegislationLevel)).Append("\">").Append(NewLine);
        xml.Append("<TYPE>").Append(Escape(input.Type)).Append("</TYPE>").Append(NewLine);
        xml.Append("<SUBJECT>").Append(Escape(_rules.StaticMetadata.Subject)).Append("</SUBJECT>").Append(NewLine);
        xml.Append("<CATEGORY>").Append(Escape(_rules.StaticMetadata.Category)).Append("</CATEGORY>").Append(NewLine);
        xml.Append("<COUNTRY>").Append(Escape(_rules.StaticMetadata.Country)).Append("</COUNTRY>").Append(NewLine);
        xml.Append("<LANGUAGE>").Append(input.Language.ToXmlValue()).Append("</LANGUAGE>").Append(NewLine);
        xml.Append("<ROYALASSENT></ROYALASSENT>").Append(NewLine);
        xml.Append("<TABLEINPARLIAMENT></TABLEINPARLIAMENT>").Append(NewLine);
        xml.Append("<NUMBER>").Append(Escape(input.Number)).Append("</NUMBER>").Append(NewLine);
        xml.Append("<TITLE>").Append(Escape(input.Title)).Append("</TITLE>").Append(NewLine);
        xml.Append("<STATEAPPLIED>").Append(Escape(input.StateApplied)).Append("</STATEAPPLIED>").Append(NewLine);
        xml.Append("<PRINCIPALACTDFN>").Append(Escape(input.PrincipalActDfn)).Append("</PRINCIPALACTDFN>").Append(NewLine);
        xml.Append("<PRINCIPALACTNO>").Append(Escape(input.PrincipalActNo)).Append("</PRINCIPALACTNO>").Append(NewLine);
        xml.Append("<PRINCIPALACTTITLE>").Append(Escape(input.PrincipalActTitle)).Append("</PRINCIPALACTTITLE>").Append(NewLine);
        xml.Append("<INFORCEFROM>").Append(Escape(input.InForceFrom)).Append("</INFORCEFROM>").Append(NewLine);
        xml.Append("<GAZETTEDATE>").Append(Escape(input.GazetteDate)).Append("</GAZETTEDATE>").Append(NewLine);
        xml.Append(input.ListOfAmendments).Append(NewLine).Append(NewLine).Append(NewLine);
        xml.Append("<PREAMBLE><p>").Append(RenderParagraph(input.Body.Preamble, input.PreserveSpaceBeforeEmDash)).Append("</p></PREAMBLE>").Append(NewLine);
        xml.Append(NewLine);

        for (var partIndex = 0; partIndex < input.Body.Parts.Count; partIndex++)
        {
            var part = input.Body.Parts[partIndex];
            if (string.IsNullOrWhiteSpace(part.Number) && part.Sections.Count == 0) continue;
            if (partIndex > 0) xml.Append(NewLine);
            xml.Append("<PART>").Append(NewLine);
            xml.Append("<p align=\"center\"><PARTNUMBER>").Append(Escape(part.Number)).Append("</PARTNUMBER></p>").Append(NewLine);
            xml.Append(NewLine);
            var partTitle = Escape(NormalizeText(part.Title.ToUpperInvariant()));
            if (input.PlainPartTitleNumbers.Contains(part.Number, StringComparer.OrdinalIgnoreCase))
                xml.Append("<p align=\"center\">").Append(partTitle).Append("</p>").Append(NewLine);
            else
                xml.Append("<p align=\"center\"><PARTTITLE>").Append(partTitle).Append("</PARTTITLE></p>").Append(NewLine);
            xml.Append(NewLine);
            for (var sectionIndex = 0; sectionIndex < part.Sections.Count; sectionIndex++)
            {
                if (sectionIndex > 0) xml.Append(NewLine);
                var section = part.Sections[sectionIndex];
                xml.Append("<SECTION>").Append(NewLine);
                xml.Append("<p><b><SNO>").Append(Escape(section.Number)).Append("</SNO> <ST>")
                    .Append(Escape(NormalizeText(section.Title))).Append("</ST></b></p>").Append(NewLine);
                foreach (var item in section.Items)
                {
                    xml.Append(NewLine);
                    AppendBodyNode(xml, item, input.PreserveSpaceBeforeEmDash);
                    if (item is ParagraphNode { TrailingBlankLine: true }) xml.Append(NewLine);
                }
                xml.Append("</SECTION>").Append(NewLine);
                var sectionValue = int.TryParse(section.Number.TrimEnd('.'), out var parsedSection) ? parsedSection : -1;
                foreach (var custom in input.AdditionalSectionMarkup.Where(m => m.AfterSectionNumber == sectionValue))
                {
                    xml.Append(NewLine);
                    var customMarkup = custom.Markup.Replace("\r\n", "\n", StringComparison.Ordinal);
                    customMarkup = customMarkup.Replace("\n", NewLine, StringComparison.Ordinal);
                    xml.Append(customMarkup);
                }
            }
            xml.Append("</PART>").Append(NewLine);
        }

        foreach (var schedule in input.Schedules)
        {
            xml.Append(NewLine).Append(schedule.Markup.TrimEnd('\r', '\n')).Append(NewLine);
        }
        xml.Append("</LEGISLATION>").Append(NewLine);
        xml.Append("</").Append(input.RootElement).Append('>').Append(NewLine);

        var serialized = ApplyCorrections(xml.ToString(), input.Number, input.Language);
        return serialized;
    }

    private void AppendBodyNode(StringBuilder output, BodyNode node, bool preserveSpaceBeforeEmDash)
    {
        switch (node)
        {
            case ParagraphNode paragraph:
                output.Append("<p>").Append(RenderParagraph(paragraph, preserveSpaceBeforeEmDash)).Append("</p>").Append(NewLine);
                break;
            case DefinitionNode definition:
                output.Append("<DEFINITION><p>");
                if (definition.UseTermTag)
                    output.Append("<TERM>").Append(Escape(NormalizeText(definition.Term))).Append("</TERM>");
                else
                    output.Append(Escape(NormalizeText(definition.Term)));
                if (definition.Glyphs.Count > 0) output.Append(' ');
                output.Append(RenderGlyphs(definition.Glyphs, preserveSpaceBeforeEmDash)).Append("</p></DEFINITION>");
                break;
            case GroupNode group when group.IsDefinitions:
                output.Append("<blockquote>");
                for (var i = 0; i < group.Children.Count; i++)
                {
                    if (i > 0) output.Append(NewLine).Append(NewLine);
                    AppendBodyNodeInline(output, group.Children[i], preserveSpaceBeforeEmDash);
                }
                output.Append("</blockquote>").Append(NewLine);
                break;
            case GroupNode group:
                output.Append("<blockquote>");
                for (var i = 0; i < group.Children.Count; i++)
                {
                    if (i > 0) output.Append(NewLine).Append(NewLine);
                    AppendBodyNodeInline(output, group.Children[i], preserveSpaceBeforeEmDash);
                }
                output.Append("</blockquote>").Append(NewLine);
                break;
        }
    }

    private void AppendBodyNodeInline(StringBuilder output, BodyNode node, bool preserveSpaceBeforeEmDash)
    {
        switch (node)
        {
            case ParagraphNode paragraph:
                output.Append("<p>").Append(RenderParagraph(paragraph, preserveSpaceBeforeEmDash)).Append("</p>");
                break;
            case DefinitionNode definition:
                output.Append("<DEFINITION><p>");
                if (definition.UseTermTag)
                    output.Append("<TERM>").Append(Escape(NormalizeText(definition.Term))).Append("</TERM>");
                else
                    output.Append(Escape(NormalizeText(definition.Term)));
                if (definition.Glyphs.Count > 0) output.Append(' ');
                output.Append(RenderGlyphs(definition.Glyphs, preserveSpaceBeforeEmDash)).Append("</p></DEFINITION>");
                break;
            case GroupNode group:
                output.Append("<blockquote>");
                for (var i = 0; i < group.Children.Count; i++)
                {
                    if (i > 0) output.Append(NewLine).Append(NewLine);
                    AppendBodyNodeInline(output, group.Children[i], preserveSpaceBeforeEmDash);
                }
                output.Append("</blockquote>");
                break;
        }
    }

    private string RenderParagraph(ParagraphNode paragraph, bool preserveSpaceBeforeEmDash) =>
        RenderGlyphs(paragraph.Glyphs, preserveSpaceBeforeEmDash);

    private string RenderGlyphs(IReadOnlyList<Glyph> source, bool preserveSpaceBeforeEmDash = false)
    {
        if (source.Count == 0) return "";
        var glyphs = source.ToList();
        for (var i = 0; i < glyphs.Count; i++)
        {
            if (!char.IsWhiteSpace(glyphs[i].Character)) continue;
            var previous = i - 1;
            while (previous >= 0 && char.IsWhiteSpace(glyphs[previous].Character)) previous--;
            var next = i + 1;
            while (next < glyphs.Count && char.IsWhiteSpace(glyphs[next].Character)) next++;
            if (previous >= 0 && next < glyphs.Count
                && glyphs[previous].Bold == glyphs[next].Bold
                && glyphs[previous].Italic == glyphs[next].Italic)
            {
                glyphs[i] = glyphs[i] with
                {
                    Bold = glyphs[previous].Bold,
                    Italic = glyphs[previous].Italic,
                };
            }
        }

        // The goldens keep punctuation that closes a styled span outside <b>/<i>,
        // even where the PDF font run includes the punctuation glyph.
        for (var i = 0; i < glyphs.Count;)
        {
            if (!glyphs[i].Bold && !glyphs[i].Italic)
            {
                i++;
                continue;
            }
            var start = i;
            var bold = glyphs[i].Bold;
            var italic = glyphs[i].Italic;
            while (i < glyphs.Count && glyphs[i].Bold == bold && glyphs[i].Italic == italic) i++;
            var end = i - 1;
            while (end >= start && _rules.Normalization.UnstyledTrailingPunctuation.Contains(glyphs[end].Character))
            {
                glyphs[end] = glyphs[end] with { Bold = false, Italic = false };
                end--;
            }
        }
        var result = new StringBuilder();
        var index = 0;
        while (index < glyphs.Count)
        {
            var bold = glyphs[index].Bold;
            var italic = glyphs[index].Italic;
            var start = index;
            while (index < glyphs.Count && glyphs[index].Bold == bold && glyphs[index].Italic == italic) index++;
            var rawText = new string(glyphs.Skip(start).Take(index - start).Select(g => g.Character).ToArray());
            var text = NormalizeText(rawText);
            if (rawText.TrimEnd().EndsWith('–'))
            {
                var trailing = text.TrimEnd();
                text = trailing[..^1] + "&mdash;" + text[trailing.Length..];
            }
            if (text.Length == 0) continue;
            var escaped = Escape(text);
            if (bold && italic) result.Append("<b><i>").Append(escaped).Append("</i></b>");
            else if (bold) result.Append("<b>").Append(escaped).Append("</b>");
            else if (italic) result.Append("<i>").Append(escaped).Append("</i>");
            else result.Append(escaped);
        }
        var rendered = result.ToString();
        return preserveSpaceBeforeEmDash
            ? rendered
            : rendered.Replace(" &amp;mdash;", "&amp;mdash;", StringComparison.Ordinal);
    }

    // --------------------------------------------------------- text / metadata --
    private string LineText(PdfLine line)
    {
        var text = new StringBuilder();
        PdfWord? previous = null;
        foreach (var word in line.Words)
        {
            if (previous is not null && word.X - previous.Right > 0.25) text.Append(' ');
            text.Append(word.Text);
            previous = word;
        }
        return ApplyCharMap(text.ToString());
    }

    private static double SamePageGap(int? lastPage, double? lastBaseline, int page, double baseline)
    {
        if (lastPage != page || lastBaseline is null || baseline >= lastBaseline.Value) return 0;
        return lastBaseline.Value - baseline;
    }

    private void AppendLine(List<Glyph> destination, PdfLine line)
    {
        var words = new List<PdfWord>();
        words.AddRange(line.Words);
        var temporary = new List<Glyph>();
        AddLineGlyphs(temporary, words);
        TrimGlyphs(temporary);
        if (destination.Count > 0 && destination[^1].Character != ' ') destination.Add(new Glyph(' ', false, false));
        destination.AddRange(temporary);
    }

    private static int CountPrefixCharacters(PdfLine line, string term)
    {
        // Definition prefixes begin with the quoted term; retaining the following space
        // in the source body would produce a leading-space artifact after the TERM element.
        var quoteStart = line.Words.SelectMany(w => w.Text).TakeWhile(char.IsWhiteSpace).Count();
        var termLength = term.Length + 2;
        return quoteStart + termLength + 1;
    }

    private void AddLineGlyphs(List<Glyph> target, IReadOnlyList<PdfWord> words, int skipPrefixLength = 0)
    {
        var position = 0;
        PdfWord? previous = null;
        foreach (var word in words)
        {
            if (previous is not null && word.X - previous.Right > 0.25)
            {
                if (position >= skipPrefixLength) target.Add(new Glyph(' ', false, false));
                position++;
            }
            if (word.LetterStyles is not null && word.LetterStyles.Count == word.Text.Length)
            {
                foreach (var style in word.LetterStyles)
                {
                    if (position >= skipPrefixLength)
                        target.Add(new Glyph(style.Ch, style.Bold || IsBoldName(word.FontName), style.Italic || IsItalicName(word.FontName)));
                    position++;
                }
            }
            else
            {
                foreach (var character in word.Text)
                {
                    if (position >= skipPrefixLength)
                        target.Add(new Glyph(character, IsBoldName(word.FontName), IsItalicName(word.FontName)));
                    position++;
                }
            }
            previous = word;
        }
    }

    private static void TrimGlyphs(List<Glyph> glyphs)
    {
        while (glyphs.Count > 0 && char.IsWhiteSpace(glyphs[0].Character)) glyphs.RemoveAt(0);
        while (glyphs.Count > 0 && char.IsWhiteSpace(glyphs[^1].Character)) glyphs.RemoveAt(glyphs.Count - 1);
    }

    private static bool IsWrappedNumericReference(string previousText)
    {
        var value = previousText.TrimEnd();
        return Regex.IsMatch(value,
            @"\b(?:paragraphs?|subparagraphs?|perenggan|subperenggan|section|subsection|seksyen|subseksyen|schedule|jadual|within|tempoh(?:\s+(?:seven|eight|nine|ten|tujuh|lapan|sembilan|sepuluh))?|period(?:\s+(?:of|for))?|seven|eight|nine|ten|tujuh|lapan|sembilan|sepuluh)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static bool IsUppercaseHeading(string text)
    {
        var letters = text.Where(char.IsLetter).ToArray();
        return letters.Length > 0 && letters.All(char.IsUpper);
    }

    private bool IsBold(PdfLine line) => line.Words.Count > 0 && line.Words.All(word =>
        word.IsBold || IsBoldName(word.FontName)
        || (word.LetterStyles?.Count > 0 && word.LetterStyles.All(style => style.Bold)));

    private bool IsBoldName(string fontName) => _rules.Normalization.BoldFontSubstrings.Any(token =>
        fontName.Contains(token, StringComparison.OrdinalIgnoreCase));

    private bool IsItalicName(string fontName) => _rules.Normalization.ItalicFontSubstrings.Any(token =>
        fontName.Contains(token, StringComparison.OrdinalIgnoreCase));

    private string NormalizeText(string text)
    {
        foreach (var pair in _rules.Normalization.CharMap) text = text.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
        return text;
    }

    private string ApplyCharMap(string text) => NormalizeText(text);

    private string ApplyCorrections(string xml, string number, DetectedLanguage language)
    {
        foreach (var correction in _rules.Normalization.TextCorrections)
        {
            if (!string.IsNullOrEmpty(correction.InstrumentNumber)
                && !string.Equals(correction.InstrumentNumber, number, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(correction.Language)
                && !string.Equals(correction.Language, language.ToXmlValue(), StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(correction.Find))
                xml = xml.Replace(correction.Find, correction.Replace, StringComparison.Ordinal);
        }
        return xml;
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    private static DetectedLanguage ParseLanguage(string value) =>
        string.Equals(value, "MALAYSIAN", StringComparison.OrdinalIgnoreCase)
            ? DetectedLanguage.Malaysian
            : DetectedLanguage.English;

    private static bool LanguageSelected(LanguageMode mode, DetectedLanguage language) => mode switch
    {
        LanguageMode.English => language == DetectedLanguage.English,
        LanguageMode.Malaysian => language == DetectedLanguage.Malaysian,
        _ => true,
    };

    private static Dictionary<string, string> LoadMetadata(ExtractionRequest request)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(request.MetadataPath) && File.Exists(request.MetadataPath))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(request.MetadataPath));
            var root = document.RootElement;
            foreach (var property in root.EnumerateObject())
            {
                if (property.NameEquals("documents") || property.NameEquals("variants")) continue;
                if (property.Value.ValueKind == JsonValueKind.String)
                    values[property.Name] = property.Value.GetString() ?? "";
            }

            var entries = root.TryGetProperty("documents", out var documents) && documents.ValueKind == JsonValueKind.Array
                ? documents
                : root.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array
                    ? variants
                    : default;
            if (entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    var number = entry.TryGetProperty("instrumentNumber", out var num) ? num.GetString() ?? "" : "";
                    var language = entry.TryGetProperty("language", out var lang) ? lang.GetString() ?? "" : "";
                    foreach (var property in entry.EnumerateObject())
                    {
                        if (property.NameEquals("language") || property.NameEquals("instrumentNumber")
                            || property.NameEquals("schedules") || property.NameEquals("extractionOverrides")) continue;
                        if (property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
                            continue;
                        values[$"{property.Name}|{number}|{language}"] = property.Value.ValueKind == JsonValueKind.String
                            ? property.Value.GetString() ?? ""
                            : property.Value.ToString();
                    }
                }
            }
        }
        foreach (var pair in request.Metadata) values[pair.Key] = pair.Value;
        return values;
    }

    private static List<SubsidiaryVariantRules> LoadProfiles(ExtractionRequest request)
    {
        var profiles = new List<SubsidiaryVariantRules>();
        if (!string.IsNullOrWhiteSpace(request.MetadataPath) && File.Exists(request.MetadataPath))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(request.MetadataPath));
            var root = document.RootElement;
            var entries = root.TryGetProperty("documents", out var documents) && documents.ValueKind == JsonValueKind.Array
                ? documents
                : root.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array
                    ? variants
                    : default;
            if (entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    var profile = new SubsidiaryVariantRules
                    {
                        InstrumentNumber = entry.TryGetProperty("instrumentNumber", out var number) ? number.GetString() ?? "" : "",
                        Language = entry.TryGetProperty("language", out var language) ? language.GetString() ?? "" : "",
                        DocumentId = entry.TryGetProperty("documentId", out var id) ? id.GetString() ?? "" : "",
                        RootElement = entry.TryGetProperty("rootElement", out var rootElement) ? rootElement.GetString() ?? "" : "",
                    };
                    var overrides = entry.TryGetProperty("extractionOverrides", out var configuredOverrides)
                        ? configuredOverrides
                        : entry;
                    ApplyProfileOverrides(profile, overrides);
                    profiles.Add(profile);
                }
            }
        }

        if (request.Metadata.TryGetValue("instrumentNumber", out var requestedNumber)
            && !string.IsNullOrWhiteSpace(requestedNumber))
        {
            profiles.Add(new SubsidiaryVariantRules
            {
                InstrumentNumber = requestedNumber,
                Language = request.Metadata.GetValueOrDefault("language", "ENGLISH"),
                DocumentId = request.Metadata.GetValueOrDefault("documentId", ""),
                RootElement = request.Metadata.GetValueOrDefault("rootElement", ""),
            });
        }
        return profiles;
    }

    private static void ApplyProfileOverrides(SubsidiaryVariantRules profile, JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object) return;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var parsed = JsonSerializer.Deserialize<SubsidiaryVariantRules>(source.GetRawText(), options);
        if (parsed is null) return;
        profile.GazetteDateFallback = parsed.GazetteDateFallback;
        profile.ExcludedSectionNumbers = parsed.ExcludedSectionNumbers;
        profile.DefinitionExcludePatterns = parsed.DefinitionExcludePatterns;
        profile.SuppressedParagraphStartPatterns = parsed.SuppressedParagraphStartPatterns;
        profile.AdditionalParagraphMarkupBySection = parsed.AdditionalParagraphMarkupBySection;
        profile.PartTitleOverrides = parsed.PartTitleOverrides;
        profile.PlainPartTitleNumbers = parsed.PlainPartTitleNumbers;
        profile.UnquotedSubClauseStartPatterns = parsed.UnquotedSubClauseStartPatterns;
        profile.PreserveSpaceBeforeEmDash = parsed.PreserveSpaceBeforeEmDash;
        profile.AdditionalSectionMarkup = parsed.AdditionalSectionMarkup;
        profile.ListOfAmendments = parsed.ListOfAmendments;
        profile.Schedules = parsed.Schedules;
    }

    private static Dictionary<string, string> ResolveVariantMetadata(
        IReadOnlyDictionary<string, string> metadata,
        string number,
        DetectedLanguage language)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in metadata.Where(pair => !pair.Key.Contains('|', StringComparison.Ordinal)))
            result[pair.Key] = pair.Value;

        foreach (var pair in metadata)
        {
            var parts = pair.Key.Split('|');
            if (parts.Length == 3
                && NumberMatches(parts[1], number)
                && string.Equals(parts[2], language.ToXmlValue(), StringComparison.OrdinalIgnoreCase))
                result[parts[0]] = pair.Value;
            else if (parts.Length == 2
                     && NumberMatches(parts[0], number)
                     && string.Equals(parts[1], language.ToXmlValue(), StringComparison.OrdinalIgnoreCase))
                result["documentId"] = pair.Value;
        }
        return result;
    }

    private static void Report(IProgress<ExtractionProgress>? progress, int percentage, int step, string status,
        string detail, System.Diagnostics.Stopwatch timer)
    {
        progress?.Report(new ExtractionProgress(percentage, step,
            ExtractionProgress.DefaultSteps[Math.Min(step, ExtractionProgress.DefaultSteps.Length - 1)],
            status, detail, Math.Round(timer.Elapsed.TotalSeconds, 2)));
    }

}
