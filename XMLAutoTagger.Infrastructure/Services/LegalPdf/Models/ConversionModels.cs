using System;
using System.Collections.Generic;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

public static class DocumentLanguages
{
    public const string Auto = "AUTO";
    public const string English = "ENGLISH";
    public const string BahasaMalaysia = "MALAYSIAN";
    public static bool IsSupported(string value) => value is English or BahasaMalaysia;
}

public record Party(string Name, string Role, string CompanyNumber, string RegistrationLabel = "Company No.", string Details = "");
public record SourceEmphasis(string Text, bool Bold, bool Italic, int Paragraph = 0, string Before = "", string After = "");

public class CaseMetadata
{
    public List<SourceEmphasis> SourceEmphasis { get; set; } = [];
    public CourtClassification? Classification { get; set; }
    public string? CaseNumberDisplay { get; set; }
    public List<ExtractedTable> ExtractedTables { get; set; } = [];

    public DocumentLanguageResult? Detection { get; set; }
    public string HeaderLanguage { get; set; } = "en";
    public string CounselLanguage { get; set; } = "ENGLISH";
    public bool LanguageOverridden { get; set; }
    public string? ActNumber { get; set; }
    public IReadOnlyList<LegalStructure> Structures { get; set; } = [];

    public string Language { get; set; } = DocumentLanguages.English;
    public string CaseNumberLabel { get; set; } = "SUIT NO.:";
    public List<Party> LowerCourtParties { get; set; } = [];
    public List<string> LowerCourtHeadings { get; set; } = [];
    public string LowerCourtDecision { get; set; } = "";

    public string DocumentId { get; set; } = "";
    public string CaseNumber { get; set; } = "";
    public string Title { get; set; } = "";
    public string Court { get; set; } = "";
    public string Country { get; set; } = "MALAYSIA";
    public string Judge { get; set; } = "";
    public string JudgmentDate { get; set; } = "";
    public string Counsel { get; set; } = "";
    public List<Party> Parties { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public record ConversionResult(CaseMetadata Metadata, string Xml, int PageCount, string TablesXml = "", ConversionContext? Context = null)
{
    public string PageTablesXml { get; init; } = "";
    public bool NeedsReview => Metadata.Classification?.NeedsReview ?? true;
}

public class ConversionException(string message) : Exception(message);

public record ConversionContext(string Header, string Tail, List<string> BodyPages);
