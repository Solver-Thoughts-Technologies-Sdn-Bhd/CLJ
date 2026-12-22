namespace LegalXml.Parsers.StateEnactmentAmendment;

/// <summary>
/// Configuration-driven rules for <see cref="StateEnactmentParser"/> (STATE.1).
/// Everything here is data loaded from state-enactment.rules.json - no regex or
/// mapping logic is hardcoded in C#.
/// </summary>
public sealed class StateEnactmentAmendmentRules
{
    public string Parser { get; set; } = "";
    public string TaxonomyCode { get; set; } = "STATE.1";
    public string LegislationLevel { get; set; } = "STATEENACTMENT";

    public StaticMetadataRules StaticMetadata { get; set; } = new();
    public CoverRules Cover { get; set; } = new();
    public DateRules Dates { get; set; } = new();
    public BodyRules Body { get; set; } = new();
    public TemplateRules Templates { get; set; } = new();
    public NormalizationRules Normalization { get; set; } = new();
    public LayoutRules Layout { get; set; } = new();
    public MetadataExtractionRules MetadataExtraction { get; set; } = new();
    public ScheduleDetectionRules ScheduleDetection { get; set; } = new();
    public List<TextCorrection> TextCorrections { get; set; } = [];
    public List<string> RequiredSections { get; set; } = [];
}

public sealed class StaticMetadataRules
{
    public string WebsiteList { get; set; } = "";
    public string Category { get; set; } = "";
    public string Country { get; set; } = "";
    public string Type { get; set; } = "";
    public string Subject { get; set; } = "";
}

/// <summary>
/// Configurable structural metadata recognizers. Patterns should capture the value
/// in a named <c>value</c> group (or their first capture group); no state, year,
/// instrument number, or document type is embedded in parser code.
/// </summary>
public sealed class MetadataExtractionRules
{
    public List<string> TitlePatterns { get; set; } = [];
    public List<string> EnactmentNumberPatterns { get; set; } = [];
    public List<string> StatePatterns { get; set; } = [];
    public List<string> DocumentTypePatterns { get; set; } = [];
    public List<string> YearPatterns { get; set; } = [];
    public List<string> RequiredFields { get; set; } = [];
}

/// <summary>Language-aware schedule and table cues, used by the state parsers.</summary>
public sealed class ScheduleDetectionRules
{
    public List<string> EnglishKeywords { get; set; } = [];
    public List<string> MalaysianKeywords { get; set; } = [];
    public List<string> EnglishOrdinalWords { get; set; } = [];
    public List<string> MalaysianOrdinalWords { get; set; } = [];
    public List<string> TableKeywords { get; set; } = [];
    public double CenterTolerance { get; set; } = 45;
    public double TableColumnGap { get; set; } = 22;
}

public sealed class CoverRules
{
    /// <summary>Optional normalized instrument prefixes; kept for human-readable config audits.</summary>
    public List<string> NumberPrefixes { get; set; } = [];

    /// <summary>Regexes (not literal headings) which identify English-language covers.</summary>
    public List<string> EnglishHeadings { get; set; } = [];

    /// <summary>Regexes (not literal headings) which identify Bahasa Malaysia covers.</summary>
    public List<string> MalaysianHeadings { get; set; } = [];

    /// <summary>Configurable number-line regex; named groups may describe type, number, and year.</summary>
    public string NumberPattern { get; set; } = "";

    /// <summary>Y at/below which lines are cover furniture (running headers, folios).</summary>
    public double HeaderZoneMinY { get; set; } = 600;
}

public sealed class DateRules
{
    /// <summary>Regexes applied to info-page lines to capture the gazette date.</summary>
    public List<string> GazetteDatePatterns { get; set; } = [];

    /// <summary>Regexes applied to section 1 body text to capture the in-force date.</summary>
    public List<string> InForcePatterns { get; set; } = [];
}

public sealed class BodyRules
{
    /// <summary>Regex starting the preamble (first body paragraph).</summary>
    public string PreambleStartPattern { get; set; } = "";

    /// <summary>Regex marking the enacted formula paragraph (bold first token emitted).</summary>
    public string EnactedPattern { get; set; } = "";

    /// <summary>Regex for a section heading line (not containing the number).</summary>
    public string SectionHeadingPattern { get; set; } = "";

    /// <summary>Regex for the section number line, capturing number (with dot) and the rest.</summary>
    public string SectionNumberPattern { get; set; } = "";

    /// <summary>Regex for a sub-clause marker line start, capturing the marker e.g. (a).</summary>
    public string SubClausePattern { get; set; } = "";

    /// <summary>Regex for the empty bracket line in the preamble.</summary>
    public string BracketPattern { get; set; } = "";

    /// <summary>Configured end-of-instrument markers; content after the first match is excluded.</summary>
    public List<string> EndPatterns { get; set; } = [];

    /// <summary>Baseline gap (pt) above which two lines form separate paragraphs.</summary>
    public double ParagraphGap { get; set; } = 19;

    /// <summary>Minimum number of section-number occurrences expected (diagnostic otherwise).</summary>
    public int MinSections { get; set; } = 1;
}

public sealed class TemplateRules
{
    /// <summary>Verbatim LISTOFAMENDMENTS block per language (contains CRLF).</summary>
    public string ListOfAmendmentsEn { get; set; } = "";
    public string ListOfAmendmentsBm { get; set; } = "";

    /// <summary>Serialisation quirks: blank line placement before the closing tags.</summary>
    public bool BlankBeforeLegislationClose { get; set; }
    public bool BlankBeforeRootClose { get; set; }
    public bool TrailingNewLine { get; set; }

    /// <summary>Instrument/language-specific overrides for legacy template and whitespace variants.</summary>
    public List<TemplateProfileRules> Profiles { get; set; } = [];
}

public sealed class TemplateProfileRules
{
    /// <summary>Exact NUMBER value as extracted from the cover, e.g. "Enactment 23".</summary>
    public string InstrumentNumber { get; set; } = "";
    /// <summary>Optional language key (ENGLISH or MALAYSIAN); empty matches either.</summary>
    public string Language { get; set; } = "";
    public string? ListOfAmendments { get; set; }
    public bool? BlankBeforeLegislationClose { get; set; }
    public bool? BlankBeforeRootClose { get; set; }
    public bool? TrailingNewLine { get; set; }
}

public sealed class NormalizationRules
{
    /// <summary>Character replacements applied to extracted text (key = char, value = replacement).</summary>
    public Dictionary<string, string> CharMap { get; set; } = new();

    /// <summary>Font-name substrings treated as bold (small-caps bold etc.).</summary>
    public List<string> BoldFontSubstrings { get; set; } = [];

    /// <summary>Font-name substrings treated as italic.</summary>
    public List<string> ItalicFontSubstrings { get; set; } = [];

    /// <summary>Configured regexes for content that is italicized in the PDF but plain in the XML master.</summary>
    public List<string> ItalicSuppressPatterns { get; set; } = [];
}

public sealed class LayoutRules
{
    /// <summary>Lines with baseline at/above this are running headers (body pages).</summary>
    public double HeaderZoneMinY { get; set; } = 600;

    /// <summary>Words further apart than this on a baseline are separate columns (not joined).</summary>
    public double ColumnGap { get; set; } = 40;
}

public sealed class TextCorrection
{
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
    /// <summary>Optional language restriction (e.g. ENGLISH); empty applies to every variant.</summary>
    public string Language { get; set; } = "";
}
