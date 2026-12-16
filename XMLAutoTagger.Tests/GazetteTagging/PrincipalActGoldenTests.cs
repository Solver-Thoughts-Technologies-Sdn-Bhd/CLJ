using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.GazetteTagging
{
    [Collection(ParserTestCollection.Name)]
    public class PrincipalActGoldenTests
    {
        private readonly ParserTestFixture _fx;

        public PrincipalActGoldenTests(ParserTestFixture fx) => _fx = fx;

        [Fact]
        public void PrincipalActParser_EmptyLines_ReturnsValidationError()
        {
            var parser = _fx.ParserFactory.Get(DocumentKind.PrincipalAct);
            var validation = parser.Validate(new List<PdfLineStructure>(), DocLanguage.English);

            Assert.False(validation.IsValid);
            Assert.NotEmpty(validation.Errors);
        }

        [Fact]
        public void PrincipalActParser_LawsOfMalaysiaHeader_PassesValidationWithoutWarning()
        {
            var parser = _fx.ParserFactory.Get(DocumentKind.PrincipalAct);
            var lines = new List<PdfLineStructure>
            {
                new() { PageNumber = 1, Text = "LAWS OF MALAYSIA" },
                new() { PageNumber = 1, Text = "Act 828" },
                new() { PageNumber = 1, Text = "NATIONAL LAND CODE" }
            };

            var validation = parser.Validate(lines, DocLanguage.English);

            Assert.True(validation.IsValid);
            Assert.Empty(validation.Warnings);
        }

        [Fact]
        public void PrincipalAct_SampleIfPresent_ProducesWellFormedLegislationXml()
        {
            var outputDir = _fx.ResolveRepoPath("XMLAutoTagger.WebAPI", "Output", "legislation_pdfs");
            if (!Directory.Exists(outputDir))
                return;

            var actPdf = Directory.GetFiles(outputDir, "*.pdf", SearchOption.AllDirectories).FirstOrDefault();
            if (actPdf == null)
                return;

            using var stream = File.OpenRead(actPdf);
            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PrincipalAct, DocLanguage.English);

            Assert.True(result.IsValid, string.Join(" | ", result.ValidationErrors));
            Assert.Single(result.Documents);

            var doc = GoldenXmlAssert.ParseWellFormed(result.Documents[0].Xml, Path.GetFileName(actPdf));
            Assert.NotNull(doc.Root?.Element("LEGISLATION"));
            GoldenXmlAssert.AssertMinimumStructure(doc, "SECTION", 1, Path.GetFileName(actPdf));
        }
    }
}
