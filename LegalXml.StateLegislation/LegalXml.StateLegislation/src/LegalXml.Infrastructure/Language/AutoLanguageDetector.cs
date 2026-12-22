using System.Text.Json;
using LegalXml.Contracts;

namespace LegalXml.Infrastructure.Language;

/// <summary>
/// Auto language detection (English / Bahasa Malaysia) with manual override.
/// Marker sets live in JSON configuration so new markers are added as data.
/// </summary>
public sealed class AutoLanguageDetector : ILanguageDetector
{
    private readonly HashSet<string> _malaysianMarkers;
    private readonly HashSet<string> _englishMarkers;
    private readonly int _sampleSize;

    public AutoLanguageDetector(string markersJsonPath)
    {
        if (!File.Exists(markersJsonPath))
        {
            throw new RulesConfigurationException($"Language marker config not found: {markersJsonPath}");
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(markersJsonPath));
        _malaysianMarkers = doc.RootElement.GetProperty("malaysianMarkers")
            .EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _englishMarkers = doc.RootElement.GetProperty("englishMarkers")
            .EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _sampleSize = doc.RootElement.TryGetProperty("sampleSize", out var ss) ? ss.GetInt32() : 4000;
    }

    public DetectedLanguage Detect(string textSample)
    {
        var sample = textSample.Length > _sampleSize ? textSample[.._sampleSize] : textSample;
        var bm = _malaysianMarkers.Count(m => sample.Contains(m, StringComparison.OrdinalIgnoreCase));
        var en = _englishMarkers.Count(m => sample.Contains(m, StringComparison.OrdinalIgnoreCase));
        if (bm == 0 && en == 0)
        {
            throw new LanguageDetectionException(
                "Unable to determine document language: no English or Bahasa Malaysia markers matched.");
        }
        return bm >= en ? DetectedLanguage.Malaysian : DetectedLanguage.English;
    }

    public DetectedLanguage Resolve(LanguageMode mode, string textSample) => mode switch
    {
        LanguageMode.English => DetectedLanguage.English,
        LanguageMode.Malaysian => DetectedLanguage.Malaysian,
        _ => Detect(textSample),
    };
}
