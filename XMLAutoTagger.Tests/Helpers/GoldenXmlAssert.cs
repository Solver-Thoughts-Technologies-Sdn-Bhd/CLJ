using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace XMLAutoTagger.Tests.Helpers
{
    public static class GoldenXmlAssert
    {
        public static XDocument ParseWellFormed(string xml, string context)
        {
            Assert.False(string.IsNullOrWhiteSpace(xml), $"{context}: generated XML is empty.");
            try
            {
                return XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            }
            catch (Exception ex)
            {
                var preview = xml.Length > 600 ? xml[..600] + "..." : xml;
                Assert.Fail($"{context}: generated XML is not well-formed: {ex.Message}\nPreview:\n{preview}");
                throw;
            }
        }

        public static string NormalizeText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return Regex.Replace(value.Trim(), @"\s+", " ");
        }

        public static void AssertSameRootAndMetadata(XDocument expected, XDocument actual, string context)
        {
            Assert.NotNull(expected.Root);
            Assert.NotNull(actual.Root);
            Assert.Equal(expected.Root!.Name.LocalName, actual.Root!.Name.LocalName);

            var expectedLeg = expected.Root.Element("LEGISLATION");
            var actualLeg = actual.Root.Element("LEGISLATION");
            if (expectedLeg != null && actualLeg != null)
            {
                Assert.Equal(
                    expectedLeg.Attribute("LEVEL")?.Value ?? string.Empty,
                    actualLeg.Attribute("LEVEL")?.Value ?? string.Empty);

                foreach (var tag in new[] { "COUNTRY", "LANGUAGE", "NUMBER", "GAZETTEDATE" })
                {
                    var expVal = NormalizeText(expectedLeg.Element(tag)?.Value);
                    var actVal = NormalizeText(actualLeg.Element(tag)?.Value);
                    Assert.True(
                        string.Equals(expVal, actVal, StringComparison.OrdinalIgnoreCase),
                        $"{context}: <{tag}> mismatch. Expected '{expVal}', Actual '{actVal}'.");
                }
            }
        }

        public static void AssertMinimumStructure(XDocument doc, string elementName, int minCount, string context)
        {
            var count = doc.Descendants(elementName).Count();
            Assert.True(count >= minCount, $"{context}: expected at least {minCount} <{elementName}> element(s), found {count}.");
        }
    }
}
