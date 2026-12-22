namespace LegalXml.Contracts;

/// <summary>Language of a legal document as written into the XML LANGUAGE element.</summary>
public enum DetectedLanguage
{
    English,
    Malaysian,
}

public static class DetectedLanguageExtensions
{
    /// <summary>XML vocabulary: ENGLISH / MALAYSIAN.</summary>
    public static string ToXmlValue(this DetectedLanguage language) =>
        language == DetectedLanguage.English ? "ENGLISH" : "MALAYSIAN";

    /// <summary>Config key vocabulary: en / bm.</summary>
    public static string ToConfigKey(this DetectedLanguage language) =>
        language == DetectedLanguage.English ? "en" : "bm";
}

/// <summary>
/// Auto language detection (English / Bahasa Malaysia) with manual override support.
/// Implementations analyse the document text; callers pass
/// <see cref="LanguageMode.English"/>/<see cref="LanguageMode.Malaysian"/> to override.
/// </summary>
public interface ILanguageDetector
{
    /// <summary>Detects the language from the given document text (first pages are enough).</summary>
    DetectedLanguage Detect(string textSample);

    /// <summary>Resolves the effective language honouring a possible manual override.</summary>
    DetectedLanguage Resolve(LanguageMode mode, string textSample);
}
