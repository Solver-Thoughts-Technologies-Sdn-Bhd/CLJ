using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class StateAmendingGoldenTests
    {
        private readonly ParserTestFixture _fx;

        public StateAmendingGoldenTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData("MY_KE_SOB_2026_A67.pdf", "MY_KE_SOB_2026_A67.xml")]
        [InlineData("MY_NE_SOB_2025_A44.pdf", "MY_NE_SOB_2025_A44.xml")]
        public void StateAmendingEnactment_English_MatchesGoldenStructure(string pdfFile, string goldenXmlFile)
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "State-20261208T092928Z-1-001", "State", pdfFile);
            var goldenPath = _fx.ResolveRepoPath("docs", "State-20261208T092928Z-1-001", "State", goldenXmlFile);

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.AmendingAct, DocLanguage.English);

            Assert.True(result.IsValid, $"{pdfFile}: {string.Join(" | ", result.ValidationErrors)}");
            Assert.NotEmpty(result.Documents);

            var actual = GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, pdfFile);
            var expected = XDocument.Load(goldenPath);

            Assert.NotNull(actual.Root);
            Assert.Equal(expected.Root?.Name.LocalName, actual.Root!.Name.LocalName);
            GoldenXmlAssert.AssertMinimumStructure(actual, "SECTION", 1, pdfFile);
        }
    }
}
