using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class StateEnactmentAndFederalAmendingTests
    {
        private readonly ParserTestFixture _fx;

        public StateEnactmentAndFederalAmendingTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData("MY_AE_SOA_2026_021.pdf", "MY_AE_SOA_2026_021.xml")]
        [InlineData("MY_AE_SOA_2026_022.pdf", "MY_AE_SOA_2026_022.xml")]
        public void StateEnactment_SOA_English_MatchesGoldenRootAndLevel(string pdfFile, string goldenXmlFile)
        {
            var pdfPath = _fx.ResolveRepoPath("docs", "State-20261208T092928Z-1-001", "State", pdfFile);
            var goldenPath = _fx.ResolveRepoPath("docs", "State-20261208T092928Z-1-001", "State", goldenXmlFile);

            using var stream = File.OpenRead(pdfPath);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.StateEnactment, DocLanguage.English);

            Assert.True(result.IsValid, $"{pdfFile}: {string.Join(" | ", result.ValidationErrors)}");
            Assert.NotEmpty(result.Documents);

            var actual = GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, pdfFile);
            var expected = XDocument.Load(goldenPath);

            Assert.Equal(expected.Root?.Name.LocalName, actual.Root?.Name.LocalName);
            Assert.Equal("STATEENACTMENT", actual.Root?.Element("LEGISLATION")?.Attribute("LEVEL")?.Value);
            Assert.Equal(
                GoldenXmlAssert.NormalizeText(expected.Root?.Element("LEGISLATION")?.Element("NUMBER")?.Value),
                GoldenXmlAssert.NormalizeText(actual.Root?.Element("LEGISLATION")?.Element("NUMBER")?.Value));
            GoldenXmlAssert.AssertMinimumStructure(actual, "SECTION", 1, pdfFile);
        }

        [Fact]
        public void FederalAmendingAct_A1633_IncludeAndDelete_GeneratesValidFederalAmendingXml()
        {
            var parser = _fx.ParserFactory.Get(DocumentKind.AmendingAct);
            var lines = new List<PdfLineStructure>
            {
                new() { PageNumber = 1, Text = "LAWS OF MALAYSIA" },
                new() { PageNumber = 1, Text = "Act A1633" },
                new() { PageNumber = 1, Text = "COURTS OF JUDICATURE (AMENDMENT) ACT 2021" },
                new() { PageNumber = 1, Text = "An Act to amend the Courts of Judicature Act 1964." },
                new() { PageNumber = 1, Text = "1. Short title and commencement." },
                new() { PageNumber = 1, Text = "This Act may be cited as the Courts of Judicature (Amendment) Act 2021." },
                new() { PageNumber = 1, Text = "2. New section 15A." },
                new() { PageNumber = 1, Text = "The principal Act is amended by inserting after section 15 the following new section 15A." },
                new() { PageNumber = 1, Text = "3. Deletion of section 18." },
                new() { PageNumber = 1, Text = "Section 18 of the principal Act is deleted." }
            };

            var validation = parser.Validate(lines, DocLanguage.English);
            Assert.True(validation.IsValid, string.Join(" | ", validation.Errors));

            var res = new PdfTaggingResult { Kind = DocumentKind.AmendingAct };
            parser.Parse(lines, res, DocLanguage.English);

            Assert.Single(res.Documents);
            var doc = GoldenXmlAssert.ParseWellFormed(res.Documents[0].Xml, "Act A1633");

            Assert.Equal("MY_FS_ACT_2021_A1633", doc.Root?.Name.LocalName);
            Assert.Equal("FEDERALAMENDING", doc.Root?.Element("LEGISLATION")?.Attribute("LEVEL")?.Value);
            Assert.Equal("Act A1633", doc.Root?.Element("LEGISLATION")?.Element("NUMBER")?.Value);

            var amendments = doc.Descendants("AMENDMENT").ToList();
            Assert.Contains(amendments, a => a.Attribute("action")?.Value == "include" && a.Attribute("target")?.Value == "section 15A");
            Assert.Contains(amendments, a => a.Attribute("action")?.Value == "delete" && a.Attribute("target")?.Value == "section 18");
        }
    }
}
