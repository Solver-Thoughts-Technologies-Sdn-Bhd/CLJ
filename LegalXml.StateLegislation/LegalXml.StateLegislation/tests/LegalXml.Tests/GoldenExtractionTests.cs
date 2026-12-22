using System.Text.Json;
using LegalXml.Contracts;
using LegalXml.Infrastructure.Configuration;
using LegalXml.Infrastructure.Language;
using LegalXml.Infrastructure.Text;
using LegalXml.Parsers.StateEnactment;
using LegalXml.Parsers.StateEnactmentAmendment;
using LegalXml.Parsers.StateSubsidiary;

namespace LegalXml.Tests;

public sealed class GoldenExtractionTests
{
    private static readonly string AssetRoot = AppContext.BaseDirectory;

    [Fact]
    public async Task StateSubsidiary_Pu9AndPu10_EnglishAndMalay_MatchGoldensByteForByte()
    {
        var result = await RunAsync(
            "samples/pdf/Kn. P.U. 9 - 10 of 2026.pdf",
            "config/state-subsidiary.rules.json",
            "samples/metadata/Kn. P.U. 9 - 10 of 2026.meta.json",
            "STATE.4");

        Assert.Equal(ExtractionStatus.Completed, result.Status);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(4, result.Documents.Count);
        AssertAllGoldensMatch(result);
    }

    [Fact]
    public async Task StateEnactment_Soa_EnglishAndMalay_MatchGoldensByteForByte()
    {
        var result = await RunAsync(
            "samples/pdf/Sel. Enactment 23.pdf",
            "config/state-enactment.rules.json",
            "samples/metadata/Sel. Enactment 23.meta.json",
            "STATE.1");

        Assert.Equal(ExtractionStatus.Completed, result.Status);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Documents.Count);
        AssertAllGoldensMatch(result);
    }

    [Fact]
    public async Task StateEnactmentAmendment_A88_EnglishAndMalay_MatchGoldensByteForByte()
    {
        var result = await RunAsync(
            "samples/pdf/Enactment A87 - A88.pdf",
            "config/state-enactment-amendment.rules.json",
            "samples/metadata/Enactment A87 - A88.meta.json",
            "STATE.2");

        Assert.Equal(ExtractionStatus.Completed, result.Status);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Documents.Count);
        AssertAllGoldensMatch(result);
    }

    [Fact]
    public void EveryCheckedInRulesFile_Deserializes()
    {
        var detector = new AutoLanguageDetector(Asset("config/language-markers.json"));
        Assert.NotNull(detector);
        Assert.NotNull(RulesLoader.Load<StateEnactmentRules>(Asset("config/state-enactment.rules.json")));
        Assert.NotNull(RulesLoader.Load<StateEnactmentAmendmentRules>(Asset("config/state-enactment-amendment.rules.json")));
        Assert.NotNull(RulesLoader.Load<StateSubsidiaryRules>(Asset("config/state-subsidiary.rules.json")));
    }

    private static async Task<ExtractionResult> RunAsync(
        string pdfRelativePath,
        string rulesRelativePath,
        string metadataRelativePath,
        string taxonomyCode)
    {
        var rulesPath = Asset(rulesRelativePath);
        using var rulesDocument = JsonDocument.Parse(await File.ReadAllTextAsync(rulesPath));
        var parserId = rulesDocument.RootElement.GetProperty("parser").GetString();
        var detector = new AutoLanguageDetector(Asset("config/language-markers.json"));
        var layoutReader = new PdfPigLayoutReader(parserId == "StateSubsidiaryParser" ? 60 : 200);
        IDocumentParser parser = parserId switch
        {
            "StateSubsidiaryParser" => new StateSubsidiaryParser(
                RulesLoader.Load<StateSubsidiaryRules>(rulesPath), detector, layoutReader),
            "StateEnactmentAmendmentParser" => new StateEnactmentAmendmentParser(
                RulesLoader.Load<StateEnactmentAmendmentRules>(rulesPath), detector, layoutReader),
            _ => new StateEnactmentParser(
                RulesLoader.Load<StateEnactmentRules>(rulesPath), detector, layoutReader),
        };

        return await parser.ExtractAsync(new ExtractionRequest
        {
            PdfPath = Asset(pdfRelativePath),
            TaxonomyCode = taxonomyCode,
            LanguageMode = LanguageMode.Auto,
            MetadataPath = Asset(metadataRelativePath),
        });
    }

    private static void AssertAllGoldensMatch(ExtractionResult result)
    {
        var actualIds = result.Documents.Select(document => document.DocumentId).OrderBy(id => id).ToArray();
        var expectedIds = Directory.GetFiles(Asset("samples/golden"), "*.xml")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(id => id is not null && actualIds.Contains(id, StringComparer.Ordinal))
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(expectedIds, actualIds);

        foreach (var document in result.Documents)
        {
            var expectedPath = Asset(Path.Combine("samples", "golden", document.DocumentId + ".xml"));
            Assert.True(File.Exists(expectedPath), $"Golden file not found: {expectedPath}");
            var expected = File.ReadAllText(expectedPath);
            Assert.True(expected == document.Xml,
                $"{document.DocumentId} differs from its golden output. Compare {expectedPath} with the extracted XML.");
        }
    }

    private static string Asset(string relativePath) => Path.Combine(AssetRoot, relativePath);
}
