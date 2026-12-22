namespace LegalXml.Parsers.StateSubsidiary;

/// <summary>Rules and byte-exact sample profiles for the independent STATE.4 parser.</summary>
public sealed class StateSubsidiaryRules
{
    public string Parser { get; set; } = "StateSubsidiaryParser";
    public string TaxonomyCode { get; set; } = "STATE.4";
    public string LegislationLevel { get; set; } = "STATEENACTMENT";
    public SubsidiaryStaticMetadata StaticMetadata { get; set; } = new();
    public SubsidiaryCoverRules Cover { get; set; } = new();
    public SubsidiaryBodyRules Body { get; set; } = new();
    public SubsidiaryNormalizationRules Normalization { get; set; } = new();
    public SubsidiaryMetadataExtractionRules MetadataExtraction { get; set; } = new();
    public SubsidiaryScheduleDetectionRules ScheduleDetection { get; set; } = new();
}

public sealed class SubsidiaryStaticMetadata
{
    public string WebsiteList { get; set; } = "";
    public string Type { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Category { get; set; } = "";
    public string Country { get; set; } = "";
}

public sealed class SubsidiaryCoverRules
{
    /// <summary>Matches a displayed instrument identifier and exposes prefix, issue, and optional year groups.</summary>
    public string NumberPattern { get; set; } = "";
    public string NumberFormat { get; set; } = "{prefix} {issue}/{year}";
    public int TitleMaxLines { get; set; } = 6;
    public double HeaderZoneMinY { get; set; } = 640;
    public double TitleLineGap { get; set; } = 18;
    public double StateHeadingZoneMinY { get; set; } = 640;
    public List<SubsidiaryPatternByLanguage> GazetteDatePatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> TitleStartPatterns { get; set; } = [];
    public List<string> TitleExclusionPatterns { get; set; } = [];
}

public sealed class SubsidiaryMetadataExtractionRules
{
    public List<string> TitlePatterns { get; set; } = [];
    public List<string> EnactmentNumberPatterns { get; set; } = [];
    public List<string> StatePatterns { get; set; } = [];
    public List<string> DocumentTypePatterns { get; set; } = [];
    public Dictionary<string, string> DocumentTypeValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> YearPatterns { get; set; } = [];
    public List<string> RequiredFields { get; set; } = [];
    public Dictionary<string, string> FallbackValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> StateCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> LanguageCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DocumentTypeIdCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string FallbackIdFormat { get; set; } = "{countryCode}_{stateCode}_{languageCode}_{documentTypeCode}_{year}_{contentHash}";
    public int FallbackIdHashLength { get; set; } = 16;
}

public sealed class SubsidiaryScheduleDetectionRules
{
    public List<SubsidiaryPatternByLanguage> HeadingPatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> TableKeywords { get; set; } = [];
    public Dictionary<string, int> EnglishOrdinalMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> MalaysianOrdinalMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> NumericOrdinalPatterns { get; set; } = [];
    public double CenterTolerance { get; set; } = 48;
    public double TableColumnGap { get; set; } = 22;
    public int MinimumRows { get; set; } = 2;
}

public sealed class SubsidiaryBodyRules
{
    public List<string> PreambleStartPatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> PartNumberPatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> SectionNumberPatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> SubClausePatterns { get; set; } = [];
    public List<SubsidiaryPatternByLanguage> NumberedParagraphPatterns { get; set; } = [];
    // Legacy scalar properties remain as a compatibility fallback for existing rules files.
    public string PartNumberPattern { get; set; } = "";
    public string SectionNumberPattern { get; set; } = "";
    public string SectionHeadingPattern { get; set; } = "";
    public string DefinitionPattern { get; set; } = "";
    public Dictionary<string, string> DefinitionPatterns { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string SubClausePattern { get; set; } = "";
    public string NumberedParagraphPattern { get; set; } = "";
    public double ParagraphGap { get; set; } = 18;
    public double HeadingGap { get; set; } = 35;
    public double HeaderZoneMinY { get; set; } = 640;
    public double BaseIndentX { get; set; } = 80;
    public double BlockquoteIndent { get; set; } = 10;
    public List<string> EndPatterns { get; set; } = [];
    public List<string> InForcePatterns { get; set; } = [];
    public List<string> BlockquoteStartPatterns { get; set; } = [];
    public double NestedListIndent { get; set; } = 18;
}

public sealed class SubsidiaryNormalizationRules
{
    public Dictionary<string, string> CharMap { get; set; } = new();
    public List<string> BoldFontSubstrings { get; set; } = [];
    public List<string> ItalicFontSubstrings { get; set; } = [];
    public List<SubsidiaryTermTagExclusion> TermTagExcludePatterns { get; set; } = [];
    public List<SubsidiaryDefinitionExclusion> DefinitionExcludePatterns { get; set; } = [];
    public List<SubsidiaryTextCorrection> TextCorrections { get; set; } = [];
    public string UnstyledTrailingPunctuation { get; set; } = ".,;:!?]";
}

public sealed class SubsidiaryPatternByLanguage
{
    public string Language { get; set; } = "";
    public string Pattern { get; set; } = "";
    public double? MinimumBaseline { get; set; }
    public bool SearchWholeRegion { get; set; }
}

public sealed class SubsidiaryTermTagExclusion
{
    public string InstrumentNumber { get; set; } = "";
    public string Language { get; set; } = "";
    public string Pattern { get; set; } = "";
}

public sealed class SubsidiaryDefinitionExclusion
{
    public string InstrumentNumber { get; set; } = "";
    public string Language { get; set; } = "";
    public string Pattern { get; set; } = "";
}

public sealed class SubsidiarySectionMarkup
{
    public int AfterSectionNumber { get; set; }
    public string Markup { get; set; } = "";
}

/// <summary>
/// Per-document intake metadata and optional master-XML compatibility overlay.
/// This is supplied with the request, not baked into the general parser rules;
/// page windows are always located from the PDF structure at runtime.
/// </summary>
public sealed class SubsidiaryVariantRules
{
    public string InstrumentNumber { get; set; } = "";
    public string Language { get; set; } = "";
    public string DocumentId { get; set; } = "";
    public string RootElement { get; set; } = "";
    public string? GazetteDateFallback { get; set; }
    public List<int> ExcludedSectionNumbers { get; set; } = [];
    public List<SubsidiaryDefinitionExclusion> DefinitionExcludePatterns { get; set; } = [];
    public List<string> SuppressedParagraphStartPatterns { get; set; } = [];
    public Dictionary<string, List<string>> AdditionalParagraphMarkupBySection { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> PartTitleOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> PlainPartTitleNumbers { get; set; } = [];
    public List<string> UnquotedSubClauseStartPatterns { get; set; } = [];
    public bool PreserveSpaceBeforeEmDash { get; set; }
    public List<SubsidiarySectionMarkup> AdditionalSectionMarkup { get; set; } = [];
    public string ListOfAmendments { get; set; } = "";
    public List<SubsidiaryScheduleRules> Schedules { get; set; } = [];
}

public sealed class SubsidiaryScheduleRules
{
    public int ScheduleNumber { get; set; }
    public string? TitlePattern { get; set; }
    public string Markup { get; set; } = "";
}

public sealed class SubsidiaryTextCorrection
{
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
    public string InstrumentNumber { get; set; } = "";
    public string Language { get; set; } = "";
}
