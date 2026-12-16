using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace XMLAutoTagger.Application.Features.LegalPdf.DTOs
{
    public static class LegalDocumentLanguages
    {
        public const string Auto = "AUTO";
        public const string English = "ENGLISH";
        public const string BahasaMalaysia = "MALAYSIAN";

        public static bool IsSupported(string value) => value is English or BahasaMalaysia;
    }

    public class CourtOptionDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Aliases { get; set; }
    }

    public class LegalPartyDto
    {
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string CompanyNumber { get; set; } = string.Empty;
        public string RegistrationLabel { get; set; } = "Company No.";
        public string Details { get; set; } = string.Empty;
    }

    public class LegalStructureDto
    {
        public string Type { get; set; } = string.Empty;
        public string Number { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Page { get; set; }
    }

    public class LegalLanguageDetectionDto
    {
        public string PrimaryLanguage { get; set; } = "en";
        public string CoverLanguage { get; set; } = "en";
        public double Confidence { get; set; }
        public bool IsMixed { get; set; }
        public bool IsFallback { get; set; }
        public string? CoverMethod { get; set; }
        public bool CoverFallback { get; set; }
    }

    public class LegalClassificationDto
    {
        public string? CourtId { get; set; }
        public string? TrialType { get; set; }
        public string? PublicationType { get; set; }
        public string Evidence { get; set; } = string.Empty;
        public string? DetectedCourtId { get; set; }
        public string Source { get; set; } = string.Empty;
        public bool NeedsReview { get; set; }
    }

    public class LegalMetadataDto
    {
        public string DocumentId { get; set; } = string.Empty;
        public string CaseNumber { get; set; } = string.Empty;
        public string? CaseNumberDisplay { get; set; }
        public string CaseNumberLabel { get; set; } = "SUIT NO.:";
        public string Title { get; set; } = string.Empty;
        public string Court { get; set; } = string.Empty;
        public string Country { get; set; } = "MALAYSIA";
        public string Judge { get; set; } = string.Empty;
        public string JudgmentDate { get; set; } = string.Empty;
        public string Counsel { get; set; } = string.Empty;
        public string Language { get; set; } = LegalDocumentLanguages.English;
        public string HeaderLanguage { get; set; } = "en";
        public string CounselLanguage { get; set; } = LegalDocumentLanguages.English;
        public bool LanguageOverridden { get; set; }
        public string? ActNumber { get; set; }
        public int ExtractedTableCount { get; set; }
        public LegalClassificationDto? Classification { get; set; }
        public LegalLanguageDetectionDto? Detection { get; set; }
        public List<LegalPartyDto> Parties { get; set; } = new();
        public List<LegalStructureDto> Structures { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    public class LegalConversionResponseDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string Xml { get; set; } = string.Empty;
        public string TablesXml { get; set; } = string.Empty;
        public string PageTablesXml { get; set; } = string.Empty;
        public int PageCount { get; set; }
        public bool NeedsReview { get; set; }
        public bool IsConfirmed { get; set; }
        public double ElapsedMilliseconds { get; set; }
        public string ReviewToken { get; set; } = string.Empty;
        public Guid? SavedJudgmentId { get; set; }
        public LegalMetadataDto Metadata { get; set; } = new();
    }

    public class LegalConversionWithStateDto
    {
        public LegalConversionResponseDto Response { get; set; } = new();
        public string SerializedState { get; set; } = string.Empty;
    }

    public class ConfirmLegalClassificationRequest
    {
        [Required]
        public string ReviewToken { get; set; } = string.Empty;

        [Required(ErrorMessage = "Select the court before generating the final XML.")]
        public string CourtId { get; set; } = string.Empty;

        [Required(ErrorMessage = "Select Civil or Criminal.")]
        [RegularExpression("^(CIVIL|CRIMINAL)$", ErrorMessage = "TrialType must be CIVIL or CRIMINAL.")]
        public string TrialType { get; set; } = string.Empty;

        [Required(ErrorMessage = "Select Report or Unreported.")]
        [RegularExpression("^(REPORT|UNREPORTED)$", ErrorMessage = "PublicationType must be REPORT or UNREPORTED.")]
        public string PublicationType { get; set; } = string.Empty;
    }
}
