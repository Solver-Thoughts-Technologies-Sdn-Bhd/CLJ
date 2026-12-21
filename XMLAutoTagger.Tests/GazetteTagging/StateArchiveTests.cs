using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Infrastructure.Services.StateLegislation;

namespace XMLAutoTagger.Tests.GazetteTagging;

public class StateArchiveTests
{
    [Theory]
    [InlineData("Enactment 21", "KEDAH WATER ENACTMENT 2026", "An Enactment for the State of Kedah.", "STATEENACTMENT", "ENGLISH")]
    [InlineData("Enactment A88", "KEDAH WATER (AMENDMENT) ENACTMENT 2026", "An Enactment to amend the Water Enactment 2025.", "STATEAMENDING", "ENGLISH")]
    [InlineData("Enakmen 21", "ENAKMEN AIR KEDAH 2026", "Suatu Enakmen bagi Negeri Kedah.", "STATEENACTMENT", "MALAY")]
    [InlineData("Enakmen A88", "ENAKMEN AIR KEDAH (PINDAAN) 2026", "Suatu Enakmen untuk meminda Enakmen Air 2025.", "STATEAMENDING", "MALAY")]
    public void ParserOutputMustMatchStateLanguageAndType(string header, string title, string preamble, string kind, string language)
    {
        var parser = new StateEnactmentParser(new PrincipalActRegistry(""));
        var lines = new[] { header, title, preamble, "1. Test.", "2. Test." }
            .Select(text => new PdfLineStructure { Text = text, PageNumber = 1 }).ToList();
        var lang = language == "MALAY" ? DocLanguage.Malay : DocLanguage.English;
        Assert.True(parser.Validate(lines, lang).IsValid);
        var result = new PdfTaggingResult();
        parser.Parse(lines, result, lang);
        var doc = Assert.Single(result.Documents);
        var extracted = lines.Select(l => $"p1 | {l.Text}").ToList();
        var validated = StateDocument.Validate(doc, "K", kind, language, extracted);
        Assert.Equal(2026, validated.Year);
        Assert.Equal(title, validated.Legislation.Element("TITLE")?.Value);
        Assert.Equal(doc.FileName, validated.Legislation.Parent!.Name.LocalName + ".xml");
        Assert.Equal(2, validated.Legislation.Elements("SECTION").Count());
        Assert.Throws<InvalidDataException>(() => StateDocument.Validate(doc, "A", kind, language, extracted));
        Assert.Throws<InvalidDataException>(() => StateDocument.Validate(doc, "K", kind, language == "MALAY" ? "ENGLISH" : "MALAY", extracted));
        Assert.Throws<InvalidDataException>(() => StateDocument.Validate(doc, "K",
            kind == "STATEAMENDING" ? "STATEENACTMENT" : "STATEAMENDING", language, extracted));
    }

    [Fact]
    public void RejectUnverifiedSelangorFallback()
    {
        var doc = new TaggedDocument
        {
            Xml = """<MY_BE_SOA_2026_021><LEGISLATION LEVEL="STATEENACTMENT"><LANGUAGE>ENGLISH</LANGUAGE><SECTION/></LEGISLATION></MY_BE_SOA_2026_021>"""
        };
        Assert.Throws<InvalidDataException>(() => StateDocument.Validate(doc, "B", "STATEENACTMENT", "ENGLISH", []));
    }

    [Fact]
    public void RejectFederalDocument()
    {
        var doc = new TaggedDocument { Xml = """<MY_FS_ACT_2026_A1><LEGISLATION LEVEL="FEDERALAMENDING"/></MY_FS_ACT_2026_A1>""" };
        Assert.Throws<InvalidDataException>(() => StateDocument.Validate(doc, "K", "STATEAMENDING", "ENGLISH", []));
    }
}
