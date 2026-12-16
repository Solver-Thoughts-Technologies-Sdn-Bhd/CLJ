using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class PuaGoldenTests
    {
        private readonly ParserTestFixture _fx;

        public PuaGoldenTests(ParserTestFixture fx) => _fx = fx;

        [Fact]
        public void Pua_324To330_English_ExtractsWellFormedInstruments()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "Lots of Schedules-20261208T092912Z-1-001", "Lots of Schedules", "PU(A) 324 - 330.pdf");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuA, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.NotEmpty(result.Documents);

            foreach (var doc in result.Documents)
            {
                var xdoc = GoldenXmlAssert.ParseWellFormed(doc.Xml, doc.FileName);
                Assert.Equal("FEDERALPUA", xdoc.Root?.Element("LEGISLATION")?.Attribute("LEVEL")?.Value);
            }
        }

        [Fact]
        [Trait("Category", "Heavy")]
        public void Pua_205_2012_English_ProducesWellFormedXmlWithSections()
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "PU(A)-20261208T092917Z-1-001", "PU(A)", "Act with Forms", "PU(A) 205.pdf");
            var goldenPath = _fx.ResolveRepoPath("docs", "PU(A)-20261208T092917Z-1-001", "PU(A)", "Act with Forms", "MY_FS_PUA_2012_205_6.xml");

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuA, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.NotEmpty(result.Documents);

            var mainDoc = result.Documents.OrderByDescending(d => d.Xml.Length).First();
            var actual = GoldenXmlAssert.ParseWellFormed(mainDoc.Xml, "PU(A) 205/2012 English");
            var expected = XDocument.Load(goldenPath);

            Assert.Equal("FEDERALPUA", actual.Root?.Element("LEGISLATION")?.Attribute("LEVEL")?.Value);
            Assert.Equal("ENGLISH", actual.Root?.Element("LEGISLATION")?.Element("LANGUAGE")?.Value);
            Assert.True(expected.Descendants("SECTION").Any());
            GoldenXmlAssert.AssertMinimumStructure(actual, "SECTION", 10, "PU(A) 205/2012");
        }
    }
}
