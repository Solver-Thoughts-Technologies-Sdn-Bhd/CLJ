using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Tests.Fixtures;
using Xunit;

namespace XMLAutoTagger.Tests.ScannedPdf
{
    [Collection(ParserTestCollection.Name)]
    public class AutoIdentifyTests
    {
        private readonly ParserTestFixture _fx;

        public AutoIdentifyTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData(DocumentKind.PrincipalAct, true)]
        [InlineData(DocumentKind.PuA, true)]
        [InlineData(DocumentKind.PuB, true)]
        [InlineData(DocumentKind.AmendingAct, true)]
        public void DocumentParserFactory_CoreParsers_AreImplemented(DocumentKind kind, bool expectedImplemented)
        {
            Assert.Equal(expectedImplemented, _fx.ParserFactory.IsImplemented(kind));
        }

        [Fact]
        public void WrongParserSelected_PubFileValidatedAsPua_FailsValidationCleanly()
        {
            var pubPdf = _fx.ResolveRepoPath("docs", "PU(B)-20261208T092921Z-1-001", "PU(B)", "PU(B) 327_2015.pdf");
            using var stream = File.OpenRead(pubPdf);

            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuA, DocLanguage.English);

            Assert.False(result.IsValid);
            Assert.NotEmpty(result.ValidationErrors);
            Assert.Empty(result.Documents);
        }

        [Fact]
        public void WrongParserSelected_PuaFileValidatedAsPub_FailsValidationCleanly()
        {
            var puaPdf = _fx.ResolveRepoPath("docs", "Lots of Schedules-20261208T092912Z-1-001", "Lots of Schedules", "PU(A) 324 - 330.pdf");
            using var stream = File.OpenRead(puaPdf);

            var result = _fx.PdfTagging.GenerateTaggedXml(stream, DocumentKind.PuB, DocLanguage.English);

            Assert.False(result.IsValid);
            Assert.NotEmpty(result.ValidationErrors);
            Assert.Empty(result.Documents);
        }
    }
}
