using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class PubGoldenTests
    {
        private readonly ParserTestFixture _fx;

        public PubGoldenTests(ParserTestFixture fx) => _fx = fx;

        [Fact]
        public void Pub_327_2015_English_MatchesGoldenMetadataAndStructure()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "PU(B) 327_2015.pdf");
            var goldenPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "MY_FS_PUB_2015_327.xml");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuB, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.NotEmpty(result.Documents);

            var doc = result.Documents.FirstOrDefault(d => d.FileName.Contains("MY_FS_PUB_2015_327", StringComparison.OrdinalIgnoreCase))
                      ?? result.Documents[0];

            var actual = GoldenXmlAssert.ParseWellFormed(doc.Xml, "PU(B) 327/2015 English");
            var expected = XDocument.Load(goldenPath);

            GoldenXmlAssert.AssertSameRootAndMetadata(expected, actual, "PU(B) 327/2015 English");
        }

        [Fact]
        public void Pub_327_2015_Malay_MatchesGoldenMetadataAndStructure()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "PU(B) 327_2015.pdf");
            var goldenPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "MY_FS_PUB_2015_327_BM.xml");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuB, DocLanguage.Malay);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.NotEmpty(result.Documents);

            var actual = GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, "PU(B) 327/2015 Malay");
            var expected = XDocument.Load(goldenPath);

            Assert.Equal("MALAY", GoldenXmlAssert.NormalizeText(actual.Root?.Element("LEGISLATION")?.Element("LANGUAGE")?.Value));
            Assert.Equal(
                GoldenXmlAssert.NormalizeText(expected.Root?.Element("LEGISLATION")?.Element("NUMBER")?.Value),
                GoldenXmlAssert.NormalizeText(actual.Root?.Element("LEGISLATION")?.Element("NUMBER")?.Value));
        }

        [Fact]
        public void Pub_9_1989_English_ProducesWellFormedXmlMatchingGolden()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "PU(B) 9_1989.pdf");
            var goldenPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "MY_FS_PUB_1989_009.xml");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuB, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.NotEmpty(result.Documents);

            var actual = GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, "PU(B) 9/1989");
            var expected = XDocument.Load(goldenPath);

            Assert.Equal("FEDERALPUB", actual.Root?.Element("LEGISLATION")?.Attribute("LEVEL")?.Value);
            Assert.Equal("ENGLISH", GoldenXmlAssert.NormalizeText(actual.Root?.Element("LEGISLATION")?.Element("LANGUAGE")?.Value));
            Assert.Equal(
                GoldenXmlAssert.NormalizeText(expected.Root?.Element("LEGISLATION")?.Element("COUNTRY")?.Value),
                GoldenXmlAssert.NormalizeText(actual.Root?.Element("LEGISLATION")?.Element("COUNTRY")?.Value));
        }

        [Fact]
        public void Pub_3To5_1989_English_ExtractsMultipleInstruments()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "PU(B) 3-5_1989.pdf");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuB, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            // PU(B) 3-5_1989.pdf is a 2-page excerpt containing EN 3, EN 4, and BM 5
            Assert.True(result.Documents.Count >= 2, $"Expected >= 2 English instruments in PU(B) 3-5_1989.pdf, got {result.Documents.Count}.");

            foreach (var doc in result.Documents)
            {
                GoldenXmlAssert.ParseWellFormed(doc.Xml, doc.FileName);
            }
        }
    }
}
