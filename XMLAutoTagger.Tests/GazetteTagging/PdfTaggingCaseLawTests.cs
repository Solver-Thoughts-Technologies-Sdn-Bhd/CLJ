using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class PdfTaggingCaseLawTests
    {
        private readonly ParserTestFixture _fx;

        public PdfTaggingCaseLawTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData("CLJU_2026_578 (image sample).pdf", DocumentKind.CLJU)]
        [InlineData("ILRU_2026_0001.pdf", DocumentKind.ILRU)]
        [InlineData("SMCU_2026_125.pdf", DocumentKind.SMCU)]
        public void PdfTagging_CaseLaw_ConvertsCljuIlruSmcuToWellFormedXml(string sampleFile, DocumentKind kind)
        {
            var pdfPath = _fx.ResolveRepoPath("LegalPdfConverter", "LegalPdfConverter-V1", "LegalPdfMvc", "Samples", sampleFile);
            using var stream = File.OpenRead(pdfPath);

            var result = _fx.PdfTagging.GenerateTaggedXml(stream, kind, DocLanguage.English);

            Assert.True(result.IsValid, $"{kind} failed: {string.Join(" | ", result.ValidationErrors)}");
            Assert.Single(result.Documents);
            GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, $"{kind} ({sampleFile})");
        }
    }
}
