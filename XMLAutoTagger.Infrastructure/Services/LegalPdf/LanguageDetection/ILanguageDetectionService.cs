using UglyToad.PdfPig;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection;

public record LanguageScore(string Language, double Score);
public record TextLanguageResult(string Language, double Confidence, bool IsFallback, int EvidenceWords,
    IReadOnlyList<LanguageScore> Scores);
public record DocumentLanguageResult(string PrimaryLanguage, string CoverLanguage, string OpeningLanguage,
    double Confidence, bool IsMixed, bool IsFallback, IReadOnlyList<int> SampledPages,
    IReadOnlyList<LanguageScore> Scores, double DetectionMilliseconds, bool CoverIsFallback = false,
    double CoverConfidence = 0, string CoverMethod = "statistical");

public interface ILanguageDetectionService
{
    TextLanguageResult DetectText(string text);
    // The optional reader lets conversion reuse sampled PdfPig page text instead of extracting it twice.
    DocumentLanguageResult Detect(PdfDocument pdf, Func<int,string>? readPage = null,
        CancellationToken cancellationToken = default);
}

public sealed class LanguageDetectionOptions
{
    public int MaxCharactersPerPage { get; init; } = 1800;
    public int MaxBodySamples { get; init; } = 4;
    public int MinimumWords { get; init; } = 8;
    public double MinimumConfidence { get; init; } = 0.60;
}
