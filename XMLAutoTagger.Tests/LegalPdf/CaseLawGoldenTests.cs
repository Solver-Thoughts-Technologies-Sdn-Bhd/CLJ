using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.LegalPdf
{
    [Collection(ParserTestCollection.Name)]
    public class CaseLawGoldenTests
    {
        private readonly ParserTestFixture _fx;

        public CaseLawGoldenTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData("CLJU_2026_578 (image sample).pdf", "CLJU_2026_578")]
        [InlineData("CLJU_2026_592 (BM sample).pdf", "CLJU_2026_592")]
        [InlineData("ILRU_2026_0001.pdf", "ILRU_2026_0001")]
        [InlineData("SMCU_2026_125.pdf", "SMCU_2026_125")]
        [InlineData("SMCU_2026_125-original-bm.pdf", "SMCU_2026_125_BM")]
        public void CaseLawSample_ConvertsToWellFormedXmlWithMetadata(string sampleFile, string docId)
        {
            var pdfPath = _fx.ResolveRepoPath("LegalPdfConverter", "LegalPdfConverter-V1", "LegalPdfMvc", "Samples", sampleFile);
            var pdfBytes = File.ReadAllBytes(pdfPath);

            var result = _fx.LegalPdf.Convert(pdfBytes, docId);

            Assert.NotNull(result);
            Assert.NotNull(result.Response);
            Assert.True(result.Response.Success, $"{sampleFile}: {result.Response.Message}");
            GoldenXmlAssert.ParseWellFormed(result.Response.Xml, sampleFile);
            Assert.NotNull(result.Response.Metadata?.Classification);
            Assert.False(string.IsNullOrWhiteSpace(result.Response.Metadata!.Classification!.PublicationType), $"{sampleFile}: PublicationType should not be empty.");
            Assert.False(string.IsNullOrWhiteSpace(result.Response.Metadata.Title), $"{sampleFile}: Title should not be empty.");
        }
    }
}
