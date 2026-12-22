using System.Text.Json;
using LegalXml.Contracts;

namespace LegalXml.Infrastructure.Configuration;

/// <summary>Generic JSON rules-file loading shared by all parsers.</summary>
public static class RulesLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Loads and deserialises a parser rules file, surfacing failures as <see cref="RulesConfigurationException"/>.</summary>
    public static T Load<T>(string path) where T : class
    {
        if (!File.Exists(path))
        {
            throw new RulesConfigurationException($"Rules file not found: {path}");
        }
        try
        {
            var rules = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            return rules ?? throw new RulesConfigurationException($"Rules file is empty: {path}");
        }
        catch (DocumentExtractionException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new RulesConfigurationException($"Invalid rules file '{path}': {ex.Message}", ex);
        }
    }
}
