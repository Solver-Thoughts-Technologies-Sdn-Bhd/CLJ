using LegalXml.Contracts;
using LegalXml.Infrastructure.Configuration;
using LegalXml.Infrastructure.Language;
using LegalXml.Infrastructure.Text;
using LegalXml.Parsers.StateSubsidiary;

namespace LegalXml.Tests;

public sealed class StateSubsidiaryGeneralizationTests
{
    private static readonly string AssetRoot = AppContext.BaseDirectory;

    [Theory]
    [InlineData("JOHOR", "Notice", "2024", "J. P.U. 3/2024", "NOT", "ENGLISH")]
    [InlineData("MELAKA", "Notis", "2023", "Mel. P.U. 2/2023", "NOT", "MALAYSIAN")]
    [InlineData("SABAH", "Peraturan", "2025", "Sab. P.U. 4/2025", "REG", "MALAYSIAN")]
    [InlineData("PAHANG", "By-laws", "2026", "Phg. P.U. 8/2026", "BYL", "ENGLISH")]
    public void StateSubsidiary_DerivesStateTypeYearAndLanguageFromPdfText(
        string state,
        string documentType,
        string year,
        string instrumentNumber,
        string expectedTypeCode,
        string expectedLanguage)
    {
        var pages = CreateDocumentPages(state, documentType, year, instrumentNumber, expectedLanguage);
        var result = CreateParser().ExtractFromPages(pages, Request());

        Assert.True(result.HasOutput, result.ErrorMessage);
        Assert.Equal(ExtractionStatus.Completed, result.Status);
        var document = Assert.Single(result.Documents);
        Assert.Equal(expectedLanguage == "MALAYSIAN" ? DetectedLanguage.Malaysian : DetectedLanguage.English,
            document.Language);
        Assert.Equal(instrumentNumber, document.InstrumentNumber);
        Assert.Contains($"<STATEAPPLIED>{state}</STATEAPPLIED>", document.Xml, StringComparison.Ordinal);
        Assert.Contains($"<TYPE>{expectedTypeCode}</TYPE>", document.Xml, StringComparison.Ordinal);
        Assert.Contains($"<GAZETTEDATE>", document.Xml, StringComparison.Ordinal);
        Assert.Contains($"<SNO>1.</SNO>", document.Xml, StringComparison.Ordinal);
        Assert.Contains($"<SNO>1.1.</SNO>", document.Xml, StringComparison.Ordinal);
        Assert.Contains($"<SNO>2.</SNO>", document.Xml, StringComparison.Ordinal);
        Assert.StartsWith("MY_", document.DocumentId, StringComparison.Ordinal);
        Assert.Contains(year, document.DocumentId, StringComparison.Ordinal);
        Assert.Contains("METADATA_FALLBACK_APPLIED", result.Diagnostics.Select(diagnostic => diagnostic.Code));
    }

    [Fact]
    public void MissingIntakeMetadata_UsesDeterministicContentIdAndCompletesWithInfoDiagnostic()
    {
        var pages = CreateDocumentPages("JOHOR", "Notice", "2024", "J. P.U. 3/2024", "ENGLISH");
        var parser = CreateParser();

        var first = parser.ExtractFromPages(pages, Request());
        var second = parser.ExtractFromPages(pages, Request());

        Assert.Equal(ExtractionStatus.Completed, first.Status);
        var document = Assert.Single(first.Documents);
        Assert.Equal(document.DocumentId, Assert.Single(second.Documents).DocumentId);
        Assert.StartsWith("MY_JH_EN_NOT_2024_", document.DocumentId, StringComparison.Ordinal);
        Assert.Contains($"<{document.DocumentId}>", document.Xml, StringComparison.Ordinal);

        var diagnostic = Assert.Single(first.Diagnostics, item => item.Code == "METADATA_FALLBACK_APPLIED");
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal("documentId", diagnostic.Context);
    }

    [Fact]
    public async Task CheckedInPdfWithoutSidecarMetadata_StillExtractsAllVariantsAndReportsFallback()
    {
        var rules = RulesLoader.Load<StateSubsidiaryRules>(Asset("config/state-subsidiary.rules.json"));
        var detector = new AutoLanguageDetector(Asset("config/language-markers.json"));
        var parser = new StateSubsidiaryParser(rules, detector, new PdfPigLayoutReader(60));
        var result = await parser.ExtractAsync(new ExtractionRequest
        {
            PdfPath = Asset("samples/pdf/Kn. P.U. 9 - 10 of 2026.pdf"),
            TaxonomyCode = "STATE.4",
            LanguageMode = LanguageMode.Auto,
        });

        Assert.True(result.HasOutput, result.ErrorMessage);
        Assert.NotEqual(ExtractionStatus.Failed, result.Status);
        Assert.Equal(4, result.Documents.Count);
        Assert.Equal(4, result.Diagnostics.Count(item => item.Code == "METADATA_FALLBACK_APPLIED"));
        Assert.All(result.Diagnostics.Where(item => item.Code == "METADATA_FALLBACK_APPLIED"), item =>
            Assert.Equal(DiagnosticSeverity.Info, item.Severity));
        Assert.All(result.Documents, document => Assert.StartsWith("MY_KN_", document.DocumentId, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ENGLISH", "FIRST SCHEDULE")]
    [InlineData("MALAYSIAN", "JADUAL PERTAMA")]
    public void ScheduleDetection_RecognizesBothLanguagesAndPreservesSourcePageRange(
        string languageName,
        string heading)
    {
        var rules = RulesLoader.Load<StateSubsidiaryRules>(Asset("config/state-subsidiary.rules.json"));
        var extractor = new ScheduleTableExtractor(rules.ScheduleDetection);
        var language = languageName == "MALAYSIAN" ? DetectedLanguage.Malaysian : DetectedLanguage.English;
        var headingLine = TextLine(heading, 740, bold: true, x: 220);
        var pages = new[]
        {
            Page(1, [headingLine]),
            Page(2,
            [
                TableRow("Type", "Fee", 710),
                TableRow("Domestic", "RM10", 690),
                TableRow("Commercial", "RM20", 670),
            ]),
        };

        var schedule = Assert.Single(extractor.Extract(pages, language));
        Assert.Equal(1, schedule.Number);
        Assert.Equal(1, schedule.StartPage);
        Assert.Equal(2, schedule.EndPage);
        var table = Assert.Single(schedule.Tables);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal(new[] { "Type", "Fee" }, table.Rows[0]);
    }

    private static StateSubsidiaryParser CreateParser()
    {
        var rules = RulesLoader.Load<StateSubsidiaryRules>(Asset("config/state-subsidiary.rules.json"));
        var detector = new AutoLanguageDetector(Asset("config/language-markers.json"));
        return new StateSubsidiaryParser(rules, detector, new EmptyLayoutReader());
    }

    private static ExtractionRequest Request() => new()
    {
        PdfPath = "in-memory.pdf",
        TaxonomyCode = "STATE.4",
        LanguageMode = LanguageMode.Auto,
    };

    private static IReadOnlyList<PdfPageModel> CreateDocumentPages(
        string state,
        string documentType,
        string year,
        string instrumentNumber,
        string languageName)
    {
        var isMalaysian = languageName == "MALAYSIAN";
        var title = documentType switch
        {
            "Peraturan" => $"Peraturan kebersihan awam {year}",
            "Notis" => $"Notis mengenai kebersihan awam {year}",
            "By-laws" => $"By-laws for public cleanliness {year}",
            _ => $"Notice of public cleanliness {year}",
        };
        var coverLines = new List<PdfLine>
        {
            TextLine(instrumentNumber, 700, bold: true),
            TextLine(title, 620),
            TextLine(isMalaysian ? $"NEGERI {state}" : $"STATE OF {state}", 570),
            TextLine(isMalaysian ? $"3 Mac {year}" : $"Gazetted on 3 January {year}", 520),
        };
        var bodyLines = isMalaysian
            ? new List<PdfLine>
            {
                TextLine("Pada menjalankan kuasa yang diberi oleh Undang-Undang Kecil ini", 620),
                TextLine("Seksyen 1. Peruntukan am", 590),
                TextLine("(1) Peruntukan pertama hendaklah dipatuhi.", 560),
                TextLine("(a) perkara pertama;", 530),
                TextLine("Subseksyen 1.1. Pemakaian", 500),
                TextLine("2. Peruntukan lanjut", 470),
            }
            : new List<PdfLine>
            {
                TextLine("In exercise of the powers conferred by the Act", 620),
                TextLine("Section 1. General provisions", 590),
                TextLine("(1) The first provision shall apply.", 560),
                TextLine("(a) the first matter;", 530),
                TextLine("Subsection 1.1. Application", 500),
                TextLine("2. Further provisions", 470),
            };
        return [Page(1, coverLines), Page(2, bodyLines)];
    }

    private static PdfPageModel Page(int number, IReadOnlyList<PdfLine> lines) => new()
    {
        Number = number,
        Width = 612,
        Height = 792,
        Lines = lines,
        VectorLines = [],
    };

    private static PdfLine TextLine(string text, double baseline, bool bold = false, double x = 80)
    {
        var width = Math.Max(1, text.Length) * 6d;
        var word = new PdfWord(text, x, baseline, x + width, baseline - 10, 12,
            bold ? "Test-Bold" : "Test-Regular", bold, false);
        return new PdfLine { Baseline = baseline, Words = [word] };
    }

    private static PdfLine TableRow(string left, string right, double baseline)
    {
        var leftWord = new PdfWord(left, 80, baseline, 80 + left.Length * 6d, baseline - 10,
            12, "Test-Regular", false, false);
        var rightWord = new PdfWord(right, 300, baseline, 300 + right.Length * 6d, baseline - 10,
            12, "Test-Regular", false, false);
        return new PdfLine { Baseline = baseline, Words = [leftWord, rightWord] };
    }

    private static string Asset(string relativePath) => Path.Combine(AssetRoot, relativePath);

    private sealed class EmptyLayoutReader : IPdfLayoutReader
    {
        public IReadOnlyList<PdfPageModel> Read(string pdfPath) =>
            throw new NotSupportedException("ExtractFromPages does not read a PDF file.");
    }
}
