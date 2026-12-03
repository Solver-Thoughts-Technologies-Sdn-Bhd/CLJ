namespace XMLAutoTagger.Infrastructure.Services.Legislation.Models;

/// <summary>Tunable heuristics. Geometry is relative to page size.</summary>
public sealed class ConversionOptions
{
    public double MarginZone { get; set; } = 0.085;
    public double TocWrapRatio { get; set; } = 0.82;
    public double ParagraphGapFactor { get; set; } = 0.8;
    public bool StripOrphanHeadings { get; set; } = true;
    public bool IncludeFormNotes { get; set; } = false;
    //Must be read from the uploaded act file
    public string ActNumberText { get; set; } = "Act 828";
    public string ActShortName { get; set; } = "National Land Code";
    public double? NotesColumnSplitX { get; set; }

    // ---- broken-word repair ("P ART" -> "PART", "Schedu le" -> "Schedule")
    public bool EnableWordRepair { get; set; } = true;
    /// <summary>Folder with *.dic/*.aff (Hunspell) and *.txt (one word per line) lexicons, relative to the app folder.</summary>
    public string LexiconFolder { get; set; } = "Lexicon";
    /// <summary>Fragments further apart than this (x line height) are never merged.</summary>
    public double MergeMaxGapFactor { get; set; } = 0.35;
    /// <summary>When every fragment is already a valid word ("in" "to"), merge only if the gap is this tight.</summary>
    public double MergeTinyGapFactor { get; set; } = 0.12;
}
